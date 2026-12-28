// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using Decimal128.Internal;
using Decimal128.Tests;                     // shared front-end: Rosetta as FrontEnd, RosettaCase, Source
using FrontEnd = Decimal128.Tests.Rosetta;
using Sys = System.Numerics.Decimal128;     // MS type; aliased to avoid the port's Decimal128 shadow.

namespace Decimal128.Net11.Rosetta;

internal enum Verdict
{
    Pass,
    Fail,           // value mismatch — a real MS divergence OR a harness bug
    Undecided,      // op in neither include nor exclude — partition invariant violated
    SkipNonTte,     // rounding != TIES_TO_EVEN (MS has no rounding-mode API)
    SkipNaNResult,  // expected result is a NaN — deferred to Pass 2 (NaN oracle)
    SkipTrapWrap,   // fptest overflow/underflow trap-wrap vector (§12) — deferred quirk
    SkipCohortDiv,  // FINDING: MS min/max returns the correct value but a different cohort
                    // member (quantum) than GDAS for equal operands — recorded, not a bug
    SkipExcluded,   // op consciously excluded (no MS API) or on the shared skip lists
    SkipUnsupported // bad operand count etc.
}

// The stage-2 dispatch for the .NET 11 System.Numerics.Decimal128 target.
//
// Posture (see rosetta-net11-decimal128-variant memory / Rosetta.md):
//   * VALUE-ONLY — MS exposes no exception flags, so ExpectedFlags is never checked.
//   * TTE-ONLY   — MS has no rounding-mode API; non-ties-to-even vectors are skipped.
//     (Ops with the mode baked into the NAME — round_integral_*, directed int-convert —
//     are rounding-independent but still pass through the global TTE line filter.)
//   * NaN results use the Intel-first quieted-propagation oracle (min/max still deferred).
//
// SDK 11.0.100-preview.7.26376.106 made Decimal128 an IFloatingPointIeee754 /
// IDecimalFloatingPointIeee754: fma (truly fused), sqrt/exp/exp10/ln/log10/pow/rootn,
// quantize/scaleB/round-integral/nextUp/nextDown/remainderTrunc/remainderNear,
// GetQuantum/HaveSameQuantum,
// ConvertToInteger, and (via generic math) IsZero are all driven below.
//
// Every corpus operator must be in EXACTLY ONE of {included switch arm, excluded
// table} — an op in neither returns Undecided (the §9 partition invariant), which
// the runner surfaces so the decision gets made. Excluded ops carry a reason.
internal static class MsDispatch
{
    // .NET's IEEE §5.10 totalOrder vehicle (Decimal128.CompareTo is a value order; the
    // comparer gained decimal cohort ordering in rc.1 via runtime PRs #131087/#131205).
    private static readonly System.Numerics.TotalOrderIeee754Comparer<Sys> totalOrder = new();

    internal static (Verdict, string) Run(RosettaCase c)
    {
        // Reuse the shared per-line skip lists (dectest/intel out-of-scope vectors).
        if (FrontEnd.shouldSkip(c)) return (Verdict.SkipExcluded, "shared skip-list");

        // Intel lines may carry operands the op ignores (R-7, as readtest.c); trim them.
        FrontEnd.fitOperands(c);

        // MS is hardwired ties-to-even.
        if (c.Rounding != "TIES_TO_EVEN") return (Verdict.SkipNonTte, "non-TTE rounding: " + c.Rounding);

        // fptest '#' result = flag-only vector: the value is don't-care, only the signaled
        // flags are asserted (the core checks them via verifyFptestFlags). Value-only cannot
        // check flags, so there is nothing to verify — skip. (decodeOperand('#') is the sNaN0
        // sentinel, so without this these reach the value compare and mis-fail.)
        if (c.Src == Source.Fptest && c.Result == "#")
            return (Verdict.SkipExcluded, "fptest flag-only vector (# result — no value to check)");

        // Cairo has no trap column and no `#` result (CairoVectorsWorkOrder.md C-3), so a
        // cairo case showing either is a failure, as in the port's own Rosetta runner.
        if (c.Src == Source.Cairo)
        {
            if (c.Traps.Length != 0) return (Verdict.Fail, $"cairo: unexpected trap column '{c.Traps}'");
            if (c.Result == "#") return (Verdict.Fail, "cairo: unexpected '#' result");
        }

        string op = c.Operation;

        // ---- included, value-producing (binary): compare bit-exact via the bridge ----
        switch (op)
        {
            case "d128_add_ctx": case "add":            return valueBinary(c, static (a, b) => a + b, Nan.Oracle);
            case "d128_subtract_ctx": case "subtract":  return valueBinary(c, static (a, b) => a - b, Nan.Oracle);
            case "d128_multiply_ctx": case "multiply":  return valueBinary(c, static (a, b) => a * b, Nan.Oracle);
            case "d128_divide_ctx": case "divide":      return valueBinary(c, static (a, b) => a / b, Nan.Oracle);
            case "d128_fma_ctx": case "fma":            return valueTernary(c, static (a, b, x) => Sys.FusedMultiplyAdd(a, b, x));
            // Cairo `*-`, the fused a*b - c: MS FusedMultiplyAdd with the addend negated, except
            // that a NaN c propagates unchanged (CairoVectorsWorkOrder.md D-1 (a), as the port's
            // runners compose it). Negation is exact, so the result is still one rounding.
            case "d128_fms_ctx": case "fms":            return valueTernary(c, static (a, b, x) => Sys.FusedMultiplyAdd(a, b, x), fmsAddend);
            case "d128_copySign": case "copysign":      return valueBinary(c, static (a, b) => Sys.CopySign(a, b), Nan.Direct);

            // ---- unary/binary arithmetic new in preview.7.26376.106 (IFloatingPointIeee754) ----
            // Spot-probed correctly-rounded with GDAS preferred exponents (sqrt(0.16)=0.4);
            // the corpus sweep is the real conformance check. Same NaN oracle as add/sub/mul/div.
            // sqrt/square are §5 required-correctly-rounded ops (hard fail on mismatch); the
            // rec92 ops are §9.2 recommended — their divergences become counted findings.
            case "d128_sqrt_ctx": case "squareroot":    return valueUnary(c, static a => Sys.Sqrt(a), Nan.Oracle);
            case "d128_square_ctx":                     return valueUnary(c, static a => a * a, Nan.Oracle); // square == single-rounded x·x
            case "d128_exp_ctx": case "exp":            return valueUnary(c, static a => Sys.Exp(a), Nan.Oracle, rec92: true);
            case "d128_exp10_ctx":                      return valueUnary(c, static a => Sys.Exp10(a), Nan.Oracle, rec92: true);
            case "d128_exp2_ctx":                       return valueUnary(c, static a => Sys.Exp2(a), Nan.Oracle, rec92: true);
            case "d128_log2_ctx":                       return valueUnary(c, static a => Sys.Log2(a), Nan.Oracle, rec92: true);
            case "d128_hypot_ctx":                      return valueBinary(c, static (a, b) => Sys.Hypot(a, b), Nan.Oracle, rec92: true);
            case "d128_log_ctx": case "ln":              return valueUnary(c, static a => Sys.Log(a), Nan.Oracle, rec92: true);
            case "d128_log10_ctx": case "log10":        return valueUnary(c, static a => Sys.Log10(a), Nan.Oracle, rec92: true);
            // §9.2 near-1 family (LogP1ExpM1WorkOrder.md LP-8): .NET 11's LogP1 / Log2P1 /
            // Log10P1 / ExpM1 / Exp10M1; divergences are counted findings.
            case "d128_logp1_ctx":                       return valueUnary(c, static a => Sys.LogP1(a), Nan.Oracle, rec92: true);
            case "d128_log2p1_ctx":                     return valueUnary(c, static a => Sys.Log2P1(a), Nan.Oracle, rec92: true);
            case "d128_log10p1_ctx":                    return valueUnary(c, static a => Sys.Log10P1(a), Nan.Oracle, rec92: true);
            case "d128_expm1_ctx":                      return valueUnary(c, static a => Sys.ExpM1(a), Nan.Oracle, rec92: true);
            case "d128_exp10m1_ctx":                    return valueUnary(c, static a => Sys.Exp10M1(a), Nan.Oracle, rec92: true);
            case "d128_exp2m1_ctx":                     return valueUnary(c, static a => Sys.Exp2M1(a), Nan.Oracle, rec92: true);
            case "d128_pow_ctx": case "power":          return valueBinary(c, static (a, b) => Sys.Pow(a, b), Nan.Oracle, rec92: true);
            case "d128_pown_ctx":                       return intExpArm(c, static (a, n) => Sys.Pow(a, n), rec92: true); // int→Decimal128 implicit, exact
            case "d128_rootn_ctx":                      return intExpArm(c, static (a, n) => Sys.RootN(a, n), rec92: true);

            // ---- round-to-integral (mode baked into the op name, ambient-rounding-free;
            //      tointegralx = current rounding, which the global filter pins to TTE) ----
            case "d128_roundToIntegralSignalInexact": case "tointegralx":
            case "d128_round_integral_nearest_even":    return valueUnary(c, static a => Sys.Round(a), Nan.Oracle);
            case "d128_round_integral_nearest_away":    return valueUnary(c, static a => Sys.Round(a, System.MidpointRounding.AwayFromZero), Nan.Oracle);
            case "d128_round_integral_zero":            return valueUnary(c, static a => Sys.Truncate(a), Nan.Oracle);
            case "d128_round_integral_positive":        return valueUnary(c, static a => Sys.Ceiling(a), Nan.Oracle);
            case "d128_round_integral_negative":        return valueUnary(c, static a => Sys.Floor(a), Nan.Oracle);

            // ---- quantum / scale / next / remainderTrunc / remainderNear ----
            case "d128_quantize_ctxnull": case "quantize": return valueBinary(c, static (a, b) => Sys.Quantize(a, b), Nan.Oracle);
            case "d128_scaleB_ctxnull": case "scaleb":  return intExpArm(c, static (a, n) => Sys.ScaleB(a, n));
            case "d128_logB_ctxnull": case "logb":      return logBArm(c);
            case "d128_quantexp":                       return quantExpArm(c);
            case "d128_isSameQuantum": case "samequantum": return boolCompare(c, static (a, b) => Sys.HaveSameQuantum(a, b));
            case "d128_toString": case "toSci": case "tosci": case "apply": return toSciArm(c);
            case "d128_nextUp_ctxnull": case "nextplus":    return valueUnary(c, static a => Sys.BitIncrement(a), Nan.Oracle);
            case "d128_nextDown_ctxnull": case "nextminus": return valueUnary(c, static a => Sys.BitDecrement(a), Nan.Oracle);
            // remainderTrunc (GDAS `remainder` token) = MS %; remainderNear (IEEE §5.3.1,
            // GDAS `remaindernear` token) = MS Ieee754Remainder.
            case "d128_remainderTrunc_ctx": case "remainder":         return remainderTruncNearArm(c, static (a, b) => a % b);
            case "d128_remainderNear_ctx": case "remaindernear": return remainderTruncNearArm(c, static (a, b) => Sys.Ieee754Remainder(a, b));

            // ---- decimal -> int64/uint64 (ConvertToInteger<T> is toward-zero saturating;
            //      the directed forms are synthesized round-to-integral ∘ truncating-convert,
            //      exact because the intermediate is already integral) ----
            case "d128_to_int64_int": case "d128_to_int64_xint":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(a));
            case "d128_to_int64_rnint": case "d128_to_int64_xrnint":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(Sys.Round(a)));
            case "d128_to_int64_rninta": case "d128_to_int64_xrninta":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(Sys.Round(a, System.MidpointRounding.AwayFromZero)));
            case "d128_to_int64_ceil": case "d128_to_int64_xceil":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(Sys.Ceiling(a)));
            case "d128_to_int64_floor": case "d128_to_int64_xfloor":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(Sys.Floor(a)));
            case "d128_to_uint64_int": case "d128_to_uint64_xint":
                return toUInt64Arm(c, static a => Sys.ConvertToInteger<ulong>(a));
            case "d128_to_uint64_rnint": case "d128_to_uint64_xrnint":
                return toUInt64Arm(c, static a => Sys.ConvertToInteger<ulong>(Sys.Round(a)));
            case "d128_to_uint64_rninta": case "d128_to_uint64_xrninta":
                return toUInt64Arm(c, static a => Sys.ConvertToInteger<ulong>(Sys.Round(a, System.MidpointRounding.AwayFromZero)));
            case "d128_to_uint64_ceil": case "d128_to_uint64_xceil":
                return toUInt64Arm(c, static a => Sys.ConvertToInteger<ulong>(Sys.Ceiling(a)));
            case "d128_to_uint64_floor": case "d128_to_uint64_xfloor":
                return toUInt64Arm(c, static a => Sys.ConvertToInteger<ulong>(Sys.Floor(a)));
            // fits = range test on the REAL value (the port's semantic): a fractional value just
            // beyond the endpoint (int64max + 0.9) or negative-for-unsigned (-0.5) does NOT fit,
            // so a checked truncating cast is the wrong probe. NaN/Inf order false → 0.
            case "d128_fitsInt64":
                return predicate(c, static a => a >= I64Min && a <= I64Max);
            case "d128_fitsUInt64":
                return predicate(c, static a => a >= Sys.Zero && a <= U64Max);

            // ---- included, value-producing (unary) — IEEE §5.5.1 sign-bit ops ----
            // Port and MS both implement these as §5.5.1: sNaN preserved, sign-bit only. dectest
            // `abs` (GDAS-arithmetic in origin) lands here too — MS Sys.Abs is a real §5.5.1 abs,
            // and its GDAS-quieting sNaN vectors are already on the shared skip-list.
            // (`plus`/`minus` are NOT here — MS has no 0±x op; see the exclude table.)
            case "abs": case "d128_abs": case "copyabs":  return valueUnary(c, static a => Sys.Abs(a));
            case "d128_negate": case "copynegate":        return valueUnary(c, static a => -a);
            case "d128_copy": case "copy":                return valueUnary(c, static a => a);

            // parse: MS Parse on the RAW operand string (not decoded). Value-only: compare the
            // parsed d128 bit-exact (parse preserves quantum: "1.0" → 10E-1). MS throws on
            // invalid syntax where the port returns a failure — tagged [PARSE] to separate
            // parser-scope divergences (e.g. the port's underscore separators) from value bugs.
            case "d128_parse":                            return parseArm(c);

            // ---- included, predicates (bool, value-only, rounding-independent) ----
            case "d128_isSigned":                       return predicate(c, static a => Sys.IsNegative(a));
            case "d128_isInf":                          return predicate(c, static a => Sys.IsInfinity(a));
            case "d128_isFinite":                       return predicate(c, static a => Sys.IsFinite(a));
            case "d128_isNaN":                          return predicate(c, static a => Sys.IsNaN(a));
            case "d128_isNormal":                       return predicate(c, static a => Sys.IsNormal(a));
            case "d128_isSubnormal":                    return predicate(c, static a => Sys.IsSubnormal(a));
            case "d128_isZero":                         return predicate(c, static a => msIsZero(a));

            // ---- included, quiet boolean comparisons (map to MS 754 operators) ----
            case "d128_isEqual_ctx":                    return boolCompare(c, static (a, b) => a == b);
            case "d128_isNotEqual_ctx":                 return boolCompare(c, static (a, b) => a != b);
            case "d128_isLess_ctx":                     return boolCompare(c, static (a, b) => a < b);
            case "d128_isLessEqual_ctx":                return boolCompare(c, static (a, b) => a <= b);
            case "d128_isGreater_ctx":                  return boolCompare(c, static (a, b) => a > b);
            case "d128_isGreaterEqual_ctx":             return boolCompare(c, static (a, b) => a >= b);

            // ---- min/max family (IEEE 754-2019) ----
            // MS Min/Max == IEEE minimum/maximum (NaN-propagating, -0 < +0);
            // MinNumber/MaxNumber == the NaN-skipping *Number forms; likewise *Magnitude.
            // NaN-result cases stay deferred (nanOracle:false) — this increment validates
            // the finite-operand selection (cohort/quantum ties, signed zero, magnitude ties).
            case "d128_minimum_ctx":                    return valueBinary(c, static (a, b) => Sys.Min(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_maximum_ctx":                    return valueBinary(c, static (a, b) => Sys.Max(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_minimumMagnitude_ctx":           return valueBinary(c, static (a, b) => Sys.MinMagnitude(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_maximumMagnitude_ctx":           return valueBinary(c, static (a, b) => Sys.MaxMagnitude(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_minimumNumber_ctx": case "min":  return valueBinary(c, static (a, b) => Sys.MinNumber(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_maximumNumber_ctx": case "max":  return valueBinary(c, static (a, b) => Sys.MaxNumber(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_minimumMagnitudeNumber_ctx": case "minmag": return valueBinary(c, static (a, b) => Sys.MinMagnitudeNumber(a, b), Nan.Skip, cohortTolerant: true);
            case "d128_maximumMagnitudeNumber_ctx": case "maxmag": return valueBinary(c, static (a, b) => Sys.MaxMagnitudeNumber(a, b), Nan.Skip, cohortTolerant: true);

            // ---- compare family ----
            // 4-way partial compare, synthesized from MS operators (MS has no compare→scalar).
            // Ordered → -1/0/1; unordered expects a NaN result, which has no MS scalar analog → deferred.
            // Signaling variant has the SAME value result (signaling affects only flags, unobservable).
            case "d128_compare_ctx": case "compare":
            case "d128_compareSignaling_ctx": case "comparesig":
                return intCompare(c, static (a, b) => a < b ? -1 : a > b ? 1 : 0);

            // ---- total order (IEEE §5.10) ----
            // rc.1 (runtime PRs #131087/#131205): TotalOrderIeee754Comparer<T> gained real
            // decimal cohort ordering (exponent-ordered equal values, -0 < +0, NaN at both
            // extremes). Decimal128.CompareTo itself remains a value order — the comparer is
            // .NET's §5.10 vehicle. dectest comparetotal/…totmag are 3-way (-1/0/1);
            // d128_totalOrder/…Mag are the boolean predicate x ≤(total) y. totalOrderMag =
            // totalOrder(|x|, |y|) with §5.5.1 Abs (sign-bit only, sNaN preserved).
            case "comparetotal":
                return intCompare(c, static (a, b) => System.Math.Sign(totalOrder.Compare(a, b)));
            case "comparetotmag":
                return intCompare(c, static (a, b) => System.Math.Sign(totalOrder.Compare(Sys.Abs(a), Sys.Abs(b))));
            case "d128_totalOrder":
                return boolCompare(c, static (a, b) => totalOrder.Compare(a, b) <= 0);
            case "d128_totalOrderMag":
                return boolCompare(c, static (a, b) => totalOrder.Compare(Sys.Abs(a), Sys.Abs(b)) <= 0);

            // ---- derived / signaling boolean comparisons (value == quiet form) ----
            case "d128_isUnordered_ctx": case "d128_isUnorderedSignaling_ctx":
                return boolCompare(c, static (a, b) => Sys.IsNaN(a) || Sys.IsNaN(b));
            case "d128_isOrdered_ctx": case "d128_isOrderedSignaling_ctx":
                return boolCompare(c, static (a, b) => !(Sys.IsNaN(a) || Sys.IsNaN(b)));
            case "d128_isLessUnordered_ctx": case "d128_isLessUnorderedSignaling_ctx":
                return boolCompare(c, static (a, b) => a < b || Sys.IsNaN(a) || Sys.IsNaN(b));
            case "d128_isGreaterUnordered_ctx": case "d128_isGreaterUnorderedSignaling_ctx":
                return boolCompare(c, static (a, b) => a > b || Sys.IsNaN(a) || Sys.IsNaN(b));
            case "d128_isNotLess_ctx": case "d128_isNotLessSignaling_ctx":
                return boolCompare(c, static (a, b) => !(a < b));
            case "d128_isNotGreater_ctx": case "d128_isNotGreaterSignaling_ctx":
                return boolCompare(c, static (a, b) => !(a > b));
            case "d128_isEqualSignaling_ctx":        return boolCompare(c, static (a, b) => a == b);
            case "d128_isNotEqualSignaling_ctx":     return boolCompare(c, static (a, b) => a != b);
            case "d128_isLessSignaling_ctx":         return boolCompare(c, static (a, b) => a < b);
            case "d128_isLessEqualSignaling_ctx":    return boolCompare(c, static (a, b) => a <= b);
            case "d128_isGreaterSignaling_ctx":      return boolCompare(c, static (a, b) => a > b);
            case "d128_isGreaterEqualSignaling_ctx": return boolCompare(c, static (a, b) => a >= b);

            // ---- Intel C99-alias conversions (RosettaCoveragePartitionWorkOrder.md Phase 1).
            //      The global filter has pinned rounding to TTE, so the case-direction ops
            //      reduce to MS's ties-to-even forms. ----
            case "from_int64":
                if (!long.TryParse(c.Operands[0], out long i64)) return (Verdict.SkipUnsupported, "non-integer from_int64 operand");
                return compareValue(MsBits.toD128((Sys)i64), SerdeXchk.decode(c.Result));
            case "from_uint64":
                if (!ulong.TryParse(c.Operands[0], out ulong u64)) return (Verdict.SkipUnsupported, "non-integer from_uint64 operand");
                return compareValue(MsBits.toD128((Sys)u64), SerdeXchk.decode(c.Result));
            case "parse_ctx":                         return parseArm(c);
            case "round_integral_mode":               return valueUnary(c, static a => Sys.Round(a), Nan.Oracle);
            case "to_int64_xmode":
                return toInt64Arm(c, static a => Sys.ConvertToInteger<long>(Sys.Round(a)));
        }

        // ---- consciously excluded (no MS API / deferred) ----
        if (excludeReasons.TryGetValue(op, out string? why)) return (Verdict.SkipExcluded, why);

        // ---- neither: partition invariant violated — decide it. ----
        return (Verdict.Undecided, "UNDECIDED op '" + op + "' — add to an include arm or the exclude table");
    }

    // value = both operands decoded by the shared codec, bridged into MS, operated on,
    // bridged back, compared bit-exact against the decoded expected. NaN expected → deferred.
    private enum Nan { Oracle, Direct, Skip }

    private static (Verdict, string) valueBinary(RosettaCase c, System.Func<Sys, Sys, Sys> op, Nan nan, bool cohortTolerant = false, bool rec92 = false)
    {
        if (c.Operands.Count != 2) return (Verdict.SkipUnsupported, "bad operand count");
        d128 x = SerdeXchk.decode(c.Operands[0]);
        d128 y = SerdeXchk.decode(c.Operands[1]);
        d128 expected = unwrapTrap(c, SerdeXchk.decode(c.Result));
        if (d128.d128_isNaN(expected))
        {
            if (nan == Nan.Skip) return (Verdict.SkipNaNResult, "NaN result deferred");
            if (nan == Nan.Oracle)
            {
                // MS NaN-propagation, empirically pinned (add/sub/mul/div identical): the FIRST
                // NaN operand propagates — quieted, sign+payload preserved, regardless of
                // signaling. Overrides the corpus choice (GDAS for dectest/fptest, Intel for
                // intel) → all sources reworked to MS's Intel-first. No NaN operand (invalid op:
                // Inf-Inf, 0*Inf, …) → MS yields +qNaN0 == corpus expected.
                if (d128.d128_isNaN(x)) expected = d128.d128_quieted(x);
                else if (d128.d128_isNaN(y)) expected = d128.d128_quieted(y);
            }
            // Nan.Direct (copySign): §5.5.1 sign-bit op — MS reproduces the corpus NaN result
            // (x's payload/NaN-ness with y's sign), so compare the corpus expected as-is.
        }
        d128 got = MsBits.toD128(op(MsBits.toMs(x), MsBits.toMs(y)));
        var (v, detail) = compareValue(got, expected);
        // min/max: the value is correct in every observed case; MS just selects a different
        // cohort member than GDAS for equal operands. Record that as a finding (skip), but
        // keep a genuine wrong VALUE as a hard fail so real bugs still surface.
        if (v == Verdict.Fail && cohortTolerant && detail.StartsWith("[COHORT]"))
            return (Verdict.SkipCohortDiv, detail);
        if (v == Verdict.Fail && rec92) return rec92Skip(c, detail);
        return (v, detail);
    }

    // IEEE 754-2019 §9.2 ops (exp/ln/log10/pow/pown/rootn/…) are RECOMMENDED to be correctly
    // rounded, not required — so a divergence there is a counted, per-op FINDING rather than a
    // hard fail (contrast the §5 required ops, where a value mismatch stays a Fail). The value
    // bucket carries the real news (MS ln/log10 lose ~27 digits near 1; see the report);
    // the quantum bucket is MS returning the full-precision cohort member on exact results
    // where GDAS uses an ideal exponent.
    private static (Verdict, string) rec92Skip(RosettaCase c, string detail)
    {
        return (Verdict.SkipExcluded, detail.StartsWith("[COHORT]")
            ? "§9.2 recommended-op quantum divergence (value correct, different cohort member) — " + c.Operation
            : "FINDING: §9.2 recommended-op value divergence (correct rounding not required) — " + c.Operation);
    }

    // Nan.Direct (the default; sign ops abs/negate/copy): IEEE §5.5.1 in BOTH the port and MS —
    // sNaN preserved, sign-bit only — so a NaN result is compared directly to the corpus expected.
    // (The GDAS-quieting dectest vectors are already on the shared skip-list.) Nan.Oracle
    // (arithmetic: sqrt/exp/ln/log10/round-integral/next/…): a NaN operand propagates quieted,
    // same rule as the binary oracle.
    private static (Verdict, string) valueUnary(RosettaCase c, System.Func<Sys, Sys> op, Nan nan = Nan.Direct, bool rec92 = false)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        d128 x = SerdeXchk.decode(c.Operands[0]);
        d128 expected = unwrapTrap(c, SerdeXchk.decode(c.Result));
        if (d128.d128_isNaN(expected) && nan == Nan.Oracle && d128.d128_isNaN(x))
            expected = d128.d128_quieted(x);
        d128 got = MsBits.toD128(op(MsBits.toMs(x)));
        var (v, detail) = compareValue(got, expected);
        if (v == Verdict.Fail && rec92) return rec92Skip(c, detail);
        return (v, detail);
    }

    // fma: the ternary sibling of valueBinary with the same fptest trap-wrap recovery, but its
    // OWN NaN oracle: MS FusedMultiplyAdd(a,b,c) propagates the first NaN in **b, c, a** order
    // (probed: F(NaN7,2,NaN3)→NaN3, F(NaN7,NaN5,2)→NaN5, F(sNaN2,2,NaN3)→NaN3 — purely
    // positional, no sNaN priority), quieted, sign+payload preserved; invalid with no NaN
    // input (0×Inf) → +qNaN0. Note this differs from MS's own binary ops (a-first).
    // The addend that turns fma into the cairo `*-` (a*b - c): -c, except that a NaN c
    // propagates unchanged (754-2019 §6.3 leaves a NaN result's sign unspecified, and the
    // corpus expects the operand's).
    private static d128 fmsAddend(d128 z) => d128.d128_isNaN(z) ? z : D128NonComputational.d128_negate(z);

    private static (Verdict, string) valueTernary(RosettaCase c, System.Func<Sys, Sys, Sys, Sys> op,
                                                  System.Func<d128, d128>? addend = null)
    {
        if (c.Operands.Count != 3) return (Verdict.SkipUnsupported, "bad operand count");
        d128 x = SerdeXchk.decode(c.Operands[0]);
        d128 y = SerdeXchk.decode(c.Operands[1]);
        d128 z = SerdeXchk.decode(c.Operands[2]);
        if (addend != null) z = addend(z);
        d128 expected = unwrapTrap(c, SerdeXchk.decode(c.Result));
        if (d128.d128_isNaN(expected))
        {
            if (d128.d128_isNaN(y)) expected = d128.d128_quieted(y);
            else if (d128.d128_isNaN(z)) expected = d128.d128_quieted(z);
            else if (d128.d128_isNaN(x)) expected = d128.d128_quieted(x);
        }
        d128 got = MsBits.toD128(op(MsBits.toMs(x), MsBits.toMs(y), MsBits.toMs(z)));
        return compareValue(got, expected);
    }

    // (value, int) ops — pown/rootn/scaleB. Operand 1 is a literal int in every corpus (the
    // core's checkIntExpCtx/checkScaleB parse it the same way). Unary-style NaN oracle on the
    // value operand.
    private static (Verdict, string) intExpArm(RosettaCase c, System.Func<Sys, int, Sys> op, bool rec92 = false)
    {
        if (c.Operands.Count != 2) return (Verdict.SkipUnsupported, "bad operand count");
        if (!int.TryParse(c.Operands[1], out int n)) return (Verdict.SkipUnsupported, "non-integer exponent");
        d128 x = SerdeXchk.decode(c.Operands[0]);
        d128 expected = unwrapTrap(c, SerdeXchk.decode(c.Result));
        if (d128.d128_isNaN(expected) && d128.d128_isNaN(x))
            expected = d128.d128_quieted(x);
        d128 got = MsBits.toD128(op(MsBits.toMs(x), n));
        var (v, detail) = compareValue(got, expected);
        if (v == Verdict.Fail && rec92) return rec92Skip(c, detail);
        return (v, detail);
    }

    // logB: MS has only the int-valued ILogB, so the decimal-valued corpus op is driven for
    // finite nonzero inputs (int → Decimal128 is exact with quantum 0, GDAS's preferred
    // exponent). The 0/Inf/NaN specials expect ±Inf/NaN decimals, which an int cannot carry —
    // ILogB returns C99-style sentinels there — so they are a counted skip, not a finding.
    private static (Verdict, string) logBArm(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        Sys ms = MsBits.toMs(SerdeXchk.decode(c.Operands[0]));
        if (Sys.IsNaN(ms) || Sys.IsInfinity(ms) || ms == Sys.Zero)
            return (Verdict.SkipExcluded, RIlogbSpecial);
        d128 got = MsBits.toD128(Sys.ILogB(ms));
        d128 expected = SerdeXchk.decode(c.Result);
        return compareValue(got, expected);
    }

    // quantexp (int result) = ILogB of GetQuantum. Non-finite quantums are MS-side specials
    // (GetQuantum(±Inf/NaN) has no int exponent) — same counted skip as logB.
    private static (Verdict, string) quantExpArm(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        Sys ms = MsBits.toMs(SerdeXchk.decode(c.Operands[0]));
        if (!Sys.IsFinite(ms)) return (Verdict.SkipExcluded, RIlogbSpecial);
        long got = Sys.ILogB(Sys.GetQuantum(ms));
        if (!long.TryParse(c.Result, out long expected)) return (Verdict.SkipUnsupported, "unparseable expected int");
        if (got == expected) return (Verdict.Pass, "");
        return (Verdict.Fail, $"[VALUE] got {got} want {expected}");
    }

    // decimal -> integer. On an invalid conversion (NaN/Inf/out-of-range) the result value is
    // an implementation-defined sentinel (Intel 2^63, the port 0, MS saturates) and only the
    // invalid flag — unobservable here — distinguishes it, so those vectors are a counted skip.
    // Identified statically: the corpus asserts 'i' in the expected flags.
    private static (Verdict, string) toInt64Arm(RosettaCase c, System.Func<Sys, long> conv)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        if (c.ExpectedFlags.Contains('i')) return (Verdict.SkipExcluded, RIntSentinel);
        long got = conv(MsBits.toMs(SerdeXchk.decode(c.Operands[0])));
        if (!long.TryParse(c.Result, out long expected)) return (Verdict.SkipUnsupported, "unparseable expected int");
        if (got == expected) return (Verdict.Pass, "");
        return (Verdict.Fail, $"[VALUE] got {got} want {expected}");
    }

    private static (Verdict, string) toUInt64Arm(RosettaCase c, System.Func<Sys, ulong> conv)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        if (c.ExpectedFlags.Contains('i')) return (Verdict.SkipExcluded, RIntSentinel);
        ulong got = conv(MsBits.toMs(SerdeXchk.decode(c.Operands[0])));
        if (!ulong.TryParse(c.Result, out ulong expected)) return (Verdict.SkipUnsupported, "unparseable expected int");
        if (got == expected) return (Verdict.Pass, "");
        return (Verdict.Fail, $"[VALUE] got {got} want {expected}");
    }

    // IsZero is an explicit static interface impl (INumberBase), invisible on the type itself —
    // reachable only through generic math.
    private static bool msIsZero<T>(T x) where T : System.Numerics.INumberBase<T> => T.IsZero(x);

    private static readonly Sys I64Min = long.MinValue;
    private static readonly Sys I64Max = long.MaxValue;
    private static readonly Sys U64Max = ulong.MaxValue;

    // decNumber remainderTrunc/remainderNear signal Division_impossible (NaN result) when
    // the integer quotient would exceed the precision; IEEE §5.3.1 (and MS %/Ieee754Remainder)
    // are TOTAL for finite x and nonzero y (always exact), so MS legitimately returns the
    // true remainderTrunc/remainderNear value there. Identified statically: a NaN expected
    // with finite non-NaN x and nonzero non-NaN y can only be Division_impossible. (True
    // invalid — x=Inf or y=0 — keeps its NaN expected.)
    private static (Verdict, string) remainderTruncNearArm(RosettaCase c, System.Func<Sys, Sys, Sys> op)
    {
        if (c.Operands.Count == 2 && d128.d128_isNaN(SerdeXchk.decode(c.Result)))
        {
            Sys mx = MsBits.toMs(SerdeXchk.decode(c.Operands[0]));
            Sys my = MsBits.toMs(SerdeXchk.decode(c.Operands[1]));
            if (Sys.IsFinite(mx) && !Sys.IsNaN(my) && !(my == Sys.Zero))
                return (Verdict.SkipExcluded, RDivImpossible);
        }
        return valueBinary(c, op, Nan.Oracle);
    }

    // fptest trap-wrap (§12): an overflow/underflow-trapped line carries the ±bias-scaled
    // WRAPPED result (the true value shifted to be representable). MS is non-trapping (754-2019
    // default), so it yields the TRUE ±Inf (overflow) / subnormal (underflow) natively. Recover
    // the true value by scaling the wrapped expected back by ±bias (range-clamps to ±Inf /
    // flushes to subnormal), then compare. Wrap is identified statically from the trap +
    // signaled-flag columns (the value is asserted; the 1985-trap flag column is not).
    private const int trapWrapBias = 9216;   // = 3·Emax/2 for decimal128

    private static d128 unwrapTrap(RosettaCase c, d128 expected)
    {
        if (c.Src != Source.Fptest) return expected;
        bool ovf = c.Traps.Contains('o') && c.ExpectedFlags.Contains('o');
        bool unf = c.Traps.Contains('u') && c.ExpectedFlags.Contains('u');
        if (!ovf && !unf) return expected;
        return D128LogBScaleB.d128_scaleB_ctxnull(expected, ovf ? trapWrapBias : -trapWrapBias, null);
    }

    private static (Verdict, string) compareValue(d128 got, d128 expected)
    {
        // Compare in the value domain: the port's serde is now the identity, so
        // corpus hex decodes to RAW bits — canonicalize both sides (the MS leg
        // is fed canonical operands by toMs, so got is normally canonical
        // already). The clause-5.5.2 cross-check compares raw bits separately.
        got = d128.d128_canonicalized(got);
        expected = d128.d128_canonicalized(expected);
        if (d128.d128_bitwiseEQ(got, expected)) return (Verdict.Pass, "");
        // Classify: same numeric value but different cohort member (quantum) vs a real
        // wrong value. A pure-cohort divergence is a quantum-selection difference, not a
        // value error. (Both non-NaN here; NaN results are handled/skipped upstream.)
        bool sameValue = !d128.d128_isNaN(got) && !d128.d128_isNaN(expected)
            && D128ArithCompare.cmp754Quiet(got, expected) == Comparison754.CMP754_EQ;
        string tag = sameValue ? "[COHORT]" : "[VALUE]";
        return (Verdict.Fail,
            $"{tag} got {D128Print.d128_format(got, D128Print.FORMAT_AUTO)} want {D128Print.d128_format(expected, D128Print.FORMAT_AUTO)}");
    }

    // MS.Parse follows .NET conventions; the port's parser follows GDAS (lenient specials +
    // underscores). Standard numerics agree (validated); the differences are catalogued, not failed.
    private const string RParseVocab = "MS.Parse rejects GDAS-lenient/special syntax (inf/qNaN/sNaN/payloads/underscores — .NET NumberStyles)";
    private const string RParseNaNSign = "FINDING: MS parses unsigned NaN as NEGATIVE (canonical -NaN, Decimal128.NaN=0xFC00) vs GDAS +NaN";

    private static (Verdict, string) parseArm(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        string s = c.Operands[0];
        bool ok;
        Sys parsed = default;
        try { parsed = Sys.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture); ok = true; }
        catch (FormatException) { ok = false; }
        catch (OverflowException) { ok = false; }
        if (c.Result == "FAIL")
            return ok ? (Verdict.Fail, $"[VALUE] parsed \"{s}\" but corpus expects FAIL") : (Verdict.Pass, "");
        if (!ok) return (Verdict.SkipExcluded, RParseVocab);   // MS rejects a string the port accepts
        d128 got = MsBits.toD128(parsed);
        d128 expected = d128.d128_canonicalized(SerdeXchk.decode(c.Result)); // raw hex under identity serde
        if (d128.d128_bitwiseEQ(got, expected)) return (Verdict.Pass, "");
        // Both NaN but not bit-equal ⇒ MS's canonical NaN sign (negative) — the finding, not a bug.
        if (d128.d128_isNaN(got) && d128.d128_isNaN(expected)) return (Verdict.SkipExcluded, RParseNaNSign);
        return (Verdict.Fail, $"[VALUE] \"{s}\" -> got {D128Print.d128_format(got, D128Print.FORMAT_AUTO)} want {D128Print.d128_format(expected, D128Print.FORMAT_AUTO)}");
    }

    // ---- GDAS to-scientific-string (clause 5.12) ----
    // Un-excluded 2026-08-02, after dotnet/runtime #131422 ("Ensure that Decimal32/64/128
    // ToString roundtrips and preserves the cohort") reached the rc.1 line in 26401.101.
    // Before that PR the G/R path emitted fixed-point unconditionally, so a positive quantum
    // exponent had no spelling and the result reparsed as a different cohort member — there was
    // nothing to test but a known-bad answer, hence the blanket exclusion.
    //
    // The clause-5.12 requirement is that the STRING recover the quantum on reparse, so that is
    // what is tested: exact spelling match passes; otherwise the MS string is reparsed and
    // compared bit-for-bit against the corpus expectation. That splits the two failure modes
    // that a plain string compare would conflate:
    //   quantum recovered, spelling differs  -> RFmtSpelling  (conformant per 5.12, .NET style)
    //   quantum NOT recovered               -> Fail          (the original finding, still live)
    // GDAS writes a bare exponent (1E+7, 0E+1); .NET routes through the shared FormatExponent
    // with minDigits:2 (1E+07, 0E+01), matching double/float/Half. IEEE 754-2019 §5.12.2
    // constrains the syntax and requires the roundtrip to recover the quantum, but says nothing
    // about exponent padding — so that divergence is permitted, and is recorded not failed.
    private const string RFmtSpelling =
        "FINDING: MS ToString recovers the quantum but pads the exponent to 2 digits (1E+07) where GDAS writes it bare (1E+7) — §5.12.2 constrains syntax + roundtrip, not padding";
    private const string RFmtSpecial =
        "MS ToString special-value spelling (Infinity / NaN payload) is not GDAS to-scientific-string vocabulary";

    private static (Verdict, string) toSciArm(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");

        d128 operand = SerdeXchk.decode(c.Operands[0]);
        string got = MsBits.toMs(operand).ToString("R", CultureInfo.InvariantCulture);
        if (got == c.Result) return (Verdict.Pass, "");

        // Specials: MS spells Infinity/NaN in .NET vocabulary and drops NaN payloads, and its own
        // output is not reparseable under NumberStyles.Float — a vocabulary gap, not a 5.12 defect.
        if (d128.d128_isNaN(operand) || d128.d128_isInfinite(operand))
            return (Verdict.SkipExcluded, RFmtSpecial);

        Sys back;
        try { back = Sys.Parse(got, NumberStyles.Float, CultureInfo.InvariantCulture); }
        catch (FormatException) { return (Verdict.Fail, $"[VALUE] \"{c.Operands[0]}\" -> MS emitted \"{got}\", which MS itself cannot reparse"); }
        catch (OverflowException) { return (Verdict.Fail, $"[VALUE] \"{c.Operands[0]}\" -> MS emitted \"{got}\", which overflows on reparse"); }

        d128 expected = SerdeXchk.decode(c.Result);
        if (d128.d128_bitwiseEQ(MsBits.toD128(back), expected))
            return (Verdict.SkipExcluded, RFmtSpelling);

        return (Verdict.Fail, $"[VALUE] \"{c.Operands[0]}\" -> got \"{got}\" want \"{c.Result}\" (reparse does not recover the quantum)");
    }

    private static (Verdict, string) predicate(RosettaCase c, System.Func<Sys, bool> pred)
    {
        if (c.Operands.Count != 1) return (Verdict.SkipUnsupported, "bad operand count");
        string got = pred(MsBits.toMs(SerdeXchk.decode(c.Operands[0]))) ? "1" : "0";
        if (got == c.Result) return (Verdict.Pass, "");
        return (Verdict.Fail, $"got {got} want {c.Result}");
    }

    // Integer comparison result (-1/0/1): the 4-way `compare` (synthesized) and the total-order
    // ops. Expected is a literal -1/0/1 or the sign of the decoded result d128. A NaN expected
    // means an unordered `compare` result (no MS scalar analog) → deferred.
    private static (Verdict, string) intCompare(RosettaCase c, System.Func<Sys, Sys, int> op)
    {
        if (c.Operands.Count != 2) return (Verdict.SkipUnsupported, "bad operand count");
        int expected;
        string r = c.Result;
        if (r == "-1" || r == "0" || r == "1") { expected = int.Parse(r); }
        else
        {
            d128 e = SerdeXchk.decode(r);
            if (d128.d128_isNaN(e)) return (Verdict.SkipNaNResult, "unordered compare — no MS scalar analog");
            expected = d128.d128_isSignMinus(e) ? -1 : (d128.d128_isZero(e) ? 0 : 1);
        }
        int got = op(MsBits.toMs(SerdeXchk.decode(c.Operands[0])),
                     MsBits.toMs(SerdeXchk.decode(c.Operands[1])));
        if (got == expected) return (Verdict.Pass, "");
        return (Verdict.Fail, $"[VALUE] got {got} want {expected}");
    }

    private static (Verdict, string) boolCompare(RosettaCase c, System.Func<Sys, Sys, bool> op)
    {
        if (c.Operands.Count != 2) return (Verdict.SkipUnsupported, "bad operand count");
        Sys x = MsBits.toMs(SerdeXchk.decode(c.Operands[0]));
        Sys y = MsBits.toMs(SerdeXchk.decode(c.Operands[1]));
        string got = op(x, y) ? "1" : "0";
        if (got == c.Result) return (Verdict.Pass, "");
        return (Verdict.Fail, $"got {got} want {c.Result}");
    }

    // Every operator the corpora carry that this dispatch does NOT drive, with the reason.
    // Preview 7.26376.106 made Decimal128 an IFloatingPointIeee754/IDecimalFloatingPointIeee754,
    // which un-excluded the fma/transcendental/round-integral/quantum/int-convert buckets; what
    // remains are MS's true residual gaps (no flags, no rounding-mode API, no §5.10 totalOrder,
    // and the specific missing ops below).
    private const string RNoCompound = "no compound API (IPowerFunctions is pow-only)";
    private const string RNoDivInt = "no divide-integer API";
    private const string RNoPowr = "no powr API (Pow is pow: powr differs on special cases, e.g. powr(1, inf) is NaN)";
    private const string RNoRSqrt = "no correctly rounded rSqrt API (only ReciprocalSqrtEstimate, which may be imprecise)";
    private const string RNoReduce = "no reduce/stripTrailingZeros API";
    private const string RNoEng = "no engineering-notation format (MS has no exponent-multiple-of-3 spelling)";
    private const string RNoFmtPortSpelling = "port-specific spelling (toExpString/toRawString/toIntelLibbidString), not a GDAS op";
    private const string RNoDec64 = "no decimal64 (bid64/dpd64) API";
    private const string RNoPred = "no signaling/quiet-NaN/class/canonical predicate";
    private const string RGdasArith = "GDAS arithmetic 0±x — port has no dispatch arm (Unsupported)";
    // Counted per-vector skips issued by the include arms (not per-op exclusions):
    private const string RIlogbSpecial = "logB/quantexp of 0/Inf/NaN — MS ILogB is int-only (C99 sentinels), no decimal analog";
    private const string RIntSentinel = "invalid int-convert (NaN/Inf/out-of-range) — sentinel value impl-defined, invalid flag unobservable";
    private const string RDivImpossible = "decNumber Division_impossible (quotient exceeds precision) — MS remainderTrunc/remainderNear are total";
    private const string RNoLogical = "no logical/shift/rotate op (decNumber integer op, not IEEE decimal128)";

    private static readonly Dictionary<string, string> excludeReasons = new()
    {
        // specific ops with no MS analog
        ["d128_compound_ctx"] = RNoCompound,
        ["d128_powr_ctx"] = RNoPowr,
        ["d128_rSqrt_ctx"] = RNoRSqrt,
        ["d128_divideInteger_ctx"] = RNoDivInt, ["divideint"] = RNoDivInt,
        ["d128_stripTrailingZeros"] = RNoReduce, ["reduce"] = RNoReduce,
        // formatting: to-scientific-string is now driven (see toSciArm). What stays excluded is
        // the engineering-notation family (no MS analog: .NET has no exponent-multiple-of-3
        // format) and the port's own raw/exp/Intel libbid spellings, which are not GDAS ops.
        ["d128_toExpString"] = RNoFmtPortSpelling, ["d128_toRawString"] = RNoFmtPortSpelling,
        ["d128_toIntelLibbidString"] = RNoFmtPortSpelling,
        ["d128_toEngString"] = RNoEng, ["toEng"] = RNoEng, ["toeng"] = RNoEng,
        // decNumber logical / shift / rotate integer ops (not IEEE decimal128)
        ["shift"] = RNoLogical, ["rotate"] = RNoLogical, ["and"] = RNoLogical, ["or"] = RNoLogical,
        ["xor"] = RNoLogical, ["invert"] = RNoLogical,
        // decimal64 serde (EncodeBinary/DecodeBinary are 128-bit only)
        ["d128_from_bid64"] = RNoDec64, ["d128_from_dpd64"] = RNoDec64,
        // GDAS unary arithmetic 0±x — no MS op and no port dispatch arm
        ["plus"] = RGdasArith, ["minus"] = RGdasArith,
        // predicates with no MS API (IsCanonical exists but `canonical` is the canonicalize
        // OP, which MS lacks; isZero moved to an include arm via generic math)
        ["d128_isSignaling"] = RNoPred, ["d128_isQNaN"] = RNoPred,
        ["d128_ieeeClass"] = RNoPred, ["class"] = RNoPred, ["d128_canonical"] = RNoPred, ["canonical"] = RNoPred,
    };
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;

namespace Decimal128.Tests;

//
// Rosetta — public-wrapper variant for C#.
//
// Drives the SAME corpora (native, dectest, fptest, Intel) through the PUBLIC
// Decimal128 / Context / Rounding API instead of the package-internal core, so
// this validates the WRAPPER's forwarding correctness — the thing the core-driven
// RosettaTests never touched. Green here means the public surface faithfully
// transduces the validated core for every exposed op.
//
// It reuses RosettaTests' neutral RosettaCase model, corpus loaders, parsers, and
// shared skip lists; only the dispatch and comparison differ:
//   - operands  -> public construction: Decimal128.FromDpd128 / FromBid128 for
//                  hex, Decimal128.ParseOrNaN for decimals, + Q/S NaN literals.
//   - operation -> public Decimal128 / Context / Rounding methods; flags via
//                  Context.RaisedFlags.
//   - result    -> compared by canonical BID pattern (ToBid128), rendered string,
//                  Int, or DecimalComparison.
//
// Rounding-bearing arithmetic/math ops are additionally evaluated through BOTH the
// flag-tracking Context (_ctx) and the flag-free Rounding (_rnd) surfaces and
// asserted bit-identical (ToBid128) — the shared _rnd-vs-_ctx cross-check every
// sibling port carries, driven from the corpus rather than a handful of literals.
//
// Every op the core runner dispatches has a case here
// (WrapperDispatchCoverageWorkOrder.md WC-1), so the only skips are the shared
// skip lists. Intel expected values go
// through the core runner's Intel expectation-normalize (NaN payload, min/max
// Number cohort) before the compare (WrapperIntelNormalizeWorkOrder.md
// WN-1/WN-2), so every Intel line is checked exactly; fptest trap-enabled lines
// are un-wrapped by the core runner's trap un-wrap (WrapperSkipParityWorkOrder.md
// WS-1/WS-2).
//

public class WrapperRosettaTests
{
    private readonly ITestOutputHelper output;

    public WrapperRosettaTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // MARK: - Operand / result decoding through the PUBLIC constructors

    private static Decimal128 decode(string s)
    {
        if (s == "#" || s == "S")
        {
            return Decimal128.SignalingNaN;
        }
        if (s == "Q")
        {
            return Decimal128.NaN;
        }
        if (s.Length > 0)
        {
            if (s[0] == '#')
            {
                // dectest "#"+DPD-hex: parse the exact 32-hex pattern with the
                // shared reader, then decode through the public DPD constructor.
                var (u, ok) = SerdeHexParse.dpd128ParseDecTestHex(s);
                if (ok)
                {
                    return Decimal128.FromDpd128(u.Value);
                }
            }
            else if (s[0] == '[')
            {
                var (u, ok) = SerdeHexParse.bid128ParseIntelHex(s);
                if (ok)
                {
                    return Decimal128.FromBid128(u.Value);
                }
            }
        }
        return Decimal128.ParseOrNaN(s);
    }

    private static Rounding? roundingFromToken(string tok)
    {
        return tok switch
        {
            "TIES_TO_EVEN" => Rounding.TiesToEven,
            "TIES_TO_AWAY" => Rounding.TiesToAway,
            "TOWARD_ZERO" => Rounding.TowardZero,
            "TOWARD_POSITIVE" => Rounding.TowardPositive,
            "TOWARD_NEGATIVE" => Rounding.TowardNegative,
            _ => null
        };
    }

    private static bool tryCtx(RosettaCase c, out Context ctx, out Rounding r)
    {
        var rr = roundingFromToken(c.Rounding);
        if (rr == null)
        {
            ctx = null!;
            r = default;
            return false;
        }
        r = rr.Value;
        ctx = new Context(r);
        return true;
    }

    private static string flagLetters(DecimalFlags f)
    {
        var sb = new StringBuilder();
        if ((f & DecimalFlags.Inexact) != 0) sb.Append('x');
        if ((f & DecimalFlags.Underflow) != 0) sb.Append('u');
        if ((f & DecimalFlags.Overflow) != 0) sb.Append('o');
        if ((f & DecimalFlags.DivisionByZero) != 0) sb.Append('z');
        if ((f & DecimalFlags.InvalidOperation) != 0) sb.Append('i');
        return sb.ToString();
    }

    // MARK: - Dispatch (public API only)

    private static (Outcome, string) dispatch(RosettaCase c)
    {
        // Intel lines may carry operands the op ignores (R-7); trim them as the core
        // harness does. The operand-count failure itself is the core runner's job.
        RosettaTests.fitOperands(c);
        switch (c.Operation)
        {
            // Binary arithmetic + pow — _ctx cross-checked against _rnd.
            case "d128_add_ctx":
            case "add":
                return binCross(c, (x, a, b) => x.Add(a, b), (x, a, b) => x.Add(a, b));
            case "d128_subtract_ctx":
            case "subtract":
                return binCross(c, (x, a, b) => x.Subtract(a, b), (x, a, b) => x.Subtract(a, b));
            case "d128_multiply_ctx":
            case "multiply":
                return binCross(c, (x, a, b) => x.Multiply(a, b), (x, a, b) => x.Multiply(a, b));
            case "d128_divide_ctx":
            case "divide":
                return binCross(c, (x, a, b) => x.Divide(a, b), (x, a, b) => x.Divide(a, b));
            case "d128_pow_ctx":
                return binCross(c, (x, a, b) => x.Pow(a, b), (x, a, b) => x.Pow(a, b));
            case "d128_fma_ctx":
            case "fma":
                return ternCross(c, (x, a, b, d) => x.FusedMultiplyAdd(a, b, d), (x, a, b, d) => x.FusedMultiplyAdd(a, b, d));

            // Unary math — _ctx cross-checked against _rnd.
            case "d128_sqrt_ctx":
            case "squareroot":
                return unCross(c, (x, a) => x.Sqrt(a), (x, a) => x.Sqrt(a));
            case "d128_square_ctx":
                return unCross(c, (x, a) => x.Square(a), (x, a) => x.Square(a));
            case "d128_exp_ctx":
                return unCross(c, (x, a) => x.Exp(a), (x, a) => x.Exp(a));
            case "d128_exp10_ctx":
                return unCross(c, (x, a) => x.Exp10(a), (x, a) => x.Exp10(a));
            case "d128_ln_ctx":
                return unCross(c, (x, a) => x.Ln(a), (x, a) => x.Ln(a));
            case "d128_log10_ctx":
                return unCross(c, (x, a) => x.Log10(a), (x, a) => x.Log10(a));
            case "d128_lnp1_ctx":
                return unCross(c, (x, a) => x.LnP1(a), (x, a) => x.LnP1(a));
            case "d128_log2p1_ctx":
                return unCross(c, (x, a) => x.Log2P1(a), (x, a) => x.Log2P1(a));
            case "d128_log10p1_ctx":
                return unCross(c, (x, a) => x.Log10P1(a), (x, a) => x.Log10P1(a));
            case "d128_expm1_ctx":
                return unCross(c, (x, a) => x.ExpM1(a), (x, a) => x.ExpM1(a));
            case "d128_exp10m1_ctx":
                return unCross(c, (x, a) => x.Exp10M1(a), (x, a) => x.Exp10M1(a));

            // (base, int exponent) math — _ctx cross-checked against _rnd.
            case "d128_pown_ctx":
                return intExpCross(c, (x, a, n) => x.Pow(a, n), (x, a, n) => x.Pow(a, n));
            case "d128_rootn_ctx":
                return intExpCross(c, (x, a, n) => x.RootN(a, n), (x, a, n) => x.RootN(a, n));
            case "d128_compound_ctx":
                return intExpCross(c, (x, a, n) => x.Compound(a, n), (x, a, n) => x.Compound(a, n));

            // Quantum — quantize is _ctx cross-checked against _rnd.
            case "d128_quantize_ctxnull":
            case "quantize":
                return binCross(c, (x, a, b) => x.Quantize(a, b), (x, a, b) => x.Quantize(a, b));

            // Remainder / integer division / logB — flag-tracked, no _rnd surface.
            case "d128_remainderTrunc_ctx":
            case "remainder":
                return binCtx(c, (x, a, b) => x.RemainderTrunc(a, b));
            case "d128_remainderNear_ctx":
            case "remaindernear":
                return binCtx(c, (x, a, b) => x.RemainderNear(a, b));
            case "d128_divideInteger_ctx":
            case "divideint":
                return binCtx(c, (x, a, b) => x.IntegerDivide(a, b));
            case "d128_logB_ctxnull":
            case "logb":
                return unCtx(c, (x, a) => x.ILogB(a));

            // Round-to-integral: signal-inexact form (flag-tracked) vs the directed
            // quiet forms on the Rounding direction (_rnd). The directed forms have
            // no public flag-tracking surface, so their invalid-on-sNaN flag is not
            // observable here — value only.
            case "d128_roundToIntegralSignalInexact":
            case "tointegralx":
                return unCtx(c, (x, a) => x.RoundToIntegral(a));
            case "d128_round_integral_nearest_even":
                return quiet(c, a => Rounding.TiesToEven.RoundToIntegral(a));
            case "d128_round_integral_nearest_away":
                return quiet(c, a => Rounding.TiesToAway.RoundToIntegral(a));
            case "d128_round_integral_zero":
                return quiet(c, a => Rounding.TowardZero.RoundToIntegral(a));
            case "d128_round_integral_positive":
                return quiet(c, a => Rounding.TowardPositive.RoundToIntegral(a));
            case "d128_round_integral_negative":
                return quiet(c, a => Rounding.TowardNegative.RoundToIntegral(a));

            // scaleB / stripTrailingZeros.
            case "d128_scaleB_ctxnull":
            case "scaleb":
                return checkScaleB(c);
            case "d128_stripTrailingZeros":
            case "reduce":
                return quiet(c, a => a.StripTrailingZeros());

            // Quantum exponent / same-quantum.
            case "d128_quantexp":
                return checkQuantExp(c);
            case "d128_isSameQuantum":
            case "samequantum":
                return boolNoFlag(c, (a, b) => a.SameQuantum(b));

            // Bit-level copy family (quiet). The sNaN-quieting / NaN-sign edge cases
            // that diverge from GDAS computational abs/minus are obsolete-style and
            // live in the shared dectest skip list, applied by shouldSkip.
            case "d128_copy":
            case "copy":
            case "d128_canonical":
            case "canonical":
                return quiet(c, a => a);
            // dectest computational abs / minus: value only, as the core runner (their
            // NaN-quieting / sNaN lines are in the shared dectest skip list).
            case "d128_abs":
            case "copyabs":
            case "abs":
                return quiet(c, a => a.Abs());
            case "d128_negate":
            case "copynegate":
            case "minus":
                return quiet(c, a => a.Negate());
            case "d128_nextUp_ctxnull":
            case "nextplus":
                return quiet(c, a => a.NextUp());
            case "d128_nextDown_ctxnull":
            case "nextminus":
                return quiet(c, a => a.NextDown());
            case "apply":
                return dispatchApply(c);

            // decimal64 -> decimal128 widening decode (exact) via the public
            // static FromBid64 / FromDpd64. Dedicated arm: the operand is a 16-hex
            // decimal64 word (parsed op-specifically), not the generic decode()
            // this harness uses elsewhere; the exact subset never signals.
            case "d128_from_bid64":
                return fromDecimal64(c, Decimal128.FromBid64);
            case "d128_from_dpd64":
                return fromDecimal64(c, Decimal128.FromDpd64);

            // Strict decimal-string -> Decimal128 parse through the public failable
            // TryParse. Native-only; the operand is the RAW string (NOT the generic
            // decode), and a FAIL result asserts TryParse returns false.
            case "d128_parse":
                return checkParse(c);

            // Classification predicates (no flags).
            case "d128_isSigned":
                return pred(c, a => a.IsNegative);
            case "d128_isInf":
                return pred(c, a => a.IsInfinity);
            case "d128_isFinite":
                return pred(c, a => a.IsFinite);
            case "d128_isNaN":
                return pred(c, a => a.IsNaN);
            case "d128_isSignaling":
                return pred(c, a => a.IsSignalingNaN);
            case "d128_isQNaN":
                return pred(c, a => a.IsNaN && !a.IsSignalingNaN);
            case "d128_isZero":
                return pred(c, a => a.IsZero);
            case "d128_fitsInt64":
                return pred(c, a => a.FitsInt64);
            case "d128_fitsUInt64":
                return pred(c, a => a.FitsUInt64);
            case "d128_isNormal":
                return pred(c, a => a.IsNormal);
            case "d128_isSubnormal":
                return pred(c, a => a.IsSubnormal);
            case "d128_ieeeClass":
            case "class":
                return checkClass(c);

            // Three-way comparisons.
            case "d128_compare_ctx":
            case "compare":
                return checkCompare(c, false);
            case "d128_compareSignaling_ctx":
            case "comparesig":
                return checkCompare(c, true);
            case "comparetotal":
                return checkCompareInt(c, (a, b) => a.TotalOrdering(b));
            case "comparetotmag":
                return checkCompareInt(c, (a, b) => a.TotalMagnitudeOrdering(b));
            case "d128_totalOrder":
                return boolNoFlag(c, (a, b) => a.IsTotallyOrdered(b));
            case "d128_totalOrderMag":
                return boolNoFlag(c, (a, b) => a.IsTotallyOrderedByMagnitude(b));

            // IEEE comparison predicate family — derived from the three-way public
            // Compare / CompareSignaling result (the surface the family reduces to).
            case "d128_isEqual_ctx":
            case "d128_isNotEqual_ctx":
            case "d128_isLess_ctx":
            case "d128_isLessEqual_ctx":
            case "d128_isLessUnordered_ctx":
            case "d128_isGreater_ctx":
            case "d128_isGreaterEqual_ctx":
            case "d128_isGreaterUnordered_ctx":
            case "d128_isNotGreater_ctx":
            case "d128_isNotLess_ctx":
            case "d128_isOrdered_ctx":
            case "d128_isUnordered_ctx":
                return predCmp(c, false);
            case "d128_isEqualSignaling_ctx":
            case "d128_isNotEqualSignaling_ctx":
            case "d128_isLessSignaling_ctx":
            case "d128_isLessEqualSignaling_ctx":
            case "d128_isLessUnorderedSignaling_ctx":
            case "d128_isGreaterSignaling_ctx":
            case "d128_isGreaterEqualSignaling_ctx":
            case "d128_isGreaterUnorderedSignaling_ctx":
            case "d128_isNotGreaterSignaling_ctx":
            case "d128_isNotLessSignaling_ctx":
            case "d128_isOrderedSignaling_ctx":
            case "d128_isUnorderedSignaling_ctx":
                return predCmp(c, true);

            // IEEE 754-2019 minimum/maximum families → the flag-tracking Context
            // forms. Propagating (Minimum/Maximum/…Magnitude) and the "Number"
            // siblings all raise invalidOperation on a signaling NaN; both route
            // through the context so raised flags are validated against the corpus.
            case "d128_minimum_ctx":
                return binCtx(c, (ctx, a, b) => ctx.Minimum(a, b));
            case "d128_maximum_ctx":
                return binCtx(c, (ctx, a, b) => ctx.Maximum(a, b));
            case "d128_minimumMagnitude_ctx":
                return binCtx(c, (ctx, a, b) => ctx.MinimumMagnitude(a, b));
            case "d128_maximumMagnitude_ctx":
                return binCtx(c, (ctx, a, b) => ctx.MaximumMagnitude(a, b));
            // The bare dectest min / max / minmag / maxmag tokens run as the Number
            // forms, as in the core runner and Swift's.
            case "d128_minimumNumber_ctx":
            case "min":
                return binCtx(c, (ctx, a, b) => ctx.MinimumNumber(a, b));
            case "d128_maximumNumber_ctx":
            case "max":
                return binCtx(c, (ctx, a, b) => ctx.MaximumNumber(a, b));
            case "d128_minimumMagnitudeNumber_ctx":
            case "minmag":
                return binCtx(c, (ctx, a, b) => ctx.MinimumMagnitudeNumber(a, b));
            case "d128_maximumMagnitudeNumber_ctx":
            case "maxmag":
                return binCtx(c, (ctx, a, b) => ctx.MaximumMagnitudeNumber(a, b));

            // Formatting.
            case "d128_toString":
                return checkFormat(c, null);
            case "d128_toExpString":
                return checkFormat(c, "e");
            case "d128_toEngString":
                return checkFormat(c, "eng");
            case "d128_toRawString":
                return checkFormat(c, "raw");
            // dectest to-string conversions: the operand is parsed in the case's
            // context (rounding to 34 digits, raising flags), then rendered.
            case "tosci":
                return checkDectestFormat(c, null);
            case "toeng":
                return checkDectestFormat(c, "eng");
            case "d128_copySign":
            case "copysign":
                return binQuiet(c, (a, b) => Decimal128.CopySign(a, b));

            // Convert to Int64 — 5 directions x {quiet, signal-inexact}. The op fixes
            // the direction; with flags wanted that is a Context whose Rounding is
            // that direction (modifier-as-receiver — no rounding parameter).
            case "d128_to_int64_rnint":
                return checkToInt64(c, Rounding.TiesToEven, false);
            case "d128_to_int64_rninta":
                return checkToInt64(c, Rounding.TiesToAway, false);
            case "d128_to_int64_ceil":
                return checkToInt64(c, Rounding.TowardPositive, false);
            case "d128_to_int64_floor":
                return checkToInt64(c, Rounding.TowardNegative, false);
            case "d128_to_int64_int":
                return checkToInt64(c, Rounding.TowardZero, false);
            case "d128_to_int64_xrnint":
                return checkToInt64(c, Rounding.TiesToEven, true);
            case "d128_to_int64_xrninta":
                return checkToInt64(c, Rounding.TiesToAway, true);
            case "d128_to_int64_xceil":
                return checkToInt64(c, Rounding.TowardPositive, true);
            case "d128_to_int64_xfloor":
                return checkToInt64(c, Rounding.TowardNegative, true);
            case "d128_to_int64_xint":
                return checkToInt64(c, Rounding.TowardZero, true);

            // Convert to UInt64 — the unsigned twin, same 5 directions x
            // {quiet, signal-inexact}, driven through Context.ToUInt64 / ToUInt64Exact.
            case "d128_to_uint64_rnint":
                return checkToUInt64(c, Rounding.TiesToEven, false);
            case "d128_to_uint64_rninta":
                return checkToUInt64(c, Rounding.TiesToAway, false);
            case "d128_to_uint64_ceil":
                return checkToUInt64(c, Rounding.TowardPositive, false);
            case "d128_to_uint64_floor":
                return checkToUInt64(c, Rounding.TowardNegative, false);
            case "d128_to_uint64_int":
                return checkToUInt64(c, Rounding.TowardZero, false);
            case "d128_to_uint64_xrnint":
                return checkToUInt64(c, Rounding.TiesToEven, true);
            case "d128_to_uint64_xrninta":
                return checkToUInt64(c, Rounding.TiesToAway, true);
            case "d128_to_uint64_xceil":
                return checkToUInt64(c, Rounding.TowardPositive, true);
            case "d128_to_uint64_xfloor":
                return checkToUInt64(c, Rounding.TowardNegative, true);
            case "d128_to_uint64_xint":
                return checkToUInt64(c, Rounding.TowardZero, true);


            // Intel-only conversions (RosettaCoveragePartitionWorkOrder.md Phase 1).
            case "from_int64":
                if (!long.TryParse(c.Operands[0], out long i64)) return (Outcome.Unsupported, "non-integer from_int64 operand");
                return compareValue(c, new Decimal128(i64), null, false, null);
            case "from_uint64":
                if (!ulong.TryParse(c.Operands[0], out ulong u64)) return (Outcome.Unsupported, "non-integer from_uint64 operand");
                return compareValue(c, new Decimal128(u64), null, false, null);
            case "parse_ctx":
            {
                // Rounding parse: the context's direction, flags into the context.
                if (!tryCtx(c, out var pctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
                return compareValue(c, pctx.ParseOrNaN(c.Operands[0]), pctx, true, null);
            }
            case "round_integral_mode":
            {
                // Quiet round-to-integral in the case's direction (flag-free public form).
                if (!tryCtx(c, out _, out var rr)) return (Outcome.Unsupported, "unsupported rounding");
                return quiet(c, a => rr.RoundToIntegral(a));
            }
            case "to_int64_xmode":
            {
                // Convert to Int64, signaling inexact, in the case's direction.
                if (!tryCtx(c, out _, out var rr)) return (Outcome.Unsupported, "unsupported rounding");
                return checkToInt64(c, rr, true);
            }

            default:
                return (Outcome.Unsupported, "no wrapper dispatch arm for " + c.Operation);
        }
    }

    // MARK: - Dispatch helpers

    private static (Outcome, string) binCross(
        RosettaCase c,
        Func<Context, Decimal128, Decimal128, Decimal128> ctxOp,
        Func<Rounding, Decimal128, Decimal128, Decimal128> rndOp)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out var r)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 x = decode(c.Operands[0]);
        Decimal128 y = decode(c.Operands[1]);
        Decimal128 ctxRes = ctxOp(ctx, x, y);
        Decimal128 rndRes = rndOp(r, x, y);
        var (rndOK, rndDiag) = crossCheck(ctxRes, rndRes);
        if (!rndOK) return (Outcome.Fail, rndDiag);
        return compareValue(c, ctxRes, ctx, true, null);
    }

    private static (Outcome, string) unCross(
        RosettaCase c,
        Func<Context, Decimal128, Decimal128> ctxOp,
        Func<Rounding, Decimal128, Decimal128> rndOp)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out var r)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 x = decode(c.Operands[0]);
        Decimal128 ctxRes = ctxOp(ctx, x);
        Decimal128 rndRes = rndOp(r, x);
        var (rndOK, rndDiag) = crossCheck(ctxRes, rndRes);
        if (!rndOK) return (Outcome.Fail, rndDiag);
        return compareValue(c, ctxRes, ctx, true, null);
    }

    private static (Outcome, string) ternCross(
        RosettaCase c,
        Func<Context, Decimal128, Decimal128, Decimal128, Decimal128> ctxOp,
        Func<Rounding, Decimal128, Decimal128, Decimal128, Decimal128> rndOp)
    {
        if (c.Operands.Count != 3) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out var r)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 a = decode(c.Operands[0]);
        Decimal128 b = decode(c.Operands[1]);
        Decimal128 d = decode(c.Operands[2]);
        Decimal128 ctxRes = ctxOp(ctx, a, b, d);
        Decimal128 rndRes = rndOp(r, a, b, d);
        var (rndOK, rndDiag) = crossCheck(ctxRes, rndRes);
        if (!rndOK) return (Outcome.Fail, rndDiag);
        return compareValue(c, ctxRes, ctx, true, null);
    }

    private static (Outcome, string) intExpCross(
        RosettaCase c,
        Func<Context, Decimal128, int, Decimal128> ctxOp,
        Func<Rounding, Decimal128, int, Decimal128> rndOp)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out var r)) return (Outcome.Unsupported, "unsupported rounding");
        if (!int.TryParse(c.Operands[1], out int n)) return (Outcome.Unsupported, "non-integer exponent");
        Decimal128 x = decode(c.Operands[0]);
        Decimal128 ctxRes = ctxOp(ctx, x, n);
        Decimal128 rndRes = rndOp(r, x, n);
        var (rndOK, rndDiag) = crossCheck(ctxRes, rndRes);
        if (!rndOK) return (Outcome.Fail, rndDiag);
        return compareValue(c, ctxRes, ctx, true, null);
    }

    // Binary op tracked through the context only (no flag-free _rnd surface).
    private static (Outcome, string) binCtx(RosettaCase c, Func<Context, Decimal128, Decimal128, Decimal128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 z = op(ctx, decode(c.Operands[0]), decode(c.Operands[1]));
        return compareValue(c, z, ctx, true, null);
    }

    private static (Outcome, string) unCtx(RosettaCase c, Func<Context, Decimal128, Decimal128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 z = op(ctx, decode(c.Operands[0]));
        return compareValue(c, z, ctx, true, null);
    }

    // Quiet unary op — no observable flags through the public API.
    private static (Outcome, string) quiet(RosettaCase c, Func<Decimal128, Decimal128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        Decimal128 z = op(decode(c.Operands[0]));
        return compareValue(c, z, null, false, null);
    }

    // Quiet binary op — no observable flags through the public API.
    private static (Outcome, string) binQuiet(RosettaCase c, Func<Decimal128, Decimal128, Decimal128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        Decimal128 z = op(decode(c.Operands[0]), decode(c.Operands[1]));
        return compareValue(c, z, null, false, null);
    }

    // decimal64 -> decimal128 widening decode through the public static decode.
    // Operand parsed op-specifically as a 16-hex decimal64 word (RosettaTests
    // .decode64Hex), NOT the generic decode(); result compared by BID pattern.
    private static (Outcome, string) fromDecimal64(RosettaCase c, Func<ulong, Decimal128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        Decimal128 z = op(RosettaTests.decode64Hex(c.Operands[0]));
        Decimal128 expected = decode(c.Result);
        if (z.ToBid128() == expected.ToBid128() && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {z} want {c.Result}");
    }

    // Strict parse through the public failable TryParse. RAW operand; a FAIL result
    // is an UNCONDITIONAL pass when the parse correctly rejects (parse-failed), else
    // a hard fail; a success line compares the parsed value (flags not checked).
    private static (Outcome, string) checkParse(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        bool ok = Decimal128.TryParse(c.Operands[0], out Decimal128 v);
        if (c.Result == "FAIL")
        {
            if (!ok)
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"'{c.Operands[0]}' should have failed to parse but got {v}");
        }
        if (!ok)
        {
            return (Outcome.Fail, $"'{c.Operands[0]}' unexpectedly failed to parse");
        }
        return compareValue(c, v, null, false, null);
    }

    private static (bool, string) crossCheck(Decimal128 ctxRes, Decimal128 rndRes)
    {
        if (ctxRes.ToBid128() == rndRes.ToBid128())
        {
            return (true, "");
        }
        return (false, $"_rnd vs _ctx diverge: ctx {ctxRes} rnd {rndRes} (wrapper surfaces must be bit-identical)");
    }

    // MARK: - Value / flag comparison

    private static (Outcome, string) compareValue(RosettaCase c, Decimal128 actual, Context? ctx, bool checkFlags, string? unused)
    {
        if (c.Src == Source.Fptest)
        {
            return compareFptest(c, actual, ctx, checkFlags);
        }

        UInt128 expected = decode(c.Result).ToBid128();
        if (c.Src == Source.Intel)
        {
            // Intel's first-NaN-wins payload and min/max Number cohort picks →
            // the library's, exactly as the core runner rewrites them
            // (WrapperIntelNormalizeWorkOrder.md WN-1/WN-2).
            var operands = new List<UInt128>();
            foreach (var op in c.Operands)
            {
                operands.Add(decode(op).ToBid128());
            }
            expected = RosettaTests.intelPublicExpected(c.Operation, operands, expected);
        }
        bool valueOK = actual.ToBid128() == expected;

        bool flagsOK = (!checkFlags) || flagsMatch(c, ctx);
        if (valueOK && flagsOK)
        {
            return (Outcome.Pass, "");
        }
        string gotFlags = ctx != null ? flagLetters(ctx.RaisedFlags) : "";
        return (Outcome.Fail, $"value got {actual} want {c.Result} " + (valueOK ? "(ok)" : "(MISMATCH)")
            + $"; flags got {gotFlags} want {c.ExpectedFlags} " + (flagsOK ? "(ok)" : "(MISMATCH)"));
    }

    private static (Outcome, string) compareFptest(RosettaCase c, Decimal128 actual, Context? ctx, bool checkFlags)
    {
        if (c.Result == "#")
        {
            return verifyFptestFlags(ctx != null ? flagLetters(ctx.RaisedFlags) : "", c.ExpectedFlags);
        }
        Decimal128 expected = decode(c.Result);
        if (actual.ToBid128() == expected.ToBid128())
        {
            return verifyFptestFlags(ctx != null ? flagLetters(ctx.RaisedFlags) : "", c.ExpectedFlags);
        }
        if (!string.IsNullOrEmpty(c.Traps) && ctx != null)
        {
            // Trap-enabled overflow/underflow line: the expected value is the 1985
            // trap handler's (exponent offset by ±9216). Un-wrap it with the core
            // runner's un-wrap, assert the value, and skip the flag check (trapped
            // flags follow 1985 conventions) — exactly as the core runner does
            // (WrapperSkipParityWorkOrder.md WS-1/WS-2).
            bool overflowed = (ctx.RaisedFlags & DecimalFlags.Overflow) != 0;
            UInt128? unwrapped = RosettaTests.fptestTrapUnwrapPublic(c, actual.ToBid128(), expected.ToBid128(), overflowed);
            if (unwrapped.HasValue)
            {
                return (unwrapped.Value == actual.ToBid128())
                    ? (Outcome.Pass, "")
                    : (Outcome.Fail, $"trap-unwrap mismatch: got {actual} want {Decimal128.FromBid128(unwrapped.Value)}");
            }
        }
        return (Outcome.Fail, $"value got {actual} want {c.Result} (MISMATCH)");
    }

    private static (Outcome, string) verifyFptestFlags(string obs, string exp)
    {
        // fptest tininess (underflow) detection diverges; strip 'u' both sides.
        string obsSinU = removingChar(obs, 'u');
        string expSinU = removingChar(exp, 'u');
        if (obs.Contains('u') && !exp.Contains('u'))
        {
            return (Outcome.Fail, $"reported underflow but fptest did not: obs '{obs}' exp '{exp}'");
        }
        if (obsSinU != expSinU)
        {
            return (Outcome.Fail, $"flags obs '{obs}' exp '{exp}' (u-stripped)");
        }
        return (Outcome.Pass, "");
    }

    private static string removingChar(string s, char c)
    {
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (ch != c) sb.Append(ch);
        }
        return sb.ToString();
    }

    private static bool flagsMatch(RosettaCase c, Context? ctx)
    {
        string got = ctx != null ? flagLetters(ctx.RaisedFlags) : "";
        return got == c.ExpectedFlags;
    }

    // MARK: - Predicate / comparison / bool

    private static (Outcome, string) pred(RosettaCase c, Func<Decimal128, bool> body)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        string got = body(decode(c.Operands[0])) ? "1" : "0";
        if (got == c.Result)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) boolNoFlag(RosettaCase c, Func<Decimal128, Decimal128, bool> body)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        string got = body(decode(c.Operands[0]), decode(c.Operands[1])) ? "1" : "0";
        if (got == c.Result)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkCompare(RosettaCase c, bool signaling)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 x = decode(c.Operands[0]);
        Decimal128 y = decode(c.Operands[1]);
        DecimalComparison got = signaling ? ctx.ComparePartialSignaling(x, y) : ctx.ComparePartial(x, y);

        DecimalComparison want;
        string exp = c.Result;
        if (exp == "-1") want = DecimalComparison.Less;
        else if (exp == "0") want = DecimalComparison.Equal;
        else if (exp == "1") want = DecimalComparison.Greater;
        else
        {
            // A NaN spelling, or dqCanonical's DPD bit pattern (-1, 0, 1, or a NaN):
            // decode and classify by NaN / zero / sign, as the core does.
            Decimal128 d = decode(exp);
            if (d.IsNaN) want = DecimalComparison.Unordered;
            else if (d.IsZero) want = DecimalComparison.Equal;
            else if (d.IsNegative) want = DecimalComparison.Less;
            else want = DecimalComparison.Greater;
        }

        bool valueOK = got == want;
        bool flagsOK = flagsMatch(c, ctx);
        if (valueOK && flagsOK)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"cmp got {got} want {exp} " + (valueOK ? "(ok)" : "(MISMATCH)")
            + $"; flags got {flagLetters(ctx.RaisedFlags)} want {c.ExpectedFlags} " + (flagsOK ? "(ok)" : "(MISMATCH)"));
    }

    private static (Outcome, string) predCmp(RosettaCase c, bool signaling)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        Decimal128 x = decode(c.Operands[0]);
        Decimal128 y = decode(c.Operands[1]);

        // (1) derived = boolean reduced from the three-way public compare. This call
        // is ALSO the flag source: quiet raises invalid on sNaN, signaling on any
        // NaN, accumulated into ctx (the surface the corpus flags are pinned to).
        DecimalComparison cmp = signaling ? ctx.ComparePartialSignaling(x, y) : ctx.ComparePartial(x, y);
        bool derived = predicateBool(cmp, c.Operation);

        // (2) actual = the REAL public wrapper predicate method for this op. Quiet
        // predicates live on the value type (flag-free — they do not touch ctx);
        // signaling predicates live on the Context receiver and raise into the SAME
        // ctx (invalid is idempotent, so re-raising after CompareSignaling is fine).
        bool? actualOpt = predicateActual(c.Operation, x, y, ctx);
        if (actualOpt == null)
        {
            // No mapped wrapper method (e.g. the *Signaling variants absent from the
            // corpus) — fall back to derived-only validation.
            return validatePred(c, ctx, derived);
        }
        bool actual = actualOpt.Value;

        // Cross-check: the real method MUST agree with the three-way reduction.
        if (actual != derived)
        {
            return (Outcome.Fail,
                $"pred {c.Operation}: wrapper method returned {(actual ? "1" : "0")} but three-way "
                + $"reduction derived {(derived ? "1" : "0")} (MISMATCH); case: {c.Text}");
        }

        // Method agrees with derived — validate it against the corpus + flags exactly
        // as before, feeding the real method's result.
        return validatePred(c, ctx, actual);
    }

    private static (Outcome, string) validatePred(RosettaCase c, Context ctx, bool got)
    {
        bool valueOK = (got ? "1" : "0") == c.Result;
        bool flagsOK = flagsMatch(c, ctx);
        if (valueOK && flagsOK)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"pred got {(got ? "1" : "0")} want {c.Result} " + (valueOK ? "(ok)" : "(MISMATCH)")
            + $"; flags got {flagLetters(ctx.RaisedFlags)} want {c.ExpectedFlags} " + (flagsOK ? "(ok)" : "(MISMATCH)"));
    }

    // Invoke the actual public wrapper predicate method for the op. Returns null for
    // ops with no mapped wrapper surface (the *Signaling variants not in the corpus).
    private static bool? predicateActual(string op, Decimal128 x, Decimal128 y, Context ctx)
    {
        switch (op)
        {
            // Quiet — on the value type (flag-free).
            case "d128_isEqual_ctx": return x.Equal(y);
            case "d128_isNotEqual_ctx": return x.NotEqual(y);
            case "d128_isLess_ctx": return x.Less(y);
            case "d128_isLessEqual_ctx": return x.LessOrEqual(y);
            case "d128_isGreater_ctx": return x.Greater(y);
            case "d128_isGreaterEqual_ctx": return x.GreaterOrEqual(y);
            case "d128_isUnordered_ctx": return x.IsUnordered(y);
            case "d128_isNotGreater_ctx": return x.NotGreater(y);
            case "d128_isNotLess_ctx": return x.NotLess(y);
            case "d128_isOrdered_ctx": return x.IsOrdered(y);
            case "d128_isGreaterUnordered_ctx": return x.GreaterUnordered(y);
            case "d128_isLessUnordered_ctx": return x.LessUnordered(y);
            // Signaling — on the Context receiver (raises into ctx).
            case "d128_isLessSignaling_ctx": return ctx.LessSignaling(x, y);
            case "d128_isLessEqualSignaling_ctx": return ctx.LessOrEqualSignaling(x, y);
            case "d128_isGreaterSignaling_ctx": return ctx.GreaterSignaling(x, y);
            case "d128_isGreaterEqualSignaling_ctx": return ctx.GreaterOrEqualSignaling(x, y);
            case "d128_isNotGreaterSignaling_ctx": return ctx.NotGreaterSignaling(x, y);
            case "d128_isNotLessSignaling_ctx": return ctx.NotLessSignaling(x, y);
            case "d128_isGreaterUnorderedSignaling_ctx": return ctx.GreaterUnorderedSignaling(x, y);
            case "d128_isLessUnorderedSignaling_ctx": return ctx.LessUnorderedSignaling(x, y);
            default: return null;
        }
    }

    private static bool predicateBool(DecimalComparison cmp, string op)
    {
        bool lt = cmp == DecimalComparison.Less;
        bool eq = cmp == DecimalComparison.Equal;
        bool gt = cmp == DecimalComparison.Greater;
        bool un = cmp == DecimalComparison.Unordered;
        switch (op)
        {
            case "d128_isEqual_ctx":
            case "d128_isEqualSignaling_ctx":
                return eq;
            case "d128_isNotEqual_ctx":
            case "d128_isNotEqualSignaling_ctx":
                return !eq;
            case "d128_isLess_ctx":
            case "d128_isLessSignaling_ctx":
                return lt;
            case "d128_isLessEqual_ctx":
            case "d128_isLessEqualSignaling_ctx":
                return lt || eq;
            case "d128_isGreater_ctx":
            case "d128_isGreaterSignaling_ctx":
                return gt;
            case "d128_isGreaterEqual_ctx":
            case "d128_isGreaterEqualSignaling_ctx":
                return gt || eq;
            case "d128_isNotGreater_ctx":
            case "d128_isNotGreaterSignaling_ctx":
                return !gt;
            case "d128_isNotLess_ctx":
            case "d128_isNotLessSignaling_ctx":
                return !lt;
            case "d128_isOrdered_ctx":
            case "d128_isOrderedSignaling_ctx":
                return !un;
            case "d128_isUnordered_ctx":
            case "d128_isUnorderedSignaling_ctx":
                return un;
            case "d128_isLessUnordered_ctx":
            case "d128_isLessUnorderedSignaling_ctx":
                return lt || un;
            case "d128_isGreaterUnordered_ctx":
            case "d128_isGreaterUnorderedSignaling_ctx":
                return gt || un;
            default:
                return false;
        }
    }

    private static (Outcome, string) checkCompareInt(RosettaCase c, Func<Decimal128, Decimal128, DecimalComparison> body)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        int got = totalToInt(body(decode(c.Operands[0]), decode(c.Operands[1])));
        int expected;
        if (c.Result == "-1" || c.Result == "0" || c.Result == "1")
        {
            expected = int.Parse(c.Result);
        }
        else
        {
            Decimal128 e = decode(c.Result);
            if (e.IsNegative) expected = -1;
            else if (e.IsZero) expected = 0;
            else expected = 1;
        }
        if (got == expected)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {expected}");
    }

    private static int totalToInt(DecimalComparison c)
    {
        return c switch
        {
            DecimalComparison.Less => -1,
            DecimalComparison.Greater => 1,
            _ => 0
        };
    }

    // MARK: - Class / quantExp / scaleB / toInt64 / format / apply

    private static readonly string[] classStrings =
    {
        "sNaN", "NaN", "-Infinity", "-Normal", "-Subnormal", "-Zero", "+Zero", "+Subnormal", "+Normal", "+Infinity"
    };

    private static (Outcome, string) checkClass(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        int cls = (int)decode(c.Operands[0]).DecimalClass;
        string got = c.Src == Source.Intel ? cls.ToString() : classStrings[cls];
        if (got == c.Result && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkQuantExp(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        long got = ctx.QuantumExponent(decode(c.Operands[0]));
        long expected = long.Parse(c.Result);
        if (got == expected && flagsMatch(c, ctx))
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags {flagLetters(ctx.RaisedFlags)} want {expected} flags {c.ExpectedFlags}");
    }

    private static (Outcome, string) checkScaleB(RosettaCase c)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        if (!long.TryParse(c.Operands[1], out long n64)) return (Outcome.Unsupported, "non-integer exponent");
        // Intel's scalbln carries exponents beyond int; any |n| that large saturates.
        int n = (int)Math.Clamp(n64, int.MinValue, int.MaxValue);
        Decimal128 z = ctx.ScaleB(decode(c.Operands[0]), n);
        return compareValue(c, z, ctx, true, null);
    }

    private static (Outcome, string) checkToInt64(RosettaCase c, Rounding direction, bool exact)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        // The op fixes the direction; the context carries it (and the flags).
        var ctx = new Context(direction);
        Decimal128 x = decode(c.Operands[0]);
        long got = exact ? ctx.ToInt64Exact(x) : ctx.ToInt64(x);
        long expected;
        if (!long.TryParse(c.Result, out expected))
        {
            expected = long.MinValue;
        }
        if (got == expected && flagsMatch(c, ctx))
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags {flagLetters(ctx.RaisedFlags)} want {expected} flags {c.ExpectedFlags}");
    }

    // Convert-to-UInt64 through the public Context.ToUInt64 / ToUInt64Exact. Expected
    // can exceed Int64.MaxValue (reaches 2^64-1 and Intel's 2^63 invalid sentinel),
    // so parse as ulong. On an invalid conversion the value is implementation-defined
    // (our wrapper returns 0, Intel a sentinel), so once 'i' is raised only the flag
    // is checked.
    private static (Outcome, string) checkToUInt64(RosettaCase c, Rounding direction, bool exact)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        var ctx = new Context(direction);
        Decimal128 x = decode(c.Operands[0]);
        ulong got = exact ? ctx.ToUInt64Exact(x) : ctx.ToUInt64(x);
        ulong expected;
        if (!ulong.TryParse(c.Result, out expected))
        {
            expected = 0;
        }
        bool invalid = flagLetters(ctx.RaisedFlags).Contains('i');
        bool valueOK = (got == expected) || (invalid && got == 0);
        if (valueOK && flagsMatch(c, ctx))
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags {flagLetters(ctx.RaisedFlags)} want {expected} flags {c.ExpectedFlags}");
    }

    private static (Outcome, string) checkFormat(RosettaCase c, string? format)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        string got = decode(c.Operands[0]).ToString(format);
        if (got == c.Result && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkDectestFormat(RosettaCase c, string? format)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        if (!tryCtx(c, out var ctx, out _)) return (Outcome.Unsupported, "unsupported rounding");
        string got = ctx.ParseOrNaN(c.Operands[0]).ToString(format);
        if (got == c.Result && flagsMatch(c, ctx))
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags {flagLetters(ctx.RaisedFlags)} want {c.Result} flags {c.ExpectedFlags}");
    }

    // GDAS apply (dqEncode): "#"+hex result tests the DPD encoder; otherwise it is
    // a decode→toString round trip.
    private static (Outcome, string) dispatchApply(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        Decimal128 val = decode(c.Operands[0]);
        if (c.Result.StartsWith("#"))
        {
            UInt128 dpd = val.ToDpd128();
            ulong hi = (ulong)(dpd >> 64);
            ulong lo = (ulong)dpd;
            string got = $"#{hi:X16}{lo:X16}";
            if (string.Equals(got, c.Result, StringComparison.OrdinalIgnoreCase))
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"encode got {got} want {c.Result}");
        }
        string rendered = val.ToString();
        if (rendered == c.Result)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"decode got {rendered} want {c.Result}");
    }

    // MARK: - Runner

    private RosettaResult run(List<RosettaCase> cases)
    {
        var res = new RosettaResult { Total = cases.Count };
        foreach (var c in cases)
        {
            if (RosettaTests.shouldSkip(c))
            {
                res.Total--;
                res.Skipped++;
                res.SkippedCases.Add(c.Text);
                continue;
            }
            var (outc, diag) = dispatch(c);
            switch (outc)
            {
                case Outcome.Pass:
                    res.Passed++;
                    break;
                case Outcome.Fail:
                    res.Failed++;
                    RosettaResult.tally(res.FailedByOp, c.Operation);
                    if (res.Failures.Count < 50)
                    {
                        res.Failures.Add(c.Text + " :: " + diag);
                    }
                    break;
                case Outcome.Unsupported:
                    res.Unsupported++;
                    RosettaResult.tally(res.UnsupportedByOp, c.Operation);
                    RosettaResult.tally(res.UnsupportedByReason, diag);
                    break;
            }
        }
        return res;
    }

    private void report(string label, RosettaResult r)
    {
        output.WriteLine($"wrapper {label}: {r.Total} cases - {r.Passed} passed, {r.Unsupported} unsupported, {r.Failed} failed");
        foreach (var kv in r.UnsupportedByReason)
        {
            output.WriteLine($"    skip {kv.Value}x  {kv.Key}");
        }
        if (r.Failed != 0)
        {
            foreach (var f in r.Failures)
            {
                output.WriteLine("FAIL: " + f);
            }
        }
    }

    // MARK: - Gates (public API, gate 0 failures)

    // native.index minus this port's wrapper exclusions (NativeCorpus.cs), one test per file.
    public static IEnumerable<object[]> NativeFiles => NativeRun.Files("wrapper");

    [Theory]
    [MemberData(nameof(NativeFiles))]
    public void TestWrapperRosettaNative(string file)
    {
        NativeRun.Check("wrapper", file, run, NativeRun.WrapperNotExposed, output.WriteLine);
    }

    [Fact]
    public void TestWrapperRosettaNativeSelection()
    {
        NativeRun.CheckSelection("wrapper", output.WriteLine);
    }

    [Fact]
    public void TestWrapperRosettaDectestEncode()
    {
        string path = Path.Combine(RosettaTests.ResourcesPath, "dectest", "dqEncode.decTest");
        var r = run(RosettaTests.loadDectestFile(path));
        report("dqEncode", r);
        Assert.Equal(0, r.Failed);
        Assert.True(r.Passed >= 368, $"wrapper dqEncode: {r.Passed} passed, floor 368"); // exact at D48 Phase 0b
    }

    [Fact]
    public void TestWrapperRosettaDectestAll()
    {
        // The full dectest file list (R-6), shared with the core runner.
        string dectestDir = Path.Combine(RosettaTests.ResourcesPath, "dectest");
        var files = RosettaTests.DectestFiles.Select(name => Path.Combine(dectestDir, name)).ToList();
        var total = new RosettaResult();
        foreach (var f in files)
        {
            if (Path.GetFileName(f) == "dqEncode.decTest") continue;
            var r = run(RosettaTests.loadDectestFile(f));
            total.Total += r.Total;
            total.Passed += r.Passed;
            total.Failed += r.Failed;
            total.Unsupported += r.Unsupported;
            foreach (var kv in r.UnsupportedByReason)
            {
                total.UnsupportedByReason[kv.Key] = total.UnsupportedByReason.GetValueOrDefault(kv.Key) + kv.Value;
            }
            total.Failures.AddRange(r.Failures);
        }
        report("dectest", total);
        Assert.Equal(0, total.Failed);
        Assert.True(total.Passed >= 12163, $"wrapper dectest: {total.Passed} passed, floor 12163"); // exact at WrapperDispatchCoverageWorkOrder Phase 1
    }

    [Fact]
    public void TestWrapperRosettaFptest()
    {
        string fptestDir = Path.Combine(RosettaTests.ResourcesPath, "fptest");
        var files = RosettaTests.FptestFiles.Select(name => Path.Combine(fptestDir, name)).ToList();
        var total = new RosettaResult();
        foreach (var f in files)
        {
            var cases = new List<RosettaCase>();
            foreach (var line in File.ReadLines(f))
            {
                var c = RosettaTests.parseFptestLine(line);
                if (c != null) cases.Add(c);
            }
            var r = run(cases);
            total.Total += r.Total;
            total.Passed += r.Passed;
            total.Failed += r.Failed;
            total.Unsupported += r.Unsupported;
            foreach (var kv in r.UnsupportedByReason)
            {
                total.UnsupportedByReason[kv.Key] = total.UnsupportedByReason.GetValueOrDefault(kv.Key) + kv.Value;
            }
            total.Failures.AddRange(r.Failures);
        }
        report("fptest", total);
        Assert.Equal(0, total.Failed);
        Assert.True(total.Passed >= 24602, $"wrapper fptest: {total.Passed} passed, floor 24602"); // exact at WrapperSkipParityWorkOrder Phase 2
    }

    [Fact]
    public void TestWrapperRosettaIntel()
    {
        string path = Path.Combine(RosettaTests.ResourcesPath, "intel", "readtest.in");
        var cases = new List<RosettaCase>();
        foreach (var line in File.ReadLines(path))
        {
            var c = RosettaTests.parseIntelLine(line);
            if (c != null) cases.Add(c);
        }
        var r = run(cases);
        report("intel", r);
        Assert.Equal(0, r.Failed);
        Assert.True(r.Passed >= 24714, $"wrapper intel: {r.Passed} passed, floor 24714"); // exact at WrapperDispatchCoverageWorkOrder Phase 1
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 5.3.3 logB and scaleB, Section 5.7.3 sameQuantum, the
// quantum-exponent query, and Section 5.3.2 quantize. logB(x) returns the adjusted
// (scientific) exponent of x as a D128 and signals divisionByZero on a zero; scaleB(x,
// n) returns x * 10^n. quantize is the one operation here with the _tte / _rnd / _ctx
// / _rnd_ctxnull ladder.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128LogBScaleB
{
    // Returns `logB(x)` -- the adjusted (scientific) exponent as a `D128`,
    // following IEEE 754-2019 Section 5.3.3.
    //
    // | Input           | Result                                    |
    // |-----------------|-------------------------------------------|
    // | finite non-zero | `D128.from(sciExp)`                 |
    // | +/-0              | -inf, signals `divisionByZero`              |
    // | +/-inf              | +inf                                        |
    // | qNaN            | NaN (propagates, no flag)                 |
    // | sNaN            | NaN, signals `invalidOperation`           |
    internal static d128 d128_logB_ctxnull(d128 x, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_logB_ctxnull(x, ctxnull);
            }
        }
        if (d128.d128_isZero(x))
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, true);
        }
        if (d128.d128_isFiniteNonzero(x))
        {
            return d128.d128_fromInt64(d128.d128_sciExp(x));
        }
        if (d128.d128_isInfinite(x))
        {
            return d128.D128_POS_INFINITY;
        }
        // NaN: qNaN propagates, sNaN signals invalid_operation.
        return ctxNanOperand1_ctxnull(ctxnull, x);
    }

    // Returns `n * 10^qExp`: n is the signed coefficient and qExp the quantum
    // exponent, as a Parquet or SQL DECIMAL(p, s) value gives them with qExp = -s.
    // Every int64 fits in the 34-digit coefficient, so a qExp in -6176..6111 packs
    // the two fields exactly, keeping qExp as the quantum, and signals nothing. A
    // qExp outside that range gives `scaleB(n, qExp)`: the value rounded in ctx's
    // rounding direction (ties to even when ctxnull is null), with overflow,
    // underflow and inexact signaled as scaleB signals them. A zero n gives +0,
    // never -0. The BID packing puts the sign at bit 127 and the biased exponent
    // qExp + 6176 at bits 126..113, as d128_fromInt64 does at exponent 0.
    internal static d128 d128_fromInt64QExp_ctxnull(long n, int qExp, context? ctxnull)
    {
        // Unsigned arithmetic, so long.MinValue gives the magnitude 2^63.
        ulong mask = unchecked((ulong)(n >> 63));
        ulong magnitude = unchecked(((ulong)n ^ mask) - mask);
        ulong signBit = mask & (1UL << 63);
        if (qExp >= -6176 && qExp <= 6111)
        {
            return new d128(unchecked((long)magnitude), unchecked((long)(signBit | ((ulong)(qExp + 6176) << 49))));
        }
        return d128_scaleB_ctxnull(new d128(unchecked((long)magnitude), unchecked((long)(signBit | (6176UL << 49)))), qExp, ctxnull);
    }

    // Returns `x * 10^pow10Delta`, rounded as needed within `ctx`.
    //
    // Equivalent to IEEE 754-2019 Section 5.3.3 `scaleB`.
    //
    // Infinities pass through unchanged; sNaNs signal `invalid_operation`.
    internal static d128 d128_scaleB_ctxnull(d128 x, int pow10Delta, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_scaleB_ctxnull(x, pow10Delta, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            int pow10DeltaCapped = Math.Max(Math.Min(pow10Delta, 100_000), -100_000);
            int qNew = d128.d128_qExp(x) + pow10DeltaCapped;
            Round rounding = Round.ROUND_TIES_TO_EVEN;
            if (ctxnull != null)
            {
                rounding = ctxnull.round;
            }
            if (rounding == Round.ROUND_05_UP)
            {
                // Cold route: toward zero, then fix the last digit (Round05Up.cs).
                context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
                d128 t = finalize_128_ctxnull(d128.d128_signFlag(x), qNew, d128.d128_u128(x), Residue.RESIDUE_EXACT, Round.ROUND_TOWARD_ZERO, tz);
                return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
            }
            return finalize_128_ctxnull(d128.d128_signFlag(x), qNew, d128.d128_u128(x), Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        if (d128.d128_isInfinite(x))
        {
            return x;
        }
        return ctxNanOperand1_ctxnull(ctxnull, x);
    }

    // Returns `true` if `x` and `other` share the same *quantum* (same
    // encoded exponent `qExp`), per IEEE 754-2019 Section 5.7.3.
    //
    // Two values have the same quantum when their exponents are identical
    // after encoding, regardless of whether their numerical values are
    // equal. For non-finite values: two infinities share a quantum; a NaN
    // shares a quantum only with another NaN.
    internal static bool d128_isSameQuantum(d128 x, d128 other)
    {
        // Classify at entry (work order §2): sameQuantum compares encoded
        // exponents of the data the operands represent.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x) || !d128.d128_isFiniteCanonical(other))
        {
            x = d128.d128_canonicalized(x);
            other = d128.d128_canonicalized(other);
            if (d128.d128_isFinite(x) && d128.d128_isFinite(other))
            {
                return d128_isSameQuantum(x, other);
            }
        }
        if (d128.d128_isFinite(x))
        {
            return d128.d128_isFinite(other) && d128.d128_qExp(x) == d128.d128_qExp(other);
        }
        if (d128.d128_isInfinite(x))
        {
            return d128.d128_isInfinite(other);
        }
        return d128.d128_isNaN(other);
    }

    // The quantum (encoded exponent) of a finite x. A non-finite x signals
    // invalidOperation and returns the minimum integer as a sentinel.
    internal static int d128_quantumInt_ctxnull(d128 x, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_quantumInt_ctxnull(x, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            return d128.d128_qExp(x);
        }
        _ = ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_QUANTUM_OF_NON_FINITE, x);
        return int.MinValue;
    }

    // Returns `x` rescaled to the quantum (encoded exponent) of `y`, per
    // IEEE 754-2019 Section 5.3.2 `quantize`.
    //
    // The numerical value of `x` is rounded -- under `ctx`'s rounding -- to the
    // exponent of `y`, keeping the sign of `x`. Moving to a *finer* quantum
    // (`qExp(y) < qExp(x)`) appends zeros and is always exact; moving to
    // a *coarser* quantum rounds and may signal `inexact`.
    //
    // | Inputs                          | Result                              |
    // |---------------------------------|-------------------------------------|
    // | both finite, fits in 34 digits  | value of `x` at `qExp(y)`           |
    // | both finite, needs > 34 digits  | NaN, signals `invalidOperation`     |
    // | both +/-inf                         | +/-inf with the sign of `x`             |
    // | exactly one +/-inf                  | NaN, signals `invalidOperation`     |
    // | any NaN                         | propagated NaN (sNaN => invalid)     |
    //
    // `quantize` never signals `overflow` or `underflow`: the target exponent
    // comes from a valid operand, and the coefficient either shrinks (coarser)
    // or is checked against precision up front (finer).
    //
    // `_rnd_ctxnull` is the one-word entry (rounding as a value, sink optional),
    // inline in the caller; the `_tte` / `_rnd` / `_ctx` rungs below forward into it,
    // and it comes to `d128_quantize_slow_rnd_ctxnull` for every other case -- the
    // same factoring as the add and multiply entries. `quantize` is the sole rounding
    // op with a `_rnd` form; the non-rounding neighbours (scaleB/logB/...) keep bare
    // `_ctxnull`.
    internal static d128 d128_quantize_tte(d128 x, d128 y)
    {
        return d128_quantize_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }

    internal static d128 d128_quantize_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_quantize_rnd_ctxnull(x, y, rnd, null);
    }

    internal static d128 d128_quantize_ctx(d128 x, d128 y, context ctx)
    {
        return d128_quantize_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // quantize(x, y), its one-word entry, AggressiveInlining so that it is inline in
    // the caller. It takes x of Case A with a coefficient below 2^64
    // (so canonical and finite: the specials and Case B have the 11 prefix in the
    // exponent field), y of Case A at a quantum of -6143 or more (so the result
    // cannot be subnormal), and a change of quantum of at most 19 digits. y's
    // coefficient is never read: an oversized one is a zero at the same quantum. To a
    // coarser quantum the coefficient is divided by 10^k with one reciprocal multiply
    // and rounded in the direction given, inexact signaled when digits are dropped; to
    // a finer one it is multiplied by 10^k when the product stays below 2^112, so
    // below 10^34. Round05Up and every other case go to
    // d128_quantize_slow_rnd_ctxnull.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 d128_quantize_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // The biased exponent fields: Case A below 12288 (no 11 prefix).
        int xE = (int)d128.d128_saeExpOnly(d128.d128_qExpAndSignBit(x));
        int yE = (int)d128.d128_saeExpOnly(d128.d128_qExpAndSignBit(y));
        int delta = xE - yE;
        if (d128.d128_hi49(x) == 0 && xE < 12288 && (uint)(yE - 33) < 12255 && (uint)(delta + 19) <= 38)
        {
            int qTarget = yE - 6176;
            bool sign = d128.d128_signFlag(x);
            ulong c = (ulong)x.bidLo64;
            if (delta < 0)
            {
                int k = -delta;
                ulong d = (ulong)pow10_128_dw0(k);
                ulong q = Math.BigMul(c >> k, recip5_64_m(k), out _) >> recip5_64_s(k);
                ulong r = c - q * d;
                ulong half = d >> 1;
                bool up;
                switch (rounding)
                {
                    case Round.ROUND_TIES_TO_EVEN: up = r > half || (r == half && (q & 1) != 0); break;
                    case Round.ROUND_TIES_TO_AWAY: up = r >= half && r != 0; break;
                    case Round.ROUND_TOWARD_ZERO: up = false; break;
                    case Round.ROUND_TOWARD_POSITIVE: up = r != 0 && !sign; break;
                    case Round.ROUND_TOWARD_NEGATIVE: up = r != 0 && sign; break;
                    case Round.ROUND_AWAY_FROM_ZERO: up = r != 0; break;
                    default: return d128_quantize_slow_rnd_ctxnull(x, y, rounding, ctxnull);
                }
                q += up ? 1UL : 0UL; // q <= (2^64 - 1) / 10 + 1: no carry out of the word
                if (r != 0 && ctxnull != null)
                {
                    ctxnull.flags.set(Exception754.EXC754_INEXACT);
                }
                return d128.d128Pack(sign, qTarget, (long)q, 0);
            }
            ulong ph = Math.BigMul(c, (ulong)pow10_128_dw0(delta), out ulong pl);
            if ((ph >> 48) == 0)
            {
                return d128.d128Pack(sign, qTarget, (long)pl, (long)ph);
            }
        }
        return d128_quantize_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // quantize(x, y): x rescaled to the quantum (encoded exponent) of y, keeping
    // x's sign (IEEE 754-2019 Section 5.3.2), behind the one-word entry: every case
    // the entry above does not take. Both operands finite Case A, x canonical, and
    // y's exponent 1 to 34 places above x's -- a computed value rounded to its unit --
    // is decided by an exact division by 10^d (quantizeCoarser_ctxnull); everything
    // else (specials, Case B and an oversized x coefficient included) is the general
    // body's. y's coefficient is never read: an oversized one is a zero at the same
    // quantum.
    // No MethodImpl attribute (as for the general bodies of add and multiply in this
    // port): NoInlining here cost the two-word rows 1 to 2 ns in csharp.
    internal static d128 d128_quantize_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding != Round.ROUND_05_UP &&
            (d128.d128_isSpecialTerm(d128.d128_qExpAndSignBit(x)) | d128.d128_isSpecialTerm(d128.d128_qExpAndSignBit(y))) == 0 &&
            isLt_pow10_34_bool_128(x.bidLo64, d128.d128_hi49(x)))
        {
            int qTarget = d128.d128_qExp(y);
            int d = qTarget - d128.d128_qExp(x);
            if ((uint)(d - 1) < 34)
            {
                return quantizeCoarser_ctxnull(x, qTarget, d, rounding, ctxnull);
            }
        }
        return d128_quantize_general_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // The general body of quantize, with no coarser-quantum path: what
    // d128_quantize_slow_rnd_ctxnull falls back on, and what tests compare it with.
    internal static d128 d128_quantize_general_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_quantize_general_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // Classify at entry (work order §2): the target quantum is y's encoded
        // exponent, and x's coefficient is read directly below.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x) || !d128.d128_isFiniteCanonical(y))
        {
            x = d128.d128_canonicalized(x);
            y = d128.d128_canonicalized(y);
            if (d128.d128_isFinite(x) && d128.d128_isFinite(y))
            {
                return d128_quantize_general_rnd_ctxnull(x, y, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(x) || d128.d128_isNaN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool xInf = d128.d128_isInfinite(x);
        bool yInf = d128.d128_isInfinite(y);
        if (xInf || yInf)
        {
            if (xInf && yInf)
            {
                return d128.d128_infinity(d128.d128_signFlag(x));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_QUANTIZE_EXACTLY_ONE_OPERAND_IS_INFINITE, d128.D128_QNAN0);
        }

        // Both operands finite. The result takes its sign from x and its exponent
        // from y; only the coefficient is recomputed.
        bool sign = d128.d128_signFlag(x);
        int qTarget = d128.d128_qExp(y);
        U128 coeff = d128.d128_u128(x);

        // Zero has no significant digits: representable at any exponent, exactly.
        if (isZero_bool_128(coeff.dw0, coeff.dw1))
        {
            return d128.d128_zero(sign, qTarget);
        }

        int delta = d128.d128_qExp(x) - qTarget;
        if (delta == 0)
        {
            return x;
        }
        if (delta > 0)
        {
            // Finer quantum: append delta zeros. Exact, unless the coefficient
            // would exceed 34 digits — which GDAS / IEEE 754 make invalid.
            if (digitLen_int_128(coeff.dw0, coeff.dw1) + delta > 34)
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_QUANTIZE_RESULT_WOULD_EXCEED_PRECISION, d128.D128_QNAN0);
            }
            U128 scaled = mulPow10_128_128(coeff.dw0, coeff.dw1, delta);
            return finalize_128_ctxnull(sign, qTarget, scaled, Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        // Coarser quantum: drop -delta low digits, rounding via finalize (which
        // raises inexact when the discarded digits are non-zero).
        quot128Residue qr = div_128_pow10_checked_q128res(coeff, -delta);
        U128 reduced = U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        return finalize_128_ctxnull(sign, qTarget, reduced, qr.residue, rounding, ctxnull);
    }

    // quantize(x, y) for a finite x and a finite y whose exponent qTarget is d
    // places above x's, 1 <= d <= 34, in any direction but Round05Up: the
    // coefficient loses its d lowest digits, rounded in the direction, and the
    // result takes y's exponent and x's sign. The quotient is below 10^33, so the
    // rounded coefficient is below 10^34, and qTarget is a valid operand's
    // exponent, so nothing overflows or underflows: no digit count and no
    // finalize. A zero x gives the zero of x's sign at qTarget, as the general
    // body does. x is a canonical Case A finite (coefficient below 10^34) and y a
    // Case A finite. The remainder is exact, so half of 10^d (10^d is even) decides
    // the nearest directions with one comparison. Inexact is signaled on ctxnull
    // when the discarded digits are not zero.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static d128 quantizeCoarser_ctxnull(d128 x, int qTarget, int d, Round rounding, context? ctxnull)
    {
        bool sign = d128.d128_signFlag(x);
        ulong c0 = (ulong)x.bidLo64, c1 = (ulong)d128.d128_hi49(x);
        ulong q0, q1, r0, r1, h0, h1;
        if (c1 == 0 && d <= 19)
        {
            // One word: the entry's reciprocal multiply, exact for every c0 < 2^64.
            ulong p = (ulong)pow10_128_dw0(d);
            q0 = Math.BigMul(c0 >> d, recip5_64_m(d), out _) >> recip5_64_s(d); q1 = 0;
            r0 = c0 - q0 * p; r1 = 0;
            h0 = p >> 1; h1 = 0;
        }
        else
        {
            divPow10Recip_128(c0, c1, d, out q0, out q1, out r0, out r1);
            ulong p0 = (ulong)pow10_128_dw0(d), p1 = (ulong)pow10_128_dw1(d);
            h0 = (p0 >> 1) | (p1 << 63);
            h1 = p1 >> 1;
        }
        bool nonzero = (r0 | r1) != 0;
        bool above = r1 > h1 || (r1 == h1 && r0 > h0);
        bool half = r1 == h1 && r0 == h0;
        bool up;
        switch (rounding)
        {
            case Round.ROUND_TIES_TO_EVEN: up = above || (half && (q0 & 1) != 0); break;
            case Round.ROUND_TIES_TO_AWAY: up = above || half; break;
            case Round.ROUND_TOWARD_ZERO: up = false; break;
            case Round.ROUND_TOWARD_POSITIVE: up = nonzero && !sign; break;
            case Round.ROUND_TOWARD_NEGATIVE: up = nonzero && sign; break;
            default: up = nonzero; break; // ROUND_AWAY_FROM_ZERO
        }
        ulong u = up ? 1UL : 0UL;
        q0 += u;
        q1 += q0 < u ? 1UL : 0UL;
        d128 z = d128.d128Pack(sign, qTarget, (long)q0, (long)q1);
        if (nonzero && ctxnull != null)
        {
            return ctxSignalInexact_ctxnull(ctxnull, z);
        }
        return z;
    }

    // q = floor(c / 10^k) and r = c mod 10^k, exactly, for a 128-bit c (words c0
    // low, c1 high) and 0 <= k <= 38. With m_k = floor((2^128 - 1) / 10^k)
    // (RECIP10_128) the estimate floor(c * m_k / 2^128) is q or q - 1, so one
    // comparison of the candidate remainder with 10^k corrects it. For k >= 20,
    // m_k fits one word and so does the quotient (below 2^128/10^20 < 2^62); for
    // k <= 19, 10^k fits one word and so does the remainder.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void divPow10Recip_128(ulong c0, ulong c1, int k, out ulong q0, out ulong q1, out ulong r0, out ulong r1)
    {
        ulong m0 = RECIP10_128[2 * k], m1 = RECIP10_128[2 * k + 1];
        ulong d0 = (ulong)pow10_128_dw0(k), d1 = (ulong)pow10_128_dw1(k);
        ulong rl, rh;
        if (m1 == 0)
        {
            ulong h0 = Math.BigMul(c0, m0, out _);
            ulong h1 = Math.BigMul(c1, m0, out ulong l1);
            ulong s = l1 + h0;
            ulong q = h1 + (s < h0 ? 1UL : 0UL);
            ulong ph = Math.BigMul(q, d0, out ulong pl) + q * d1;
            rl = c0 - pl;
            rh = c1 - ph - (c0 < pl ? 1UL : 0UL);
            if (rh > d1 || (rh == d1 && rl >= d0))
            {
                q++;
                ulong b = rl < d0 ? 1UL : 0UL;
                rl -= d0;
                rh -= d1 + b;
            }
            q0 = q; q1 = 0; r0 = rl; r1 = rh;
            return;
        }
        ulong h00 = Math.BigMul(c0, m0, out _);
        ulong h01 = Math.BigMul(c0, m1, out ulong l01);
        ulong h10 = Math.BigMul(c1, m0, out ulong l10);
        ulong h11 = Math.BigMul(c1, m1, out ulong l11);
        // The middle column only for its carries, then the upper two.
        ulong t = h00 + l01;
        ulong k1 = t < h00 ? 1UL : 0UL;
        ulong t2 = t + l10;
        ulong k2 = t2 < t ? 1UL : 0UL;
        ulong lo = l11 + h01;
        ulong hi = h11 + (lo < h01 ? 1UL : 0UL);
        ulong lo2 = lo + k1;
        hi += lo2 < lo ? 1UL : 0UL;
        ulong lo3 = lo2 + h10;
        hi += lo3 < lo2 ? 1UL : 0UL;
        ulong lo4 = lo3 + k2;
        hi += lo4 < lo3 ? 1UL : 0UL;
        ulong qh = Math.BigMul(lo4, d0, out ulong ql) + hi * d0;
        rl = c0 - ql;
        rh = c1 - qh - (c0 < ql ? 1UL : 0UL);
        if (rh != 0 || rl >= d0)
        {
            lo4++;
            hi += lo4 == 0 ? 1UL : 0UL;
            rl -= d0;
        }
        q0 = lo4; q1 = hi; r0 = rl; r1 = 0;
    }

    // floor((2^128 - 1) / 10^k), 0 <= k <= 38, low word then high word. Generated
    // by a script; QuantizeCoarserTests.recip10Table recomputes it.
    internal static readonly ulong[] RECIP10_128 = new ulong[78]
    {
        0xffffffffffffffffUL, 0xffffffffffffffffUL, // k = 0
        0x9999999999999999UL, 0x1999999999999999UL, // k = 1
        0x28f5c28f5c28f5c2UL, 0x028f5c28f5c28f5cUL, // k = 2
        0x9db22d0e56041893UL, 0x004189374bc6a7efUL, // k = 3
        0x295e9e1b089a0275UL, 0x00068db8bac710cbUL, // k = 4
        0x84230fcf80dc3372UL, 0x0000a7c5ac471b47UL, // k = 5
        0x8d36b4c7f3493858UL, 0x000010c6f7a0b5edUL, // k = 6
        0xf485787a6520ec08UL, 0x000001ad7f29abcaUL, // k = 7
        0x1873bf3f70834acdUL, 0x0000002af31dc461UL, // k = 8
        0xb5a52cb98b405447UL, 0x000000044b82fa09UL, // k = 9
        0x5ef6eadf5ab9a207UL, 0x000000006df37f67UL, // k = 10
        0xbcb24aafef78f69aUL, 0x000000000afebff0UL, // k = 11
        0x12dea11197f27f0fUL, 0x0000000001197998UL, // k = 12
        0x68497681c2650cb4UL, 0x00000000001c25c2UL, // k = 13
        0x70d42573603d4e12UL, 0x000000000002d093UL, // k = 14
        0xbe7b9d58566c87ceUL, 0x000000000000480eUL, // k = 15
        0xaca5f6226f0ada61UL, 0x0000000000000734UL, // k = 16
        0x77aa3236a4b44909UL, 0x00000000000000b8UL, // k = 17
        0x725dd1d243aba0e7UL, 0x0000000000000012UL, // k = 18
        0xd83c94fb6d2ac34aUL, 0x0000000000000001UL, // k = 19
        0x2f394219248446baUL, 0x0000000000000000UL, // k = 20
        0x04b8ed0283a6d3dfUL, 0x0000000000000000UL, // k = 21
        0x0078e480405d7b96UL, 0x0000000000000000UL, // k = 22
        0x000c16d9a0095928UL, 0x0000000000000000UL, // k = 23
        0x0001357c299a88eaUL, 0x0000000000000000UL, // k = 24
        0x00001ef2d0f5da7dUL, 0x0000000000000000UL, // k = 25
        0x00000318481895d9UL, 0x0000000000000000UL, // k = 26
        0x0000004f3a68dbc8UL, 0x0000000000000000UL, // k = 27
        0x00000007ec3daf94UL, 0x0000000000000000UL, // k = 28
        0x00000000cad2f7f5UL, 0x0000000000000000UL, // k = 29
        0x0000000014484bfeUL, 0x0000000000000000UL, // k = 30
        0x0000000002073accUL, 0x0000000000000000UL, // k = 31
        0x000000000033ec47UL, 0x0000000000000000UL, // k = 32
        0x000000000005313aUL, 0x0000000000000000UL, // k = 33
        0x00000000000084ecUL, 0x0000000000000000UL, // k = 34
        0x0000000000000d4aUL, 0x0000000000000000UL, // k = 35
        0x0000000000000154UL, 0x0000000000000000UL, // k = 36
        0x0000000000000022UL, 0x0000000000000000UL, // k = 37
        0x0000000000000003UL, 0x0000000000000000UL, // k = 38
    };
}

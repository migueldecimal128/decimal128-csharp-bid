// Divide. The general body dispatches the finite/zero/infinity/NaN cases; the
// FNZ÷FNZ path scales the numerator to 34 extra digits, runs the core 256÷128
// divide with residue, strips exact trailing zeros toward the preferred
// exponent, then finalizes. (divideInteger and remainder land later — they need
// roundToIntegral and fma.)

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U256DivMG;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.U128Strip;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.ResidueClassify;

namespace Decimal128.Internal;

internal static class D128ArithDiv
{
    public static d128 d128_divide_tte(d128 x, d128 y)
    {
        return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }

    public static d128 d128_divide_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_divide_rnd_ctxnull(x, y, rnd, null);
    }

    public static d128 d128_divide_ctx(d128 x, d128 y, context ctx)
    {
        return d128_divide_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Cold entry: non-canonical, special, zero, and out-of-window cases.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_divide_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Classify at entry (work order §2): the fast gate consumed only
        // provably-canonical operands, so the full ingress classification
        // happens here.
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        bool resultSign = d128_signFlag(x) != d128_signFlag(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return divFnzFnz_rnd_ctx(x, y, resultSign, rounding, ctxnull);
            }
            if (d128_isZER(x) && d128_isZER(y))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO, d128.D128_QNAN0);
            }
            if (d128_isZER(x))
            {
                return d128_zero(resultSign, d128_qExp(x) - d128_qExp(y));
            }
            return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isINF(x) && d128_isINF(y))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF, d128.D128_QNAN0);
        }
        if (d128_isINF(y))
        {
            return d128_zero(resultSign, -6176);
        }
        return d128_infinity(resultSign);
    }

    // divideInteger never rounds: trunc(x/y) is exact (or NaN/Inf).

    // divideInteger never rounds -- `trunc(x/y)` is exact (or NaN/Inf), so there
    // is no `_rnd`/`_tte` rung. `_ctxnull` is the general body; `_ctx` forwards
    // with a flag sink, and the bare form forwards with none. Mirrors remainder.
    public static d128 d128_divideInteger(d128 x, d128 y)
    {
        return d128_divideInteger_ctxnull(x, y, null);
    }

    public static d128 d128_divideInteger_ctx(d128 x, d128 y, context ctx)
    {
        return d128_divideInteger_ctxnull(x, y, ctx);
    }

    public static d128 d128_divide_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Fast entry: both operands in the Section 3.2 window with coefficients below
        // 2^112 and nonzero go straight to the FNZ/FNZ core on their raw bits;
        // everything else tail-calls the cold slow entry. The window is
        // placement-unconstrained for divide -- quotient exponents SUBTRACT, so the
        // placement constant cancels -- and the shared mul-window constants are reused
        // unchanged. The gate proves canonicality: in-window excludes specials and Case
        // B (their E prefix sits far above any 4096-wide finite window), and the hi49
        // fold excludes Case A (10^34 > 2^112), so the slow entry's classifier preamble
        // is not needed here. Canonical coefficients in [2^112, 10^34) route slow by
        // design -- same conservative trade the mul window gate makes.
        long windowOr = d128_qExpWindowOffset(d128_qExpAndSignBit(x)) |
            d128_qExpWindowOffset(d128_qExpAndSignBit(y));
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if ((ushr_64_64(xHi49 | yHi49, 48) | ushr_64_64(windowOr, 12)) == 0)
        {
            if ((d128_rawLo64(x) | xHi49) != 0 && (d128_rawLo64(y) | yHi49) != 0)
            {
                bool fastSign = d128_signFlag(x) != d128_signFlag(y);
                return divFnzFnz_rnd_ctx(x, y, fastSign, rounding, ctxnull);
            }
        }
        return d128_divide_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Remainder never rounds: |r| < |y| (trunc) or |r| <= |y|/2 (near), exact or NaN.

    public static d128 d128_remainderTrunc(d128 x, d128 y)
    {
        return d128_remainderTrunc_ctxnull(x, y, null);
    }

    public static d128 d128_remainderTrunc_ctx(d128 x, d128 y, context ctx)
    {
        return d128_remainderTrunc_ctxnull(x, y, ctx);
    }

    public static d128 d128_remainderTrunc_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return remainderTruncFnzFnz(x, y);
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        return x;
    }

    public static d128 d128_remainderNear(d128 x, d128 y)
    {
        return d128_remainderNear_ctxnull(x, y, null);
    }

    public static d128 d128_remainderNear_ctx(d128 x, d128 y, context ctx)
    {
        return d128_remainderNear_ctxnull(x, y, ctx);
    }

    public static d128 d128_remainderNear_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return remainderNearFnzFnz(x, y);
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        return x;
    }

    public static d128 d128_divideInteger_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return divIntFnzFnz_rnd_ctx(x, y, ctxnull);
            }
            bool resultSign = d128_signFlag(x) != d128_signFlag(y);
            if (d128_isZER(x) && d128_isZER(y))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO, d128.D128_QNAN0);
            }
            if (d128_isZER(x))
            {
                return d128_zero(resultSign, 0);
            }
            return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool resultSign2 = d128_signFlag(x) != d128_signFlag(y);
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isINF(x) && d128_isINF(y))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF, d128.D128_QNAN0);
        }
        if (d128_isINF(x))
        {
            return d128_infinity(resultSign2);
        }
        return d128_zero(resultSign2, 0);
    }

    private static d128 divFnzFnz_rnd_ctx(d128 x, d128 y, bool resultSign, Round rounding, context? ctxnull)
    {
        // Power-of-ten divisor fast path (PT). When y is a power of ten,
        // x / y = Cx * 10^(qExp(x) - qExp(y) - m) is exact and coefficient-preserving
        // (m = digitLen(y) - 1), so skip the dividend scale + 256/128 divide and reuse
        // the exact trailing-zero strip + finalize. "Divisor coefficient is a power of ten"
        // is cohort-invariant, so one dword compare detects every representation of y.
        int m = d128_digitLen(y) - 1;
        U128 yCoeff = d128_u128(y);
        int qPreferred = d128_qExp(x) - d128_qExp(y);
        if (yCoeff.dw0 == pow10_128_dw0(m) && yCoeff.dw1 == pow10_128_dw1(m))
        {
            return divPow10Divisor_rnd_ctx(x, resultSign, qPreferred, m, rounding, ctxnull);
        }

        // Quotient-first path for a CD-width divisor (digitLen(y) <= 4, so m <= 3; ET is
        // drawn at CD width too): integer-divide the coefficients, then fill the fractional
        // digits from the remainder only. The dividend stays 128 bits in the integer step,
        // and an exact quotient (R0 == 0) terminates with no rounding and no strip. Wider
        // divisors (WD/XD) keep the scaled-numerator divide below: there the extra integer
        // divide is pure overhead (the result is rarely exact and the fractional divide is
        // no cheaper). A sub-unit quotient (xCoeff < yCoeff) also falls through.
        if (m <= 3)
        {
            U128 xCoeff = d128_u128(x);
            quot128Rem64 qr = divRem_q128r64_128x64(xCoeff.dw0, xCoeff.dw1, yCoeff.dw0);
            if (!isZero_bool_128(qr.quotDw0, qr.quotDw1))
            {
                return divQuotientFirstFinish_rnd_ctx(qr, yCoeff.dw0, resultSign, qPreferred, rounding, ctxnull);
            }
        }

        int digitLenDelta = d128_digitLen(x) - (m + 1);
        int numeratorScale = 34 - digitLenDelta;
        verify("", numeratorScale > 0);

        U256 scaledNumerator = mulPow10_256_128(d128_coeffLo64(x), d128_hi49(x), numeratorScale);
        quot128Residue qr2 = u256DivResidue_128(scaledNumerator, yCoeff);
        U128 coefficient = U128Arith.fromLoHi_128_64x64(qr2.quotDw0, qr2.quotDw1);
        Residue res = qr2.residue;

        int qZ = qPreferred - numeratorScale;

        if (res == Residue.EXACT && qZ < qPreferred)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, qPreferred - qZ);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, res, rounding, ctxnull);
    }

    // PT fast path: divide by a power of ten (value 10^(m + qExp(y))).
    // The result is exact and keeps the dividend's coefficient: `Cx * 10^(qPreferred - m)`,
    // where `qPreferred = qExp(x) - qExp(y)`. As in the general exact case, the natural
    // exponent sits `m` below the preferred exponent, so strip up to `m` trailing zeros
    // from `Cx` back toward it (no-op when `Cx` has none), then let `finalize` apply the
    // usual range/clamp/subnormal handling. Never rounds.
    private static d128 divPow10Divisor_rnd_ctx(d128 x, bool resultSign, int qPreferred, int m, Round rounding, context? ctxnull)
    {
        int qZ = qPreferred - m;
        U128 coefficient = d128_u128(x);
        if (m > 0)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, m);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, Residue.EXACT, rounding, ctxnull);
    }

    private static d128 divIntFnzFnz_rnd_ctx(d128 x, d128 y, context? ctxnull)
    {
        d128 q1 = d128_divide_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, null); // quiet
        verify("", d128_isFIN(q1));
        d128 q2 = d128_roundToIntegralTowardZeroSignalInexact_ctxnull(q1, null);
        verify("", d128_isFIN(q2));
        int q2Q = d128_qExp(q2);
        verify("", q2Q >= 0);
        if (q2Q == 0)
        {
            return q2;
        }
        if (d128_isZER(q2))
        {
            return d128_zero(d128_signFlag(q2), 0);
        }
        int zQ = q2Q;
        int headroom = 34 - d128_digitLen(q2);
        if (headroom < zQ)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT, d128.D128_QNAN0);
        }
        bool sign = d128_signFlag(q2);
        U128 scaled = mulPow10_128_128(d128_coeffLo64(q2), d128_hi49(q2), zQ);
        return d128.decimalFNZ_128(sign, 0, scaled.dw0, scaled.dw1);
    }

    // RemainderExactWorkOrder.md §2. Both remainders are exact for every finite
    // non-zero x and y, however large the quotient x/y (IEEE 754-2019 §5.3.1).
    // Everything happens on coefficients at the common exponent
    // e = min(qExp(x), qExp(y)):
    //
    //   X = |x|'s coefficient at e,  h = |y|'s coefficient at e,  r2 = X mod 2h
    //
    // r2 gives both the truncated remainder (r2 or r2 - h) and the parity of the
    // truncated quotient (odd iff r2 >= h), which remainderNear needs for ties.
    // When qExp(x) > qExp(y), X = xCoeff * 10^k is never formed: r2 = xCoeff * (10^k mod 2h)
    // mod 2h. No quotient is ever formed, and the result's coefficient is below h
    // (or below xCoeff when qExp(x) < qExp(y)), so it always fits 34 digits at e.
    // Signs are applied last: the result takes the sign of x, or its negation
    // when remainderNear rounds the quotient away from zero.

    // Whether qExp(x) < qExp(y) and the digit lengths alone show |y| > 2|x|:
    // both quotients are 0 and both remainders are x itself.
    private static bool remQuotientIsZero(d128 x, d128 y)
    {
        int d = d128.d128_qExp(y) - d128.d128_qExp(x);
        return (d > 0) && (d128.d128_digitLen(y) + d > d128.d128_digitLen(x) + 1);
    }

    // h: |y|'s coefficient at e = min(qExp(x), qExp(y)). Below 10^35 once
    // remQuotientIsZero has been ruled out.
    private static U128 remDivisorAtMinExp(d128 x, d128 y)
    {
        int d = d128.d128_qExp(y) - d128.d128_qExp(x);
        if (d <= 0)
        {
            return d128.d128_u128(y);
        }
        verify("", d <= 34);
        return mulPow10_128_128(d128_coeffLo64(y), d128.d128_hi49(y), d);
    }

    // a mod m.
    private static U128 remMod(U128 a, U128 m)
    {
        quot128Rem128 qr = u256DivRem_128(new U256(a.dw0, a.dw1, 0L, 0L), m);
        return U128Arith.fromLoHi_128_64x64(qr.remDw0, qr.remDw1);
    }

    // (a * b) mod m. The caller guarantees a * b / m < 2^128 (the u256DivRem_128
    // contract): here always a < 2^128 and b < m, or a, b < m.
    private static U128 remMulMod(U128 a, U128 b, U128 m)
    {
        U256 p = mul_256_128x128(a.dw0, a.dw1, b.dw0, b.dw1);
        quot128Rem128 qr = u256DivRem_128(p, m);
        return U128Arith.fromLoHi_128_64x64(qr.remDw0, qr.remDw1);
    }

    // 10^k mod m, k in 1...12287, m >= 2. k <= 38 reads the table; larger k
    // runs left-to-right over 5-bit windows of k: acc <- acc^32 * 10^w mod m.
    // Each squaring has acc < m, and each window multiply has 10^w < 2^103, so
    // every quotient stays below 2^128.
    private static U128 remPow10Mod(int k, U128 m)
    {
        if (k <= 38)
        {
            return remMod(pow10U128(k), m);
        }
        int shift = 0;
        while ((k >> shift) > 31)
        {
            shift += 5;
        }
        U128 acc = remMod(pow10U128(k >> shift), m);
        while (shift > 0)
        {
            shift -= 5;
            int i = 0;
            while (i < 5)
            {
                acc = remMulMod(acc, acc, m);
                i += 1;
            }
            int w = (k >> shift) & 31;
            if (w != 0)
            {
                acc = remMulMod(pow10U128(w), acc, m);
            }
        }
        return acc;
    }

    // r2 = X mod 2h, X = |x|'s coefficient at e = min(qExp(x), qExp(y)).
    private static U128 remCoeffMod2H(d128 x, d128 y, U128 h)
    {
        U128 m = shl_128_128(h.dw0, h.dw1, 1);
        int k = d128.d128_qExp(x) - d128.d128_qExp(y);
        if (k <= 0)
        {
            return remMod(d128.d128_u128(x), m);
        }
        return remMulMod(d128.d128_u128(x), remPow10Mod(k, m), m);
    }

    // The finite result sign * r * 10^e; a zero r gives a zero of that sign.
    private static d128 remResult(bool sign, int e, U128 r)
    {
        if (isZero_bool_128(r.dw0, r.dw1))
        {
            return d128.d128_zero(sign, e);
        }
        return d128.decimalFNZ_128(sign, e, r.dw0, r.dw1);
    }

    // x - trunc(x/y) * y, exact.
    private static d128 remainderTruncFnzFnz(d128 x, d128 y)
    {
        if (remQuotientIsZero(x, y))
        {
            return x;
        }
        U128 h = remDivisorAtMinExp(x, y);
        U128 r2 = remCoeffMod2H(x, y, h);
        int e = Math.Min(d128.d128_qExp(x), d128.d128_qExp(y));
        if (cmp_int_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) >= 0)
        {
            return remResult(d128.d128_signFlag(x), e, sub_128_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1));
        }
        return remResult(d128.d128_signFlag(x), e, r2);
    }

    // x - n * y, n = x/y rounded to the nearest integer, ties to even; exact.
    private static d128 remainderNearFnzFnz(d128 x, d128 y)
    {
        if (remQuotientIsZero(x, y))
        {
            return x;
        }
        U128 h = remDivisorAtMinExp(x, y);
        U128 r2 = remCoeffMod2H(x, y, h);
        int e = Math.Min(d128.d128_qExp(x), d128.d128_qExp(y));
        bool truncIsOdd = (cmp_int_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) >= 0);
        U128 r = (truncIsOdd) ? sub_128_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) : r2;
        // Round the quotient away from zero when r > h/2, or r == h/2 and the
        // truncated quotient is odd: the remainder becomes -(h - r), 0 < h - r < h.
        U128 twoR = shl_128_128(r.dw0, r.dw1, 1);
        int cmp = cmp_int_128x128(twoR.dw0, twoR.dw1, h.dw0, h.dw1);
        if ((cmp > 0) || ((cmp == 0) && truncIsOdd))
        {
            bool sign = !d128.d128_signFlag(x);
            U128 hr = sub_128_128x128(h.dw0, h.dw1, r.dw0, r.dw1);
            return d128.decimalFNZ_128(sign, e, hr.dw0, hr.dw1);
        }
        return remResult(d128.d128_signFlag(x), e, r);
    }

    private static d128 divQuotientFirstFinish_rnd_ctx(quot128Rem64 qr, long yCoeffDw0, bool resultSign, int qPreferred, Round rounding, context? ctxnull)
    {
        // Exact: qI is already at the preferred exponent -- no strip, no fraction.
        if (qr.remDw0 == 0)
        {
            return finalize_128_ctxnull(resultSign, qPreferred, U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), Residue.EXACT, rounding, ctxnull);
        }

        int qILen = digitLen_int_128(qr.quotDw0, qr.quotDw1);
        int fracScale = 34 - qILen;
        if (fracScale == 0)
        {
            // qI fills all 34 digits (yCoeffDw0 is a single digit), so R0 < yCoeffDw0 <= 9 -- within the
            // 64-bit residue classifier's range. The integer remainder is the whole residue.
            Residue res = residueFromRemainderDivisor_64(qr.remDw0, yCoeffDw0);
            return finalize_128_ctxnull(resultSign, qPreferred, U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), res, rounding, ctxnull);
        }

        // Fractional digits from the remainder only: (R0 * 10^fracScale) / yCoeffDw0.
        U256 scaledRemainder = mulPow10_256_128(qr.remDw0, 0, fracScale);
        quot128Residue frac = u256DivResidue_128(scaledRemainder, U128Arith.fromLoHi_128_64x64(yCoeffDw0, 0));
        U128 qIscaled = mulPow10_128_128(qr.quotDw0, qr.quotDw1, fracScale);
        U128 coefficient = add_128_128x128(qIscaled.dw0, qIscaled.dw1, frac.quotDw0, frac.quotDw1);
        int qZ = qPreferred - fracScale;
        // A terminating fraction (remF == 0) is exact but fracScale digits below the preferred
        // exponent with trailing zeros -- strip them back toward preferred (capped at fracScale).
        if (frac.residue == Residue.EXACT)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, fracScale);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, frac.residue, rounding, ctxnull);
    }
}

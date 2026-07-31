// Divide. The general body dispatches the finite/zero/infinity/NaN cases; the
// FNZ÷FNZ path scales the numerator to 34 extra digits, runs the core 256÷128
// divide with residue, strips exact trailing zeros toward the preferred
// exponent, then finalizes. (divideInteger and remainder land later — they need
// roundToIntegral and fma.)

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.D128ArithFma;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.U128Strip;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128ArithDiv
{
    public static d128 d128_divide_tte(d128 x, d128 y) => d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_divide_rnd(d128 x, d128 y, Round rnd) => d128_divide_rnd_ctxnull(x, y, rnd, null);

    public static d128 d128_divide_ctx(d128 x, d128 y, context ctx) => d128_divide_rnd_ctxnull(x, y, ctx.round, ctx);

    // Fast entry: both operands in the §3.2 window with coefficients below 2^112
    // and nonzero go straight to the FNZ÷FNZ core on their raw bits; everything
    // else tail-calls the cold slow entry. The window is placement-unconstrained
    // for divide — quotient exponents SUBTRACT, so the placement constant
    // cancels — and the shared mul-window constants are reused unchanged. The
    // gate proves canonicality: in-window excludes specials and Case B (their E
    // prefix sits far above any 4096-wide finite window), and the hi49 fold
    // excludes Case A (10^34 > 2^112), so the slow entry's classifier preamble
    // is not needed here. Canonical coefficients in [2^112, 10^34) route slow by
    // design — same conservative trade the mul window gate makes.
    public static d128 d128_divide_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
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
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO);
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
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF);
        }
        if (d128_isINF(y))
        {
            return d128_zero(resultSign, -6176);
        }
        return d128_infinity(resultSign);
    }

    // divideInteger never rounds: trunc(x/y) is exact (or NaN/Inf).

    public static d128 d128_divideInteger(d128 x, d128 y) => d128_divideInteger_ctxnull(x, y, null);

    public static d128 d128_divideInteger_ctx(d128 x, d128 y, context ctx) => d128_divideInteger_ctxnull(x, y, ctx);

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
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO);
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
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF);
        }
        if (d128_isINF(x))
        {
            return d128_infinity(resultSign2);
        }
        return d128_zero(resultSign2, 0);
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
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT);
        }
        U128 scaled = mulPow10_128_128(d128_coeffLo64(q2), d128_hi49(q2), zQ);
        return d128.decimalFNZ_128(d128_signFlag(q2), 0, scaled.dw0, scaled.dw1);
    }

    // Remainder never rounds: |r| < |y| (trunc) or |r| <= |y|/2 (near), exact or NaN.

    public static d128 d128_remainderTrunc(d128 x, d128 y) => d128_remainderTrunc_ctxnull(x, y, null);

    public static d128 d128_remainderTrunc_ctx(d128 x, d128 y, context ctx) => d128_remainderTrunc_ctxnull(x, y, ctx);

    public static d128 d128_remainderTrunc_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                var (r, _) = remTruncFnzFnz(x, y, ctxnull);
                return r;
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP);
        }
        return x;
    }

    public static d128 d128_remainderNear(d128 x, d128 y) => d128_remainderNear_ctxnull(x, y, null);

    public static d128 d128_remainderNear_ctx(d128 x, d128 y, context ctx) => d128_remainderNear_ctxnull(x, y, ctx);

    public static d128 d128_remainderNear_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return remainderNearFnzFnz(x, y, ctxnull);
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP);
        }
        return x;
    }

    // remTruncFnzFnz returns (r = x - trunc(x/y)*y, truncQuotientIsOdd).
    private static (d128, bool) remTruncFnzFnz(d128 x, d128 y, context? ctxnull)
    {
        context truncCtx = newContextRound(Round.ROUND_TOWARD_ZERO); // scratch: discards flags
        d128 n1 = d128_divide_ctx(x, y, truncCtx);
        if (truncCtx.isOverflow())
        {
            d128 nan = ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT);
            return (nan, false);
        }
        verify("", d128_isFIN(n1));
        d128 n = n1;
        if (d128_qExp(n1) < 0)
        {
            n = d128_roundToIntegralTowardZeroSignalInexact_ctxnull(n1, truncCtx);
        }
        verify("", d128_qExp(n) >= 0);
        // If the integer quotient has more than 34 digits it cannot be represented
        // exactly, so the remainder is undefined (dectest "Division_impossible").
        if (d128_digitLen(n) + d128_qExp(n) > 34)
        {
            return (ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT), false);
        }
        bool truncIsOdd = false;
        if (!d128_isZER(n) && d128_qExp(n) == 0)
        {
            truncIsOdd = (d128_coeffLo64(n) & 1L) != 0;
        }
        d128 r1 = d128_fma_tte(d128_negate(n), y, x); // r = x - n*y, single rounding
        if (d128_isZER(r1))
        {
            return (d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y))), truncIsOdd);
        }
        return (r1, truncIsOdd);
    }

    private static d128 remainderNearFnzFnz(d128 x, d128 y, context? ctxnull)
    {
        var (r1, truncIsOdd) = remTruncFnzFnz(x, y, ctxnull);
        if (!d128_isFIN(r1))
        {
            return r1;
        }
        if (d128_isZER(r1))
        {
            return r1;
        }
        context truncCtx;
        if (ctxnull != null)
        {
            truncCtx = ctxnull.withRoundingAndNewFlags(Round.ROUND_TOWARD_ZERO);
        }
        else
        {
            truncCtx = newContextRound(Round.ROUND_TOWARD_ZERO);
        }
        d128 r2;
        if (d128_signFlag(r1))
        {
            r2 = D128ArithAdd.d128_add_ctx(r1, y, truncCtx);
        }
        else
        {
            r2 = D128ArithSub.d128_subtract_ctx(r1, y, truncCtx);
        }
        int cmp = cmpMagFnzFnz(r1, r2);
        if (cmp > 0 || (cmp == 0 && truncIsOdd))
        {
            return r2;
        }
        return r1;
    }

    // PT fast path: divide by a power of ten (value 10^(m + qExp(y))).
    private static d128 divPow10Divisor_rnd_ctx(d128 x, bool resultSign, int qPreferred, int m, Round rounding, context? ctxnull)
    {
        int qZ = qPreferred - m;
        U128 coefficient = d128_u128(x);
        if (m > 0)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, m);
            coefficient = U128.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, Residue.EXACT, rounding, ctxnull);
    }

    private static d128 divQuotientFirstFinish_rnd_ctx(quot128Rem64 qr, long cy, bool resultSign, int qPreferred, Round rounding, context? ctxnull)
    {
        // Exact: qI is already at the preferred exponent -- no strip, no fraction.
        if (qr.remDw0 == 0)
        {
            return finalize_128_ctxnull(resultSign, qPreferred, U128.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), Residue.EXACT, rounding, ctxnull);
        }

        int qILen = digitLen_int_128(qr.quotDw0, qr.quotDw1);
        int fracScale = 34 - qILen;
        if (fracScale == 0)
        {
            // qI fills all 34 digits (cy is a single digit), so R0 < cy <= 9 -- within the
            // 64-bit residue classifier's range. The integer remainder is the whole residue.
            Residue res = residueFromRemainderDivisor_64(qr.remDw0, cy);
            return finalize_128_ctxnull(resultSign, qPreferred, U128.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), res, rounding, ctxnull);
        }

        // Fractional digits from the remainder only: (R0 * 10^fracScale) / cy.
        U256 scaledRemainder = mulPow10_256_128(qr.remDw0, 0, fracScale);
        quot128Residue frac = u256DivResidue_128(scaledRemainder, U128.fromLoHi_128_64x64(cy, 0));
        U128 qIscaled = mulPow10_128_128(qr.quotDw0, qr.quotDw1, fracScale);
        U128 coefficient = add_128_128x128(qIscaled.dw0, qIscaled.dw1, frac.quotDw0, frac.quotDw1);
        int qZ = qPreferred - fracScale;
        // A terminating fraction (remF == 0) is exact but fracScale digits below the preferred
        // exponent with trailing zeros -- strip them back toward preferred (capped at fracScale).
        if (frac.residue == Residue.EXACT)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, fracScale);
            coefficient = U128.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, frac.residue, rounding, ctxnull);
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
        // no cheaper). A sub-unit quotient (cx < cy) also falls through.
        if (m <= 3)
        {
            U128 cx = d128_u128(x);
            quot128Rem64 qr = divRem_q128r64_128x64(cx.dw0, cx.dw1, yCoeff.dw0);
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
        U128 coefficient = U128.fromLoHi_128_64x64(qr2.quotDw0, qr2.quotDw1);
        Residue res = qr2.residue;

        int qZ = qPreferred - numeratorScale;

        if (res == Residue.EXACT && qZ < qPreferred)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, qPreferred - qZ);
            coefficient = U128.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, res, rounding, ctxnull);
    }
}

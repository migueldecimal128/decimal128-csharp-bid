// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 pow(x, y): x raised to a decimal power. Integer exponents
// in int delegate to d128_pown; a larger integer y keeps x's sign iff y is odd
// (powHugeIntegerY). A finite non-zero x^y takes the fixed-point path first
// (D128PowFixedPoint.cs), which decides nearly every inexact result; the rest, and the
// exact results, are computed in multiple precision to as many digits as the rounding
// needs (MultiPrecisionElementary.cs, Go's math/decimal method) and rounded once:
// correctly rounded in every rounding direction. An exact result takes the GDAS
// preferred exponent floor(y*Q(x)), an inexact one keeps all 34 digits (IEEE 754-2019
// Section 5.2).

using System;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.D128PowFixedPoint;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Pow
{
    private static readonly d128 D128_POW_ONE = d128_fromInt64(1);

    // --- ladder ---

    internal static d128 d128_pow_tte(d128 x, d128 y)
    {
        return d128_pow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_pow_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_pow_rnd_ctxnull(x, y, rnd, null);
    }
    internal static d128 d128_pow_ctx(d128 x, d128 y, context ctx)
    {
        return d128_pow_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 pow(x, y): x raised to a decimal power. An integer y
    // delegates to pown (or, beyond 32 bits, to powHugeIntegerY); the finite-nonzero core
    // is correctly rounded in every rounding direction, and an exact result takes the
    // GDAS preferred exponent floor(y * Q(x)).
    internal static d128 d128_pow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_pow_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y))
        {
            x = d128_canonicalized(x);
            y = d128_canonicalized(y);
            if (d128_isFinite(x) && d128_isFinite(y))
            {
                return d128_pow_rnd_ctxnull(x, y, rounding, ctxnull);
            }
        }
        // Integer exponent -> pown (covers y = 0, every integer power, and
        // zero/inf/nan bases with integer y).
        if (d128_isExactIntegral(y))
        {
            long n = d128_toInt64TowardZero_ctxnull(y, null);
            if (n > (long)int.MinValue && n <= (long)int.MaxValue)
            {
                return d128_pown_rnd_ctxnull(x, (int)n, rounding, ctxnull);
            }
            return powHugeIntegerY(x, y, rounding, ctxnull);
        }

        // NaN operands (y is not an exact integer here).
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            // pow(1, qNaN) = 1 with no exception.
            if (d128_isFiniteNonzero(x) && !d128_signFlag(x) && d128_isQuietNaN(y) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
            {
                return d128_fromInt64(1);
            }
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }

        // y is non-integer (y may be inf).
        if (d128_isZero(x))
        {
            if (d128_isInfinite(y))
            {
                // pow(±0, ±inf): y>0 -> +0, y<0 -> +inf (no divideByZero).
                return d128_signFlag(y) ? D128_POS_INFINITY : d128_zero(false, 0);
            }
            return powZerFnz(y, ctxnull);
        }
        if (d128_isInfinite(x))
        {
            if (d128_isInfinite(y))
            {
                return powFnzInf(x, y);
            }
            return powInfFnz(y);
        }
        // x finite non-zero.
        if (d128_isInfinite(y))
        {
            return powFnzInf(x, y);
        }
        return powFnzFnz(x, y, rounding, ctxnull);
    }

    // pow(x, y) for an integer y outside pown's int window (|y| >= 2^31): x's sign
    // survives iff y is odd (IEEE 754-2019 Section 9.2.1); +/-0 and +/-1 take pown's cohorts.
    // A finite non-zero |x| != 1 is computed in multiple precision, as Go's math/decimal
    // does: by pown for |y| < 2^62, else as e^(y ln |x|).
    private static d128 powHugeIntegerY(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (d128_isNaN(x))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool neg = d128_signFlag(x) && d128_isOddIntegral(y);
        bool yNeg = d128_signFlag(y);
        if (d128_isZero(x))
        {
            if (yNeg)
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, neg);    // ±∞, divideByZero
            }
            return d128_zero(neg, d128_qExp(x) * 9999);    // pownZER's cohort (clamped)
        }
        if (d128_isInfinite(x))
        {
            return yNeg ? d128_zero(neg, 0) : d128_infinity(neg);
        }
        // |x| == 1: pown's cohort, clamp(y*Q(x), -33, 0); |y| >= 2^31 and Q(x) <= 0.
        if (cmpMagFnzFnz(x, D128_POW_ONE) == 0)
        {
            int q = (d128_qExp(x) < 0 && !yNeg) ? -33 : 0;
            return d128_oneWithQExp(neg, q);
        }
        // multiPrecisionPow128 gives x's sign to an odd y.
        return roundUnroundedResult_ctxnull(multiPrecisionPow128(unpackedFromD128(x), unpackedFromD128(y)), rounding,
                                            ctxnull);
    }

    // --- special classes (non-integer y) ---

    // pow(+/-0, y), y finite non-integer. Sign is always positive (y can't be odd).
    private static d128 powZerFnz(d128 y, context? ctxnull)
    {
        if (d128_signFlag(y))
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, false);   // y<0 -> +inf, divideByZero
        }
        return d128_zero(false, 0);                         // y>0 -> +0
    }

    // pow(+/-inf, y), y finite non-integer.
    private static d128 powInfFnz(d128 y)
    {
        if (d128_signFlag(y))
        {
            return d128_zero(false, 0);                     // y<0 -> +0
        }
        return D128_POS_INFINITY;                           // y>0 -> +inf
    }

    // pow(x, +/-inf), x finite non-zero or +/-inf.
    private static d128 powFnzInf(d128 x, d128 y)
    {
        if (d128_isFiniteNonzero(x) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
        {
            return d128_fromInt64(1);                         // pow(±1, ±inf) = 1
        }
        bool xLessThanOne = d128_isFiniteNonzero(x) && d128_sciExp(x) < 0;
        bool yNeg = d128_signFlag(y);
        return (xLessThanOne != yNeg) ? d128_zero(false, 0) : D128_POS_INFINITY;
    }

    // --- finite non-zero core ---

    private static d128 powFnzFnz(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Negative base with non-integer exponent -> invalid.
        if (d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_POWER_OF_NEG_BASE_NON_INTEGER_EXPONENT, d128.D128_QNAN0);
        }
        // Fixed point first (decimal128-c-libbid's method): it decides nearly every result.
        // What it leaves (exact results, which take the preferred exponent; results within
        // its error of a rounding boundary; the ends of the range) takes the multiple-
        // precision path.
        if (d128_powFixedPoint(x, y, rounding, ctxnull, out d128 r))
        {
            return r;
        }
        return roundUnroundedResult_ctxnull(multiPrecisionPow128(unpackedFromD128(x), unpackedFromD128(y)), rounding,
                                            ctxnull);
    }

    // --- integrality predicates ---

    /// True iff x is an exact integer (a finite value with no fractional part).
    internal static bool d128_isExactIntegral(d128 x)
    {
        if (!d128_isFinite(x))
        {
            return false;
        }
        if (d128_isZero(x))
        {
            return true;
        }
        int q = d128_qExp(x);
        if (q >= 0)
        {
            return true;
        }
        int drop = -q;
        int digitLen = d128_digitLen(x);
        if (drop >= digitLen)
        {
            return false;                                 // |x| < 1, nonzero
        }
        var qr = div_128_pow10_q128res(d128_u128(x), drop);
        return qr.residue == Residue.RESIDUE_EXACT;
    }

    /// True iff x is an odd integer. The caller guarantees x is an exact integer.
    internal static bool d128_isOddIntegral(d128 x)
    {
        int q = d128_qExp(x);
        if (q > 0)
        {
            return false;                                 // a multiple of 10
        }
        U128 c = d128_u128(x);
        if (q == 0)
        {
            return (c.dw0 & 1) != 0;
        }
        var qr = div_128_pow10_q128res(c, -q);
        return (qr.quotDw0 & 1) != 0;
    }
}

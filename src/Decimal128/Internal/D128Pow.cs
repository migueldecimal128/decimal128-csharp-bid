// IEEE 754-2019 §9.2 pow(x, y): x raised to a decimal power. Integer exponents
// delegate to d128_pown; the finite-nonzero transcendental core computes
// x^y = exp10(y * log10(x)) entirely in the 38-digit D38 intermediate (a single
// final round), then applies the GDAS preferred exponent floor(y*Q(x)).
// Transliterated from the Swift Core D128Pow.swift.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.D128StripTrailingZeros;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.D128Log;
using static Decimal128.Internal.D128Exp;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38RoundToIntegral;
using static Decimal128.Internal.D128LogConstants;

namespace Decimal128.Internal;

internal static class D128Pow
{
    private static readonly d128 D128_POW_ONE = d128_fromInt64(1);

    private const int Q_MAX = 6111;
    private const int Q_TINY = -6176;

    // --- ladder ---
    public static d128 d128_pow_tte(d128 x, d128 y) => d128_pow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_pow_rnd(d128 x, d128 y, Round rnd) => d128_pow_rnd_ctxnull(x, y, rnd, null);
    public static d128 d128_pow_ctx(d128 x, d128 y, context ctx) => d128_pow_rnd_ctxnull(x, y, ctx.round, ctx);

    public static d128 d128_pow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        // Integer exponent -> pown (covers y = 0, every integer power, and
        // zero/inf/nan bases with integer y).
        if (d128_isExactIntegral(y))
        {
            long n = d128_toInt64TowardZero_ctxnull(y, null);
            if (n > (long)int.MinValue && n <= (long)int.MaxValue)
            {
                return d128_pown_rnd_ctxnull(x, (int)n, rounding, ctxnull);
            }
            // |y| too large for pown: only a magnitude-1 base stays finite.
            if (d128_isFNZ(x) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
            {
                bool neg = d128_signFlag(x) && d128_isOddIntegral(y);
                return neg ? d128_fromInt64(-1) : d128_fromInt64(1);
            }
            // else fall through: a huge integer y overflows/underflows in the matrix.
        }

        // NaN operands (y is not an exact integer here).
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            // pow(1, qNaN) = 1 with no exception.
            if (d128_isFNZ(x) && !d128_signFlag(x) && d128_isQNAN(y) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
            {
                return d128_fromInt64(1);
            }
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }

        // y is non-integer (y may be inf).
        if (d128_isZER(x))
        {
            if (d128_isINF(y))
            {
                // pow(±0, ±inf): y>0 -> +0, y<0 -> +inf (no divideByZero).
                return d128_signFlag(y) ? D128_POS_INFINITY : d128_zero(false, 0);
            }
            return powZerFnz(y, ctxnull);
        }
        if (d128_isINF(x))
        {
            if (d128_isINF(y))
            {
                return powFnzInf(x, y);
            }
            return powInfFnz(y);
        }
        // x finite non-zero.
        if (d128_isINF(y))
        {
            return powFnzInf(x, y);
        }
        return powFnzFnz(x, y, rounding, ctxnull);
    }

    // --- special classes (non-integer y) ---

    private static d128 powZerFnz(d128 y, context? ctxnull)
    {
        if (d128_signFlag(y))
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, false);   // y<0 -> +inf, divideByZero
        }
        return d128_zero(false, 0);                         // y>0 -> +0
    }

    private static d128 powInfFnz(d128 y)
    {
        if (d128_signFlag(y))
        {
            return d128_zero(false, 0);                     // y<0 -> +0
        }
        return D128_POS_INFINITY;                           // y>0 -> +inf
    }

    private static d128 powFnzInf(d128 x, d128 y)
    {
        if (d128_isFNZ(x) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
        {
            return d128_fromInt64(1);                         // pow(±1, ±inf) = 1
        }
        bool xLessThanOne = d128_isFNZ(x) && d128_sciExp(x) < 0;
        bool yNeg = d128_signFlag(y);
        return (xLessThanOne != yNeg) ? d128_zero(false, 0) : D128_POS_INFINITY;
    }

    // --- finite non-zero core ---

    private static d128 powFnzFnz(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Negative base with non-integer exponent -> invalid.
        if (d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_POWER_OF_NEG_BASE_NON_INTEGER_EXPONENT);
        }
        D38 xd = new D38(false, d128_qExp(x), d128_coeffLo64(x), d128_hi49(x));
        D38 yd = new D38(d128_signFlag(y), d128_qExp(y), d128_coeffLo64(y), d128_hi49(y));

        // x^y = exp10(y * log10(x)), full 38-digit precision through the product.
        D38 log10X = d38_logMagnitude(xd, true);
        D38 yLog10X = d38_multiply(yd, log10X);
        d128 result = d128_exp10_from_d38(yLog10X, rounding, ctxnull);

        // GDAS preferred exponent floor(y*Q(x)) (only for a finite-nonzero result).
        if (d128_isFNZ(result))
        {
            return applyPreferredScale(result, powPreferredQExp(x, y, yd));
        }
        return result;
    }

    private static int powPreferredQExp(d128 x, d128 y, D38 yd)
    {
        int qX = d128_qExp(x);
        if (qX == 0)
        {
            return 0;
        }
        if (d128_sciExp(y) >= 5)
        {
            return d128_signFlag(y) ? Q_TINY : Q_MAX;
        }
        D38 prod = d38_multiply(yd, d38_fromInt32(qX));
        D38 floored = d38_roundToIntegralTowardNegative(prod);
        long l = d38_toLongOrMin(floored);
        return (int)System.Math.Max(System.Math.Min(l, (long)Q_MAX), (long)Q_TINY);
    }

    // Re-express a finite-nonzero result with quantum exponent `preferredQExp` when
    // the cohort allows — pad trailing zeros or strip them. Value-preserving, no flags.
    private static d128 applyPreferredScale(d128 x, int preferredQExp)
    {
        int xQ = d128_qExp(x);
        int qDelta = xQ - preferredQExp;
        if (qDelta == 0)
        {
            return x;
        }
        if (qDelta > 0)
        {
            // Lower the exponent toward preferred by padding trailing zeros.
            int digitLen = d128_digitLen(x);
            int headroom = System.Math.Min(34 - digitLen, xQ - Q_TINY);
            if (qDelta <= headroom)
            {
                U128 c = d128_u128(x);
                U128 scaled = mulPow10_128_128(c.dw0, c.dw1, qDelta);
                return d128.decimalFNZ_64x64(d128_signFlag(x), xQ - qDelta, scaled.dw0, scaled.dw1);
            }
            return x;
        }
        // qDelta < 0: raise the exponent toward preferred by stripping trailing zeros.
        return d128_stripTrailingZeros(x, -qDelta);
    }

    // --- integrality predicates ---

    /// True iff x is an exact integer (a finite value with no fractional part).
    public static bool d128_isExactIntegral(d128 x)
    {
        if (!d128_isFIN(x))
        {
            return false;
        }
        if (d128_isZER(x))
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
        return qr.residue == Residue.EXACT;
    }

    /// True iff x is an odd integer. The caller guarantees x is an exact integer.
    public static bool d128_isOddIntegral(d128 x)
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

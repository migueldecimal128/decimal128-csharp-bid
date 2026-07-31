// D38 round-to-integral (ties-to-away for exp range reduction; toward-negative
// for pow's preferred exponent) and exact integer extraction. Transliterated from
// the Swift Core D38RoundToIntegral.swift.

using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.D38;

namespace Decimal128.Internal;

internal static class D38RoundToIntegral
{
    /// Rounds x to an integral value, ties away from zero (exp range reduction).
    public static D38 d38_roundToIntegralTiesToAway(D38 x)
    {
        int q = d38_qExp(x);
        if (q >= 0)
        {
            return x;                                  // already integral
        }
        if (d38_isZero(x))
        {
            return new D38(d38_signFlag(x), 0, 0, 0);
        }
        bool sign = d38_signFlag(x);
        int dropDigits = -q;
        var qr = div_128_pow10_checked_q128res(d38_u128(x), dropDigits);
        U128 quot = U128.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        if (qr.residue == Residue.HALF || qr.residue == Residue.GT_HALF)
        {
            quot = add_128_128x128(quot.dw0, quot.dw1, 1, 0);   // ties away from zero
        }
        if (isZero_bool_128(quot.dw0, quot.dw1))
        {
            return new D38(sign, 0, 0, 0);
        }
        return new D38(sign, 0, quot.dw0, quot.dw1);
    }

    /// Rounds x to an integral value toward negative infinity (floor); used by
    /// pow to compute the preferred result exponent floor(y*Q(x)).
    public static D38 d38_roundToIntegralTowardNegative(D38 x)
    {
        int q = d38_qExp(x);
        if (q >= 0)
        {
            return x;                                  // already integral
        }
        if (d38_isZero(x))
        {
            return new D38(d38_signFlag(x), 0, 0, 0);
        }
        bool sign = d38_signFlag(x);
        int dropDigits = -q;
        var qr = div_128_pow10_checked_q128res(d38_u128(x), dropDigits);
        U128 quot = U128.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        // floor: positive truncates toward zero; negative with any remainder steps
        // one more negative (magnitude + 1).
        if (sign && qr.residue != Residue.EXACT)
        {
            quot = add_128_128x128(quot.dw0, quot.dw1, 1, 0);
        }
        if (isZero_bool_128(quot.dw0, quot.dw1))
        {
            return new D38(sign, 0, 0, 0);
        }
        return new D38(sign, 0, quot.dw0, quot.dw1);
    }

    /// x's exact integer value when x is an exact integer in Int64 range; else the
    /// sentinel long.MinValue.
    public static long d38_toLongOrMin(D38 x)
    {
        if (d38_isZero(x))
        {
            return 0;
        }
        int q = d38_qExp(x);
        bool sign = d38_signFlag(x);
        int digitLen = d38_digitLen(x);
        U128 u128 = d38_u128(x);

        U128 mag;
        if (q == 0)
        {
            mag = u128;
        }
        else if (q > 0)
        {
            if (q > 18) { return long.MinValue; }
            mag = mulPow10_128_128(u128.dw0, u128.dw1, q);   // <=19 digits, fits U128
        }
        else
        {
            // q < 0: integral only if the low (-q) digits are all zero.
            int dropDigits = -q;
            if (dropDigits >= digitLen) { return long.MinValue; }   // |x| < 1
            var qr = div_128_pow10_q128res(u128, dropDigits);
            if (qr.residue != Residue.EXACT) { return long.MinValue; }
            mag = U128.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        }

        if (mag.dw1 != 0) { return long.MinValue; }             // >= 2^64
        ulong m = (ulong)mag.dw0;
        if (sign)
        {
            if (m > (ulong)long.MaxValue + 1) { return long.MinValue; }
            return unchecked((long)(~m + 1));                    // -m
        }
        if (m > (ulong)long.MaxValue) { return long.MinValue; }
        return unchecked((long)m);
    }
}

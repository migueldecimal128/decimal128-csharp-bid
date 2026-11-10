// D48 round-to-integral (ties-to-away and toward-negative) and the exact D48 -> long
// conversion used by the integer-exponent math kernels (Swift D48RoundToIntegral.swift,
// Zig d48_round_to_integral.zig).

using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.D48;

namespace Decimal128.Internal;

internal static class D48RoundToIntegral
{
    // Rounds x to an integral value, ties away from zero (the exp range reduction).
    public static D48 d48_roundToIntegralTiesToAway(D48 x)
    {
        int q = d48_qExp(x);
        if (q >= 0)
        {
            return x;   // already integral
        }
        bool sign = d48_signFlag(x);
        if (d48_isZero(x))
        {
            return d48_fromSignQExp_160(sign, 0, U192.zero);
        }
        quot320Residue qr = divPow10_checked_q320res(d48_u320(x), -q);
        U320 quot = qr.quot;
        if ((qr.residue == Residue.HALF) || (qr.residue == Residue.GT_HALF))
        {
            quot = U320.add_320_320x64(quot, 1L);   // ties away from zero
        }
        return d48_fromSignQExp_160(sign, 0, quot.u192);
    }

    // floor(x): positive truncates toward zero; negative with any remainder steps one
    // more negative (magnitude + 1).
    public static D48 d48_roundToIntegralTowardNegative(D48 x)
    {
        int q = d48_qExp(x);
        if (q >= 0)
        {
            return x;   // already integral
        }
        bool sign = d48_signFlag(x);
        if (d48_isZero(x))
        {
            return d48_fromSignQExp_160(sign, 0, U192.zero);
        }
        quot320Residue qr = divPow10_checked_q320res(d48_u320(x), -q);
        U320 quot = qr.quot;
        if (sign && (qr.residue != Residue.EXACT))
        {
            quot = U320.add_320_320x64(quot, 1L);
        }
        return d48_fromSignQExp_160(sign, 0, quot.u192);
    }

    // Returns x's exact integer value when x is an exact integer in long range; otherwise
    // the sentinel long.MinValue.
    public static long d48_toLongOrMin(D48 x)
    {
        if (d48_isZero(x))
        {
            return 0L;
        }
        int q = d48_qExp(x);
        bool sign = d48_signFlag(x);
        int digitLen = d48_digitLen(x);
        U320 c = d48_u320(x);

        U320 mag;
        if (q == 0)
        {
            mag = c;
        }
        else if (q > 0)
        {
            if (q > 18) { return long.MinValue; }
            mag = mulPow10_320(c, q);   // <= 66 digits, fits U320
        }
        else
        {
            int dropDigits = -q;
            if (dropDigits >= digitLen) { return long.MinValue; }   // |x| < 1
            quot320Residue qr = divPow10_q320res(c, dropDigits);
            if (qr.residue != Residue.EXACT) { return long.MinValue; }
            mag = qr.quot;
        }

        if ((mag.dw1 | mag.dw2 | mag.dw3 | mag.dw4) != 0L) { return long.MinValue; }   // >= 2^64
        ulong m = (ulong)mag.dw0;
        if (sign)
        {
            if (m > (ulong)long.MaxValue + 1UL) { return long.MinValue; }
            return (long)(~m + 1UL);   // -m
        }
        if (m > (ulong)long.MaxValue) { return long.MinValue; }
        return (long)m;
    }
}

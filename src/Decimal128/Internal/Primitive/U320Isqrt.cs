// Floor square root of a U320 for the D48 sqrt (D48CsharpWorkOrder.md CS-8; Swift
// U320Isqrt.swift, Java U320Isqrt.java). Newton from above: a start >= the root from a
// double sqrt of the top 62-63 bits, then s <- (s + r/s) / 2 with the 320/160 MG divide
// until s stops decreasing (about three divides for D48's 95-96-digit radicands).
// Radicands of at most 128 bits take the same iteration on 128 bits, dividing with
// divRem_q128r128_128x128 (not UInt128's /). The floor root is unique, so the result
// equals every port's whatever the seed.

using System;

namespace Decimal128.Internal;

internal static class U320Isqrt
{
    // floor(sqrt(r)); the root of a U320 is < 2^160, returned as a U192.
    public static U192 isqrt_320(U320 r)
    {
        int bits = U320.bitLen_int_320(r);
        if (bits <= 128)
        {
            return new U192(isqrt_128(r.dw0, r.dw1));
        }
        // Top 62-63 bits with an even shift, so sqrt(r) ~ sqrt(t)*2^(shift/2).
        int shift = (bits - 62) & ~1;
        long t = U320.shr_320_320(r, shift).dw0;          // < 2^63
        double f = Math.Sqrt((double)t);                    // < 2^32, relative error < 2^-52
        // sqrt(r) < sqrt(t + 1)*2^(shift/2); scale f by 2^20 and pad so the start is
        // never below the root (Newton from above needs that).
        int half = shift >> 1;                              // >= 33
        long start = (long)(f * 1048576.0);                 // < 2^52
        U320 x = U320.shl_320_320(new U320(start + 4L), half - 20);
        // Near 2^320 the padded start can reach 2^160; the root is below it, so the
        // largest 160-bit value is still a start from above (and a valid divisor).
        if (U320.bitLen_int_320(x) > 160)
        {
            x = new U320(-1L, -1L, (long)(ulong.MaxValue >> 32), 0L, 0L);
        }
        while (true)
        {
            quot320Rem160 qr = U320DivMG.divRem_320_160_mg(r, x.u192);
            U320 y = U320.shr_320_320(U320.add_320_320x320(x, qr.quot), 1);
            if (U320.cmp_int_320x320(y, x) >= 0)
            {
                break;
            }
            x = y;
        }
        return x.u192;
    }

    // floor(sqrt(r)) for a 128-bit radicand (lo, hi), Newton from above.
    private static long isqrt_128(long lo, long hi)
    {
        if ((hi == 0L) && ((ulong)lo < 2UL))
        {
            return lo;
        }
        // Start above the root: the double estimate (relative error ~2^-52) padded by
        // 2^-40 of itself plus 2, capped at 2^64 - 1 (the largest possible root).
        double f = Math.Sqrt((double)(ulong)hi * 18446744073709551616.0 + (double)(ulong)lo);
        double padded = f * (1.0 + 1.0 / 1099511627776.0) + 2.0;   // 2^-40
        ulong x = (padded >= 18446744073709551616.0) ? ulong.MaxValue : (ulong)padded;
        while (true)
        {
            // y = (x + r/x) >> 1 on 128 bits (x < 2^64, r/x < 2^128, no overflow). A y of
            // 2^64 or more is >= x, so the iteration stops.
            quot128Rem128 qr = U128DivRem.divRem_q128r128_128x128(lo, hi, (long)x, 0L);
            ulong sLo = (ulong)qr.quotDw0 + x;
            ulong sHi = (ulong)qr.quotDw1 + ((sLo < x) ? 1UL : 0UL);
            ulong y = (sLo >> 1) | (sHi << 63);
            if (((sHi >> 1) != 0UL) || (y >= x))
            {
                break;
            }
            x = y;
        }
        return (long)x;
    }
}

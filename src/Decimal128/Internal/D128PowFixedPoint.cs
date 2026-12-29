// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// pow(x, y) = e^(y ln x) in fixed point, decimal128-c-libbid's method: ln x in 256-bit
// fixed point, times y, then e^u to 34 digits with an error below 2^-42 of a unit in the
// last place. That error decides the rounding of nearly every result. Ported from
// decimal128-c (core/src/D128PowFixedPoint.c), which ported it from decimal128-c-libbid
// 7180e91 (src/bid128_transcendental.c, d128bid_pow, from "|u| = |y ln x|" to expFixed).
//
// In C#: C's ldexp is Math.ScaleB, and C's pow(10, yq) a table of the correctly rounded
// powers (C# parses 1eK correctly rounded; macOS libm's and glibc's pow(10, k) are
// correctly rounded there too, and Math.Pow need not be). C's conversion of an unsigned
// __int128 to double, correctly rounded, is unsigned128ToDouble.

using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;

namespace Decimal128.Internal;

internal static class D128PowFixedPoint
{
    /// <summary>The least exponent in POWERS_OF_TEN_DOUBLE.</summary>
    private const int POWERS_OF_TEN_DOUBLE_LEAST = -83;

    /// <summary>10^k as a double, correctly rounded, for k from -83 to 50: every yq with
    /// -50 &lt; ysci &lt; 50.</summary>
    private static ReadOnlySpan<double> POWERS_OF_TEN_DOUBLE => [1e-83, 1e-82, 1e-81, 1e-80, 1e-79, 1e-78, 1e-77, 1e-76, 1e-75, 1e-74, 1e-73, 1e-72, 1e-71, 1e-70, 1e-69, 1e-68, 1e-67, 1e-66, 1e-65, 1e-64, 1e-63, 1e-62, 1e-61, 1e-60, 1e-59, 1e-58, 1e-57, 1e-56, 1e-55, 1e-54, 1e-53, 1e-52, 1e-51, 1e-50, 1e-49, 1e-48, 1e-47, 1e-46, 1e-45, 1e-44, 1e-43, 1e-42, 1e-41, 1e-40, 1e-39, 1e-38, 1e-37, 1e-36, 1e-35, 1e-34, 1e-33, 1e-32, 1e-31, 1e-30, 1e-29, 1e-28, 1e-27, 1e-26, 1e-25, 1e-24, 1e-23, 1e-22, 1e-21, 1e-20, 1e-19, 1e-18, 1e-17, 1e-16, 1e-15, 1e-14, 1e-13, 1e-12, 1e-11, 1e-10, 1e-9, 1e-8, 1e-7, 1e-6, 1e-5, 1e-4, 1e-3, 1e-2, 1e-1, 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22, 1e23, 1e24, 1e25, 1e26, 1e27, 1e28, 1e29, 1e30, 1e31, 1e32, 1e33, 1e34, 1e35, 1e36, 1e37, 1e38, 1e39, 1e40, 1e41, 1e42, 1e43, 1e44, 1e45, 1e46, 1e47, 1e48, 1e49, 1e50];

    /// <summary>pow(10, k) for the k above.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double powerOfTenDouble(int k)
    {
        return POWERS_OF_TEN_DOUBLE[k - POWERS_OF_TEN_DOUBLE_LEAST];
    }

    /// <summary>v as a double, correctly rounded (to nearest, ties to even), as C converts an
    /// unsigned __int128: the top 64 bits with a sticky bit for the rest, whose conversion
    /// rounds as the whole value's does (the sticky bit is below the rounding bit), then
    /// scaled exactly.</summary>
    internal static double unsigned128ToDouble(UInt128 v)
    {
        ulong hi = (ulong)(v >> 64);
        if (hi == 0)
        {
            return (double)(ulong)v;
        }
        int lz = BitOperations.LeadingZeroCount(hi);
        int drop = 64 - lz; // the bits below the top 64
        ulong top = (ulong)(v >> drop);
        ulong below = (ulong)v << (64 - drop); // the dropped bits (drop is 1 to 64)
        if (below != 0)
        {
            top |= 1;
        }
        return Math.ScaleB((double)top, drop);
    }

    /// <summary>x^y for a finite x > 0 other than 1 and a finite nonzero y that is not an
    /// integer: the correctly rounded result when the fixed-point value decides the
    /// rounding. False, with no flags, when it does not: an exact result (which takes the
    /// preferred exponent), one within the error of half way between two decimal128
    /// values, a result near or beyond the ends of the range, or |y ln x| below 10^-36. The
    /// caller computes those another way.</summary>
    internal static bool d128_powFixedPoint(out d128 result, d128 x, d128 y, Round rounding, context? ctxnull)
    {
        result = default;
        UInt128 c = d128.d128_u128(x).Value;
        UInt128 yc = d128.d128_u128(y).Value;
        int q = d128.d128_qExp(x);
        int yq = d128.d128_qExp(y);
        bool yneg = d128.d128_signFlag(y);

        // |u| = |y ln x|. ln x is from 10^-34 to 14300 in size.
        int ysci = yq + digitLen_u128((ulong)yc, (ulong)(yc >> 64)) - 1;
        Span<ulong> m = stackalloc ulong[4];
        int shift = 192;
        bool lneg;
        UInt128 unit = ((q <= 0) && (q >= -34)) ? powerOfTen128(-q) : UInt128.Zero;
        UInt128 d = (c > unit) ? c - unit : unit - c;
        if (d == 0)
        {
            return false; // x = 1
        }
        if (d < (unit >> 16))
        {
            lneg = c < unit;
            shift = lnNear1(m, d, q, lneg);
        }
        else
        {
            int e = 128 - (int)UInt128.LeadingZeroCount(c) - 1;
            UInt128 cf = (e == 0) ? UInt128.Zero : c << (128 - e);
            Span<ulong> v = stackalloc ulong[3] { 0, (ulong)cf, (ulong)(cf >> 64) };
            addMultiple(m, FIXED_LN10, 2, q);
            addMultiple(m, FIXED_LN2, 0, e);
            lnCore(v, m);
            lneg = (long)m[3] < 0;
            if (lneg)
            {
                neg_u64Array(m, 4);
            }
        }
        bool neg = lneg != yneg;
        double size = 0;
        if ((ysci > -50) && (ysci < 50))
        {
            double l = Math.ScaleB((double)m[3] * 18446744073709551616.0 + (double)m[2], 128 - shift);
            size = l * unsigned128ToDouble(yc) * powerOfTenDouble(yq);
        }
        else if (ysci >= 50)
        {
            size = 1e9;
        }
        // Beyond the range, or so close to 1 that the result is 1 nudged: the caller's.
        if ((size > 14300) || (size < 1e-36))
        {
            return false;
        }

        // u with 256 fraction bits. The error of ln x is below 2^-189, or 2^-172 of it as ln
        // x is at least 2^-17, and u is below 2^14, so e^u is off by less than 2^-45 of a unit
        // in the last place.
        Span<ulong> p = stackalloc ulong[7];
        Span<ulong> w = stackalloc ulong[11];
        Span<ulong> o = stackalloc ulong[5];
        Span<ulong> ycw = stackalloc ulong[2] { (ulong)yc, (ulong)(yc >> 64) };
        p[0] = 0; // 64 more fraction bits
        mul_u64Array(p.Slice(1), m, 4, ycw, 2);
        shift += 64;
        if (yq >= 0)
        {
            pow10_4(out ulong t0, out ulong t1, out ulong t2, out ulong t3, yq);
            Span<ulong> t = stackalloc ulong[4] { t0, t1, t2, t3 };
            mul_u64Array(w, p, 7, t, 4);
        }
        else
        {
            int j = (15 - yq) >> 4;
            Span<ulong> tens = stackalloc ulong[1] { p10lo(16 * j + yq) };
            mul_u64Array(w, p, 7, tens, 1);
            // The lowest word is 0, and the highest too: m yc < 2^240 2^113, and 10^15 more
            // fits.
            Span<ulong> s = stackalloc ulong[7];
            w.Slice(1, 7).CopyTo(s);
            shift -= 64;
            mul_u64Array(w, s, 7, FIXED_P10.Slice(FIXED_P10_ROW_U64_COUNT * j, FIXED_P10_ROW_U64_COUNT), 4);
            shift += FIXED_P10_SHIFT[j];
        }
        shr_u64Array(o, 5, w, 11, shift - 256);

        if (!expFixed(out UInt128 z, out bool aboveHalf, out int e10, o, neg, 0, false, 42))
        {
            return false;
        }
        // The fraction after z is neither 0 nor a half (expFixed), so the residue is one of
        // the two.
        result = finalize_128_ctxnull(false, e10, new U128(z), aboveHalf ? Residue.RESIDUE_GT_HALF : Residue.RESIDUE_LT_HALF,
                                               rounding, ctxnull);
        return true;
    }
}

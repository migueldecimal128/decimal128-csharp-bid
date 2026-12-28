// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// exp, exp2, exp10, e^x - 1, 2^x - 1, 10^x - 1, ln, log2, log10 and ln(1 + x) in its three
// bases in fixed point, decimal128-c-libbid's method (src/bid128_exp.c and src/bid128_log.c):
// e^x as 10^k e^r with e^r from tables and a short series in 192 bits, ln x as k ln 10 +
// e ln 2 + ln(1 + v) from tables and a short series in 256 bits. The error is far below a
// unit in the last place, so it decides the rounding of nearly every result.
//
// Ported from decimal128-c (core/src/FixedPointElementary.c and
// core/include/FixedPointElementary.h), which ported it from decimal128-c-libbid 4003c4c:
// d128bid_exp, d128bid_exp10, d128bid_expm1 and expm1Near0 (src/bid128_exp.c); logAny,
// logNear1, firstDigit, d128bid_log1p, divideByLn2 and divideByLn10 (src/bid128_log.c);
// d128bid_fixed_decimal and d128bid_fixed_round (src/bid_fixed.c). Where c-libbid goes on to
// its 512-bit series or its wide path, or nudges a short number, these return false and the
// caller's multiple-precision path decides, except that the log of 1 + x nudges a tiny x as
// d128bid_log1p does (d128bid_nudge, src/bid_wide.c). 2^x is d128bid_exp2 (src/bid128_exp.c,
// 7180e91) without its whole numbers, which the caller takes. 2^x - 1, 10^x - 1 and the logs of 1 + x
// in bases 2 and 10, which c-libbid does not have, are its e^x - 1 on x ln 2 and x ln 10 and
// its ln(1 + x) divided as its log2 and log10 divide ln x.
//
// Each returns true, with the correctly rounded result and its flags (inexact) in ctxnull,
// when the fixed-point value decides the rounding. It returns false, with no result and no
// flags, when it does not: an exact result (which takes the preferred exponent), one within
// the error of half way between two decimal128 values, or an input outside the range it
// covers (near the ends of the exponent range, or so near 0 or 1 that the result is a short
// number nudged). The caller then computes the result in multiple precision
// (MultiPrecisionElementary.cs), as before.
//
// In C#: C's unsigned __int128 is UInt128, as in FixedPointExpLog.cs; the C's word buffers
// are stackalloc'd spans, and its out-pointers are out parameters, as in
// D128PowFixedPoint.cs.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;

namespace Decimal128.Internal;

internal static class FixedPointElementary
{
    // The bases of the logarithms. They are the values D128LogP1ExpM1.cs's LOGP1_BASE_*
    // use.
    internal const int FIXED_POINT_BASE_E = 0;
    internal const int FIXED_POINT_BASE_2 = 2;
    internal const int FIXED_POINT_BASE_10 = 10;

    // --- Rounding ---

    /// <summary>m / 2^sh (m has n words, at most 9, sh at least 192) as its 34 digits z *
    /// 10^(guess - 33), guess being the power of ten of the first digit, tried and corrected
    /// up to three times, and whether the fraction after z is above a half. False when the
    /// fraction is within 2^-window (window at most 256) of 0 or of a half, so that an error
    /// below that might change the rounding (the C's fixedDecimal).</summary>
    internal static bool fixedDecimal(ReadOnlySpan<ulong> m, int n, int sh, ref int guess, int window,
                                     out UInt128 zOut, out bool aboveHalf)
    {
        zOut = UInt128.Zero;
        aboveHalf = false;
        int d = guess;
        Span<ulong> p = stackalloc ulong[14];
        Span<ulong> o = stackalloc ulong[7]; // 256 fraction bits, then 192 integer bits
        Span<ulong> t = stackalloc ulong[4];
        UInt128 z;
        for (int tries = 0;; tries++)
        {
            if ((tries == 4) || (d > 33) || (d < -42))
            {
                return false;
            }
            pow10_4(33 - d, out t[0], out t[1], out t[2], out t[3]);
            mul_u64Array(p.Slice(1), m, n, t, 4); // and 64 more fraction bits, so that sh + 64 >= 256
            shr_u64Array(o, 7, p, n + 5, sh - 192);
            z = new UInt128(o[5], o[4]);
            if ((o[6] != 0) || (z >= powerOfTen128(34)))
            {
                d++;
            }
            else if (z < powerOfTen128(33))
            {
                d--;
            }
            else
            {
                break;
            }
        }
        // The fraction is within the window of 0, a half or 1 when its bits after the first,
        // up to the window, are all equal.
        Span<ulong> f = stackalloc ulong[4]
        {
            o[0] << 1, (o[1] << 1) | (o[0] >> 63), (o[2] << 1) | (o[1] >> 63), (o[3] << 1) | (o[2] >> 63)
        };
        const ulong ones = ~0UL;
        ulong all0 = 0, all1 = ones;
        for (int left = window - 1, i = 3; left > 0; left -= 64, i--)
        {
            ulong mask = (left >= 64) ? ones : ~(ones >> left);
            all0 |= f[i] & mask;
            all1 &= f[i] | ~mask;
        }
        if ((all0 == 0) || (all1 == ones))
        {
            return false;
        }
        guess = d;
        zOut = z;
        aboveHalf = (o[3] >> 63) != 0;
        return true;
    }

    /// <summary>z * 10^e10 and a fraction after it that is neither 0 nor a half,
    /// rounded.</summary>
    internal static d128 roundFixed(bool neg, UInt128 z, bool aboveHalf, int e10, Round rounding, context? ctxnull)
    {
        return finalize_128_ctxnull(neg, e10, new U128(z), aboveHalf ? Residue.RESIDUE_GT_HALF : Residue.RESIDUE_LT_HALF, rounding,
                                    ctxnull);
    }

    /// <summary>A result very slightly above (or, when !above, below) c * 10^q in magnitude, c
    /// nonzero, by less than a tenth of a unit in the 34th digit, rounded (inexact): for an
    /// f(x) that differs from x, or from 1, by far less than that. d128bid_nudge
    /// (decimal128-c-libbid src/bid_wide.c).</summary>
    internal static d128 fixedNudge(bool neg, UInt128 c, int q, bool above, Round rounding, context? ctxnull)
    {
        int pad = 34 - digitLen_u128((ulong)c, (ulong)(c >> 64));
        c *= powerOfTen128(pad); // c * 10^pad < 10^34, so it does not overflow
        q -= pad;
        if (above)
        {
            return roundFixed(neg, c, false, q, rounding, ctxnull);
        }
        // 10^33 less a little is 10^34 - 1 tenths and a little
        if (c == powerOfTen128(33))
        {
            c = powerOfTen128(34);
            q--;
        }
        return roundFixed(neg, c - 1, true, q, rounding, ctxnull);
    }

    /// <summary>fixedDecimal, then rounded.</summary>
    private static bool fixedRound(ReadOnlySpan<ulong> m, int n, int sh, int guess, bool neg, int window,
                                   Round rounding, context? ctxnull, out d128 result)
    {
        if (!fixedDecimal(m, n, sh, ref guess, window, out UInt128 z, out bool aboveHalf))
        {
            result = default;
            return false;
        }
        result = roundFixed(neg, z, aboveHalf, guess - 33, rounding, ctxnull);
        return true;
    }

    /// <summary>The sign, the coefficient, the exponent and the power of ten of the first
    /// digit of a finite x.</summary>
    private readonly struct FixedOperand
    {
        internal readonly bool neg;
        internal readonly UInt128 c;
        internal readonly int q, sci;

        internal FixedOperand(d128 x)
        {
            neg = d128.d128_signFlag(x);
            c = d128.d128_u128(x).Value;
            q = d128.d128_qExp(x);
            sci = q + digitLen_u128((ulong)c, (ulong)(c >> 64)) - 1;
        }
    }

    // --- exp and exp10 ---

    /// <summary>Whether c * 10^q, at least 1 and below 10^4, is a whole number, and the
    /// number when it is.</summary>
    private static bool wholeNumber(UInt128 c, int q, out ulong w)
    {
        w = 0;
        if (q >= 0)
        {
            w = (ulong)c * p10lo(q);
            return true;
        }
        if (((ulong)c & ((1UL << ((-q < 31) ? -q : 31)) - 1)) != 0)
        {
            return false; // 2^-q divides c
        }
        for (int k = -q; k > 0;)
        {
            // c / 10^-q, 19 digits at a time, while nothing is left over
            int step = (k < 19) ? k : 19;
            UInt128 quotient = divPow10_q128r64_128(c, step, out ulong r);
            if (r != 0)
            {
                return false;
            }
            c = quotient;
            k -= step;
        }
        w = (ulong)c;
        return true;
    }

    /// <summary>e^x for a finite nonzero x.</summary>
    internal static bool fixedPointExp(d128 x, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if ((a.sci > 4) || (a.sci < -35))
        {
            return false;
        }
        Span<ulong> o = stackalloc ulong[5];
        ofDecimal_fixed64_256(o, a.c, a.q);
        if (o[4] > 14200)
        {
            return false;
        }
        if (!expFixed(o, a.neg, 0, false, 74, out UInt128 z, out bool aboveHalf, out int e10))
        {
            return false;
        }
        result = roundFixed(false, z, aboveHalf, e10, rounding, ctxnull);
        return true;
    }

    /// <summary>10^x for a finite nonzero x. A whole x gives its exact power of ten, with the
    /// preferred exponent 0 (IEEE 754-2019 9.2.2) or as near to it as 34 digits
    /// allow.</summary>
    internal static bool fixedPointExp10(d128 x, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if ((a.sci > 3) || (a.sci < -35))
        {
            return false;
        }
        // A whole x is the only exact one, and there is no half way.
        if ((a.sci >= 0) && wholeNumber(a.c, a.q, out ulong w))
        {
            int whole = a.neg ? -(int)w : (int)w;
            if ((whole < -6176) || (whole > 6144))
            {
                return false;
            }
            // The preferred exponent is 0 (IEEE 754-2019 9.2.2); this is as near as 34 digits
            // allow.
            int zeros = (whole <= 0) ? 0 : ((whole < 33) ? whole : 33);
            result = d128.d128Pack(false, whole - zeros, (long)p10lo(zeros), (long)p10hi(zeros));
            return true;
        }
        Span<ulong> o = stackalloc ulong[5];
        Span<ulong> p = stackalloc ulong[9];
        ofDecimal_fixed64_256(o, a.c, a.q);
        // x = n + the fraction, which is then at least 0
        int n = (int)o[4];
        if (a.neg)
        {
            n = -n - (((o[0] | o[1] | o[2] | o[3]) != 0) ? 1 : 0);
            neg_u64Array(o, 4);
        }
        if ((n > 6144) || (n < -6144))
        {
            return false;
        }
        // Times ln 10. The error is below 2^-240.
        mul_u64Array(p, o, 4, FIXED_LN10, 4);
        ulong carry = 0;
        for (int i = 0; i < 4; i++)
        {
            // FIXED_LN10 is ln 10 - 2: add 2 o[i], a 65-bit value, and the carry
            ulong s = add64(o[i] << 1, p[i + 4], 0, out ulong c1);
            s = add64(s, carry, 0, out ulong c2);
            p[i + 4] = s;
            carry = (o[i] >> 63) + c1 + c2;
        }
        p[8] = carry;
        if (!expFixed(p.Slice(4), false, n, false, 74, out UInt128 z, out bool aboveHalf, out int e10))
        {
            return false;
        }
        result = roundFixed(false, z, aboveHalf, e10, rounding, ctxnull);
        return true;
    }

    /// <summary>o = o ln 2, o having 256 fraction bits and an integer word. It is low by less
    /// than 2^-240.</summary>
    private static void timesLn2(Span<ulong> o)
    {
        Span<ulong> p = stackalloc ulong[9];
        mul_u64Array(p, o, 5, FIXED_LN2, 4);
        for (int i = 0; i < 5; i++)
        {
            o[i] = p[i + 4];
        }
    }

    /// <summary>2^x for a finite nonzero x that is not a whole number (the caller takes those:
    /// 2^n is pown).</summary>
    internal static bool fixedPointExp2(d128 x, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if ((a.sci > 4) || (a.sci < -35))
        {
            return false;
        }
        // |x| ln 2. It is low by less than 2^-240.
        Span<ulong> o = stackalloc ulong[5];
        ofDecimal_fixed64_256(o, a.c, a.q);
        timesLn2(o);
        if (o[4] > 14200)
        {
            return false;
        }
        if (!expFixed(o, a.neg, 0, false, 74, out UInt128 z, out bool aboveHalf, out int e10))
        {
            return false;
        }
        result = roundFixed(false, z, aboveHalf, e10, rounding, ctxnull);
        return true;
    }

    // --- e^x - 1, 2^x - 1 and 10^x - 1 ---

    /// <summary>o = o ln 10, o having 256 fraction bits and an integer word. It is low by
    /// less than 2^-240.</summary>
    private static void timesLn10(Span<ulong> o)
    {
        Span<ulong> p = stackalloc ulong[9];
        mul_u64Array(p, o, 5, FIXED_LN10, 4);
        ulong carry = 0;
        for (int i = 0; i < 5; i++)
        {
            // FIXED_LN10 is ln 10 - 2; the integer word stays below 2^15
            ulong oi = o[i];
            ulong s = add64(oi << 1, p[i + 4], 0, out ulong c1);
            s = add64(s, carry, 0, out ulong c2);
            o[i] = s;
            carry = (oi >> 63) + c1 + c2;
        }
    }

    /// <summary>e^u - 1 for |u| = p / 2^sh below 2^-16 (p has n words, at most 12): the
    /// series, with 192 bits kept after the leading zeros. The error is below 2^-187 of the
    /// result.</summary>
    private static bool expMinusOneNear0(bool neg, ReadOnlySpan<ulong> p, int n, int sh, int guess, Round rounding,
                                         context? ctxnull, out d128 result)
    {
        int top = n - 1;
        while (p[top] == 0)
        {
            top--;
        }
        int cut = 64 * top + bitLen_u64(p[top]) - 192;
        // |u| = z / 2^(192 + g), and the same as a fraction
        Span<ulong> zw = stackalloc ulong[3];
        Span<ulong> fw = stackalloc ulong[3];
        shr_u64Array(zw, 3, p, n, cut);
        int g = sh - cut - 192;
        shr_u64Array(fw, 3, zw, 3, g);
        Fixed192 z = new Fixed192(zw[0], zw[1], zw[2]);
        Fixed192 f = new Fixed192(fw[0], fw[1], fw[2]);
        Fixed192 h = load_fixed192(FIXED_FACT, 13);
        ulong carry;
        for (int k = 12; k >= 2; k--)
        {
            Fixed192 t1 = mul_fixed192(h, f);
            h = neg ? sub_fixed192(load_fixed192(FIXED_FACT, k), t1) : add_fixed192(load_fixed192(FIXED_FACT, k), t1, out carry);
        }
        Fixed192 t = mul_fixed192(z, mul_fixed192(f, h));
        carry = 0;
        Fixed192 y = neg ? sub_fixed192(z, t) : add_fixed192(z, t, out carry);
        Span<ulong> m = stackalloc ulong[4] { y.w0, y.w1, y.w2, carry };
        return fixedRound(m, 4, 192 + g, guess, neg, 70, rounding, ctxnull, out result);
    }

    /// <summary>base^x - 1, for base FIXED_POINT_BASE_E, _2 or _10, for a finite nonzero
    /// x.</summary>
    internal static bool fixedPointExpMinusOne(d128 x, int logBase, Round rounding, context? ctxnull,
                                               out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if ((a.sci > ((logBase == FIXED_POINT_BASE_10) ? 3 : 4)) || (a.sci < -35))
        {
            return false;
        }
        Span<ulong> o = stackalloc ulong[5];
        ofDecimal_fixed64_256(o, a.c, a.q);
        if (logBase == FIXED_POINT_BASE_10)
        {
            timesLn10(o);
        }
        if (logBase == FIXED_POINT_BASE_2)
        {
            timesLn2(o);
        }
        if ((o[4] == 0) && ((o[3] >> 48) == 0))
        {
            // |u| below 2^-16, which makes x below 1, so q < 0: |x| = p / 2^sh exactly, and
            // for 2^x - 1 and 10^x - 1, |u| = |x| ln base = p (ln base) / 2^(sh + 256),
            // FIXED_LN2 being ln 2 and FIXED_LN10 ln 10 - 2.
            Span<ulong> p = stackalloc ulong[12];
            int sh = ofDecimal_u64Array(p, a.c, a.q);
            if (logBase == FIXED_POINT_BASE_E)
            {
                return expMinusOneNear0(a.neg, p, 7, sh, a.sci, rounding, ctxnull, out result);
            }
            Span<ulong> ln = stackalloc ulong[5] { FIXED_LN2[0], FIXED_LN2[1], FIXED_LN2[2], FIXED_LN2[3], 0 };
            if (logBase == FIXED_POINT_BASE_10)
            {
                for (int i = 0; i < 4; i++)
                {
                    ln[i] = FIXED_LN10[i];
                }
                ln[4] = 2;
            }
            Span<ulong> w = stackalloc ulong[12];
            mul_u64Array(w, p, 7, ln, 5);
            return expMinusOneNear0(a.neg, w, 12, sh + 256, a.sci, rounding, ctxnull, out result);
        }
        UInt128 z;
        bool aboveHalf;
        int e10;
        if (a.neg ? (o[4] >= 85) : (o[4] >= 77))
        {
            if (a.neg)
            {
                // e^-85 < 10^-36: -1 and less than a half unit above it
                result = roundFixed(true, powerOfTen128(34) - UInt128.One, true, -34, rounding, ctxnull);
                return true;
            }
            if ((o[4] > 14200) || !expFixed(o, false, 0, true, 74, out z, out aboveHalf, out e10))
            {
                return false;
            }
            result = roundFixed(false, z, aboveHalf, e10, rounding, ctxnull);
            return true;
        }
        if (!expCore(o, a.neg, out Fixed192 y, out long k))
        {
            return false;
        }
        // |e^u - 1|, 192 fraction bits. The error is below 2^-185 (e^u), and |u| is at least
        // 2^-16, so that is below 2^-55 of a unit in the last place.
        Span<ulong> m = stackalloc ulong[6];
        Span<ulong> yw = stackalloc ulong[3] { y.w0, y.w1, y.w2 };
        int guess;
        if (k >= 0)
        {
            Span<ulong> ten = stackalloc ulong[2] { p10lo((int)k), p10hi((int)k) };
            Span<ulong> w = stackalloc ulong[5];
            mul_u64Array(w, yw, 3, ten, 2);
            for (int i = 0; i < 6; i++)
            {
                m[i] = ((i < 5) ? (w[i] << 4) : 0UL) | ((i > 0) ? (w[i - 1] >> 60) : 0UL);
            }
            UInt128 whole = new UInt128(m[4], m[3]) - UInt128.One;
            m[3] = (ulong)whole;
            m[4] = (ulong)(whole >> 64);
            guess = (k > 0) ? (int)k : ((a.sci < 0) ? a.sci : 0);
        }
        else
        {
            int j = (int)((15 - k) >> 4);
            Span<ulong> unit = stackalloc ulong[1] { p10lo(16 * j + (int)k) };
            Span<ulong> scaled = stackalloc ulong[4];
            Span<ulong> w = stackalloc ulong[8];
            mul_u64Array(scaled, yw, 3, unit, 1);
            mul_u64Array(w, scaled, 4, FIXED_P10.Slice(FIXED_P10_ROW_U64_COUNT * j, FIXED_P10_ROW_U64_COUNT), 4);
            shr_u64Array(m, 3, w, 8, 188 + FIXED_P10_SHIFT[j] - 192);
            ulong b = 0;
            for (int i = 0; i < 3; i++)
            {
                m[i] = sub64(0, m[i], b, out b);
            }
            guess = (a.sci < 0) ? a.sci : -1;
        }
        return fixedRound(m, 6, 192, guess, a.neg, 55, rounding, ctxnull, out result);
    }

    // --- Logarithms ---

    /// <summary>s = s / ln 2, half as large: 1 / ln 2 &lt; 2, taken with 255 fraction
    /// bits</summary>
    private static void divideByLn2(Span<ulong> s)
    {
        Span<ulong> p = stackalloc ulong[8];
        mul_u64Array(p, s, 4, FIXED_INVLN2_511.Slice(4), 4);
        p.Slice(4, 4).CopyTo(s);
    }

    /// <summary>s = s / ln 10</summary>
    private static void divideByLn10(Span<ulong> s)
    {
        Span<ulong> p = stackalloc ulong[8];
        mul_u64Array(p, s, 4, FIXED_INVLN10_512.Slice(4), 4);
        p.Slice(4, 4).CopyTo(s);
    }

    /// <summary>s = s / ln base, for s with 192 fraction bits</summary>
    private static void divideByLnBase(Span<ulong> s, int logBase)
    {
        if (logBase == FIXED_POINT_BASE_10)
        {
            divideByLn10(s);
        }
        else if (logBase == FIXED_POINT_BASE_2)
        {
            divideByLn2(s);
            s[3] = (s[3] << 1) | (s[2] >> 63); // and not half as large
            s[2] = (s[2] << 1) | (s[1] >> 63);
            s[1] = (s[1] << 1) | (s[0] >> 63);
            s[0] <<= 1;
        }
    }

    /// <summary>The power of ten of the first digit of s, which has 192 fraction bits; not
    /// below -6</summary>
    private static int firstDigit(ReadOnlySpan<ulong> s)
    {
        int d = (s[3] >= 1000) ? 3 : ((s[3] >= 100) ? 2 : ((s[3] >= 10) ? 1 : 0));
        for (ulong t = s[2]; (s[3] == 0) && (d > -6);)
        {
            // after the point
            ulong hi = mul64(t, 10, out ulong lo);
            d--;
            if (hi != 0)
            {
                break;
            }
            t = lo;
        }
        return d;
    }

    /// <summary>The log of 1 + d * 10^q or, when neg, of 1 - d * 10^q, both below 2^-16: the
    /// series, with 192 bits kept after the leading zeros. The error is below 2^-187 of the
    /// result.</summary>
    private static bool logNear1(int logBase, UInt128 d, int q, bool neg, Round rounding, context? ctxnull,
                                 out d128 result)
    {
        Span<ulong> m = stackalloc ulong[4];
        int shift = lnNear1(d, q, neg, m);
        int guess = q + digitLen_u128((ulong)d, (ulong)(d >> 64)) - 1;
        if (logBase == FIXED_POINT_BASE_2)
        {
            divideByLn2(m);
            shift--;
        }
        else if (logBase == FIXED_POINT_BASE_10)
        {
            divideByLn10(m);
        }
        return fixedRound(m, 4, shift, guess, neg, 70, rounding, ctxnull, out result);
    }

    /// <summary>s, the log of x, rounded. Below 6 last bits of error, and 10 in base 2. |ln
    /// x| >= 2^-17 here, so that is below 2^-62 of a unit in the last place. In base 10 both
    /// are smaller by ln 10, but for the last bit lost by the division.</summary>
    private static bool roundLog(Span<ulong> s, int logBase, Round rounding, context? ctxnull, out d128 result)
    {
        bool neg = (long)s[3] < 0;
        if (neg)
        {
            neg_u64Array(s, 4);
        }
        divideByLnBase(s, logBase);
        return fixedRound(s, 4, 192, firstDigit(s), neg, 58, rounding, ctxnull, out result);
    }

    /// <summary>The log of x in base FIXED_POINT_BASE_*, for a finite x above zero.</summary>
    internal static bool fixedPointLog(d128 x, int logBase, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if ((a.q <= 0) && (a.q >= -34))
        {
            UInt128 one = powerOfTen128(-a.q);
            bool below = a.c < one;
            UInt128 d = below ? one - a.c : a.c - one;
            if (d == UInt128.Zero)
            {
                return false; // x = 1
            }
            if (d < (one >> 16))
            {
                return logNear1(logBase, d, a.q, below, rounding, ctxnull, out result);
            }
        }
        // x = 10^q 2^e (1 + v)
        ulong cHi = (ulong)(a.c >> 64);
        int e = ((cHi != 0) ? 64 + bitLen_u64(cHi) : bitLen_u64((ulong)a.c)) - 1;
        UInt128 cf = (e == 0) ? UInt128.Zero : a.c << (128 - e);
        Span<ulong> v = stackalloc ulong[3] { 0, (ulong)cf, (ulong)(cf >> 64) };
        Span<ulong> s = stackalloc ulong[4];
        addMultiple(s, FIXED_LN10, 2, a.q);
        addMultiple(s, FIXED_LN2, 0, e);
        lnCore(v, s);
        return roundLog(s, logBase, rounding, ctxnull, out result);
    }

    /// <summary>The log of 1 + x in base FIXED_POINT_BASE_*, for a finite nonzero x above
    /// -1.</summary>
    internal static bool fixedPointLogOnePlus(d128 x, int logBase, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        FixedOperand a = new FixedOperand(x);
        if (a.sci < -35)
        {
            // ln(1 + x) is x - x^2 / 2: x nudged; in base 2 or 10 it is not
            if (logBase != FIXED_POINT_BASE_E)
            {
                return false;
            }
            result = fixedNudge(a.neg, a.c, a.q, a.neg, rounding, ctxnull);
            return true;
        }
        int q = a.q;
        Span<ulong> w = stackalloc ulong[7]; // 1 + x = w * 10^q, exactly
        w[0] = (ulong)a.c;
        w[1] = (ulong)(a.c >> 64);
        if (q < -38)
        {
            // so |x| is below 10^-5
            return logNear1(logBase, a.c, q, a.neg, rounding, ctxnull, out result);
        }
        if (q < 0)
        {
            UInt128 one = powerOfTen128(-q);
            if (a.c < (one >> 16))
            {
                return logNear1(logBase, a.c, q, a.neg, rounding, ctxnull, out result);
            }
            if (a.neg && !(a.c < one))
            {
                return false; // x <= -1: the caller's
            }
            one = a.neg ? one - a.c : one + a.c;
            w[0] = (ulong)one;
            w[1] = (ulong)(one >> 64);
        }
        else if (a.neg)
        {
            return false; // x <= -1: the caller's
        }
        else if (a.sci < 57)
        {
            // and beyond that, 1 is too small to matter
            Span<ulong> t = stackalloc ulong[4];
            Span<ulong> cw = stackalloc ulong[2] { (ulong)a.c, (ulong)(a.c >> 64) };
            pow10_4(q, out t[0], out t[1], out t[2], out t[3]);
            mul_u64Array(w, cw, 2, t, 4);
            ulong b = 1;
            for (int i = 0; i < 3; i++)
            {
                w[i] = add64(w[i], 0, b, out b);
            }
            q = 0;
        }
        // w = 2^e (1 + v), w below 2^192
        int top = 2;
        while (w[top] == 0)
        {
            top--;
        }
        int e = 64 * top + bitLen_u64(w[top]) - 1;
        Span<ulong> v = stackalloc ulong[3];
        Span<ulong> wide = stackalloc ulong[6] { 0, 0, 0, w[0], w[1], w[2] };
        Span<ulong> s = stackalloc ulong[4];
        shr_u64Array(v, 3, wide, 6, e);
        addMultiple(s, FIXED_LN10, 2, q);
        addMultiple(s, FIXED_LN2, 0, e);
        lnCore(v, s);
        return roundLog(s, logBase, rounding, ctxnull, out result); // the error is as for the log of x
    }
}

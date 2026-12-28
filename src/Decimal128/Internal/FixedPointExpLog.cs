// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Fixed-point exp and ln, for pow (D128PowFixedPoint.cs) and the elementary functions
// (FixedPointElementary.cs). Words are least significant first. Products keep the high
// words and drop the rest, so each is low by less than one last bit. Ported from
// decimal128-c (core/include/FixedPointExpLog.h), which copied them from
// decimal128-c-libbid 7180e91 (src/bid_fixed.h and src/bid_explog.h); only expFixed
// differs from there: it returns the digits, the exponent and whether the fraction is
// above a half, which the caller rounds, instead of a BID value. unsignedDividePow10
// (decimal128-c's u128_divPow10) and fixedUnitOverTen (fixed_unitOverTen) are
// decimal128-c's. The tables are in ElementaryTables.cs.
//
// In C#: C's unsigned __int128 is UInt128, whose arithmetic wraps, as C's does. Word
// strings are spans; the C's small temporary buffers are stackalloc'd. A function that
// returns false in C returns false here too, with its outputs not to be used.

using System.Runtime.CompilerServices;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

internal static class FixedPointExpLog
{
    /// <summary>Three words, least significant first: 192 fraction bits unless said
    /// otherwise (the C's F3).</summary>
    internal readonly struct FixedThreeWords
    {
        internal readonly ulong w0, w1, w2;

        internal FixedThreeWords(ulong w0, ulong w1, ulong w2)
        {
            this.w0 = w0;
            this.w1 = w1;
            this.w2 = w2;
        }
    }

    /// <summary>The UInt128 with these words.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 wordsToUnsigned128(ulong high, ulong low)
    {
        return new UInt128(high, low);
    }

    /// <summary>a * b + x + y, which never exceeds 128 bits, as its high word, and its low
    /// word in low.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong multiplyAdd(ulong a, ulong b, ulong x, ulong y, out ulong low)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        lo += x;
        hi += (lo < x) ? 1UL : 0UL;
        lo += y;
        hi += (lo < y) ? 1UL : 0UL;
        low = lo;
        return hi;
    }

    /// <summary>10^k for k from 0 to 38.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static UInt128 fixedTen(int k)
    {
        return wordsToUnsigned128(p10hi(k), p10lo(k));
    }

    /// <summary>Row i of a three-word table.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixedThreeWords fixedLoad(ReadOnlySpan<ulong> table, int i)
    {
        ReadOnlySpan<ulong> p = table.Slice(3 * i, 3);
        return new FixedThreeWords(p[0], p[1], p[2]);
    }

    /// <summary>The top two words of row i of a three-word table.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 fixedTop(ReadOnlySpan<ulong> table, int i)
    {
        ReadOnlySpan<ulong> p = table.Slice(3 * i, 3);
        return wordsToUnsigned128(p[2], p[1]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FixedThreeWords fixedOf(UInt128 a)
    {
        return new FixedThreeWords(0, (ulong)a, (ulong)(a >> 64));
    }

    /// <summary>a + b, and the carry out.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixedThreeWords fixedAdd(FixedThreeWords a, FixedThreeWords b, out ulong carry)
    {
        ulong s0 = add64(a.w0, b.w0, 0, out ulong c);
        ulong s1 = add64(a.w1, b.w1, c, out c);
        ulong s2 = add64(a.w2, b.w2, c, out carry);
        return new FixedThreeWords(s0, s1, s2);
    }

    /// <summary>a - b, modulo 2^192.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixedThreeWords fixedSubtract(FixedThreeWords a, FixedThreeWords b)
    {
        ulong d0 = sub64(a.w0, b.w0, 0, out ulong c);
        ulong d1 = sub64(a.w1, b.w1, c, out c);
        ulong d2 = sub64(a.w2, b.w2, c, out _);
        return new FixedThreeWords(d0, d1, d2);
    }

    /// <summary>The high 192 bits of a * b, without the low partial products'
    /// carries.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixedThreeWords fixedMultiply(FixedThreeWords a, FixedThreeWords b)
    {
        ulong t0hi = mul64(a.w0, b.w0, out _);
        ulong th = multiplyAdd(a.w0, b.w1, t0hi, 0, out ulong tl);
        ulong r1 = tl;
        th = multiplyAdd(a.w0, b.w2, th, 0, out tl);
        ulong r2 = tl;
        ulong r3 = th;
        th = multiplyAdd(a.w1, b.w0, r1, 0, out _);
        ulong c = th;
        th = multiplyAdd(a.w1, b.w1, r2, c, out tl);
        r2 = tl;
        c = th;
        th = multiplyAdd(a.w1, b.w2, r3, c, out tl);
        r3 = tl;
        ulong r4 = th;
        th = multiplyAdd(a.w2, b.w0, r2, 0, out _);
        c = th;
        th = multiplyAdd(a.w2, b.w1, r3, c, out tl);
        r3 = tl;
        c = th;
        th = multiplyAdd(a.w2, b.w2, r4, c, out tl);
        return new FixedThreeWords(r3, tl, th);
    }

    /// <summary>The high 192 bits of a * a (the C's f3_sqr).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FixedThreeWords fixedSquare(FixedThreeWords a)
    {
        // The products of two different words, doubled, and the squares of the words.
        ulong th = mul64(a.w0, a.w1, out ulong c1);
        th = multiplyAdd(a.w0, a.w2, th, 0, out ulong c2);
        ulong c4 = multiplyAdd(a.w1, a.w2, th, 0, out ulong c3);
        ulong s0h = mul64(a.w0, a.w0, out _);
        ulong s1h = mul64(a.w1, a.w1, out ulong s1l);
        ulong s2h = mul64(a.w2, a.w2, out ulong s2l);
        add64(c1 << 1, s0h, 0, out ulong c);
        add64((c2 << 1) | (c1 >> 63), s1l, c, out c);
        ulong r0 = add64((c3 << 1) | (c2 >> 63), s1h, c, out c);
        ulong r1 = add64((c4 << 1) | (c3 >> 63), s2l, c, out c);
        return new FixedThreeWords(r0, r1, s2h + (c4 >> 63) + c);
    }

    /// <summary>The high 128 bits of a * b.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 multiplyHigh128(UInt128 a, UInt128 b)
    {
        ulong a0 = (ulong)a, a1 = (ulong)(a >> 64), b0 = (ulong)b, b1 = (ulong)(b >> 64);
        ulong p00h = mul64(a0, b0, out _);
        ulong p01h = mul64(a0, b1, out ulong p01l);
        ulong p10h = mul64(a1, b0, out ulong p10l);
        ulong p11h = mul64(a1, b1, out ulong p11l);
        ulong w1 = add64(p00h, p01l, 0, out ulong c1);
        add64(w1, p10l, 0, out ulong c1b);
        ulong w2 = add64(p11l, p01h, c1, out ulong c2);
        ulong w2b = add64(w2, p10h, c1b, out ulong c2b);
        return wordsToUnsigned128(p11h + c2 + c2b, w2b);
    }

    /// <summary>r[0 .. na+nb] = a * b</summary>
    internal static void wordsMultiply(Span<ulong> r, ReadOnlySpan<ulong> a, int na, ReadOnlySpan<ulong> b, int nb)
    {
        r.Slice(0, na + nb).Clear();
        for (int i = 0; i < na; i++)
        {
            ulong c = 0;
            ulong ai = a[i];
            for (int j = 0; j < nb; j++)
            {
                c = multiplyAdd(ai, b[j], r[i + j], c, out ulong l);
                r[i + j] = l;
            }
            r[i + nb] = c;
        }
    }

    /// <summary>r[0 .. 2n] = a * a, as wordsMultiply(r, a, n, a, n) gives it: the products of
    /// two different words once, doubled, then the squares of the words (the C's
    /// words_sqr).</summary>
    internal static void wordsSquare(Span<ulong> r, ReadOnlySpan<ulong> a, int n)
    {
        r.Slice(0, 2 * n).Clear();
        for (int i = 0; i < n; i++)
        {
            ulong c = 0;
            ulong ai = a[i];
            for (int j = i + 1; j < n; j++)
            {
                c = multiplyAdd(ai, a[j], r[i + j], c, out ulong l);
                r[i + j] = l;
            }
            r[i + n] = c;
        }
        ulong top = 0, cy = 0;
        for (int i = 0; i < 2 * n; i++)
        {
            ulong w = r[i];
            r[i] = (w << 1) | top;
            top = w >> 63;
        }
        for (int i = 0; i < n; i++)
        {
            ulong sh = mul64(a[i], a[i], out ulong sl);
            r[2 * i] = add64(r[2 * i], sl, cy, out cy);
            r[2 * i + 1] = add64(r[2 * i + 1], sh, cy, out cy);
        }
    }

    /// <summary>r[0 .. n] = a[0 .. na] >> s</summary>
    internal static void wordsShiftRight(Span<ulong> r, int n, ReadOnlySpan<ulong> a, int na, int s)
    {
        int ws = s >> 6;
        int bs = s & 63;
        for (int i = 0; i < n; i++)
        {
            ulong lo = (i + ws < na) ? a[i + ws] : 0;
            ulong hi = (i + ws + 1 < na) ? a[i + ws + 1] : 0;
            r[i] = (bs == 0) ? lo : ((lo >> bs) | (hi << (64 - bs)));
        }
    }

    internal static void wordsNegate(Span<ulong> a, int n)
    {
        ulong b = 0;
        for (int i = 0; i < n; i++)
        {
            a[i] = sub64(0, a[i], b, out b);
        }
    }

    /// <summary>c * 10^q for c &lt; 10^34 and -80 &lt;= q &lt; 0, as p / 2^(the return
    /// value).</summary>
    internal static int wordsDecimal(Span<ulong> p, UInt128 c, int q)
    {
        int j = (15 - q) >> 4;
        ulong m = p10lo(16 * j + q);
        ulong t0hi = mul64((ulong)c, m, out ulong t0lo);
        ulong th = multiplyAdd((ulong)(c >> 64), m, t0hi, 0, out ulong tl);
        Span<ulong> cw = stackalloc ulong[3] { t0lo, tl, th };
        wordsMultiply(p, cw, 3, FIXED_P10.Slice(FIXED_P10_ROW_WORDS * j, FIXED_P10_ROW_WORDS), 4);
        return FIXED_P10_SHIFT[j];
    }

    /// <summary>|c * 10^q|, below 10^18 and at least 10^-35, as 256 fraction bits and an
    /// integer word (the C's toFixed).</summary>
    internal static void toFixed(Span<ulong> o, UInt128 c, int q)
    {
        if (q >= 0)
        {
            o[0] = 0;
            o[1] = 0;
            o[2] = 0;
            o[3] = 0;
            o[4] = (ulong)c * p10lo(q);
        }
        else
        {
            Span<ulong> p = stackalloc ulong[7];
            int sh = wordsDecimal(p, c, q);
            wordsShiftRight(o, 5, p, 7, sh - 256);
        }
    }

    /// <summary>floor(a / 10^k), k from 0 to 19, with a mod 10^k in rem: reciprocal
    /// multiplies, no divide (the C's u128_divPow10).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static UInt128 unsignedDividePow10(UInt128 a, int k, out ulong rem)
    {
        udiv128by64_pow10((ulong)(a >> 64), (ulong)a, k, out ulong quotientHigh, out ulong quotientLow, out rem);
        return wordsToUnsigned128(quotientHigh, quotientLow);
    }

    /// <summary>floor((2^128 - 1) / 10^m), m from 1 to 38: 10^-m in 128 fraction bits, low
    /// by less than a bit (the C's fixed_unitOverTen).</summary>
    internal static UInt128 fixedUnitOverTen(int m)
    {
        UInt128 a = UInt128.MaxValue;
        if (m > 19)
        {
            a = unsignedDividePow10(a, 19, out _);
            m -= 19;
        }
        return unsignedDividePow10(a, m, out _);
    }

    /// <summary>log10(e), the C's 0.43429448190325182765: the same double.</summary>
    private const double LOG10_E = 0.43429448190325182765;

    /// <summary>e^x for |x| = o, at most 14200, as y 10^k: y has 188 fraction bits, its
    /// error is below 6 of the last, and it is 1 or a last bit less, to 10. False, never in
    /// practice, when r is not below ln 10 as computed. o's fraction words are
    /// overwritten.</summary>
    internal static bool expCore(Span<ulong> o, bool neg, out FixedThreeWords y, out long kOut)
    {
        y = default;
        kOut = 0;
        long whole = (long)o[4];
        if (neg)
        {
            // x, rounded down
            whole = -whole - (((o[0] | o[1] | o[2] | o[3]) != 0) ? 1L : 0L);
            wordsNegate(o, 4);
        }
        Span<ulong> f = o;
        // k, then r in [0, ln 10). The estimate of k is off by at most 1.
        double t = ((double)whole + (double)f[3] * (1.0 / 18446744073709551616.0)) * LOG10_E; // f[3] * 2^-64
        long k = (long)t;
        k -= ((double)k > t) ? 1L : 0L;
        ulong ak = (k < 0) ? 0UL - (ulong)k : (ulong)k;
        ReadOnlySpan<ulong> ln10 = FIXED_LN10;
        Span<ulong> kl = stackalloc ulong[5];
        Span<ulong> r = stackalloc ulong[4];
        Span<ulong> akw = stackalloc ulong[1] { ak };
        wordsMultiply(kl, akw, 1, ln10, 4);
        long ki = (long)(2UL * ak + kl[4]);
        ulong b = 0;
        if (k >= 0)
        {
            for (int i = 0; i < 4; i++)
            {
                r[i] = sub64(f[i], kl[i], b, out b);
            }
            whole -= ki + (long)b;
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                r[i] = add64(f[i], kl[i], b, out b);
            }
            whole += ki + (long)b;
        }
        if (whole < 0)
        {
            k--;
            b = 0;
            for (int i = 0; i < 4; i++)
            {
                r[i] = add64(r[i], ln10[i], b, out b);
            }
            whole += 2 + (long)b;
        }
        else if ((whole > 2) || ((whole == 2) && (r[3] > ln10[3])))
        {
            k++;
            b = 0;
            for (int i = 0; i < 4; i++)
            {
                r[i] = sub64(r[i], ln10[i], b, out b);
            }
            whole -= 2 + (long)b;
        }
        // r = i1/4 + i2/32 + i3/256 + s, the s < 2^-8 being low by at most 1.1 last bits
        ulong i1 = (((ulong)(uint)whole << 2) & 0xffffffffUL) | (r[3] >> 62);
        int i2 = (int)((r[3] >> 59) & 7);
        int i3 = (int)((r[3] >> 56) & 7);
        if (i1 > 9)
        {
            return false;
        }
        FixedThreeWords s = new FixedThreeWords(r[1], r[2], r[3] & ((1UL << 56) - 1));
        // e = e^s - 1 = s + s^2 (1/2! + s/3! + ... + s^18/20!). The high terms need 128 bits.
        UInt128 s2 = wordsToUnsigned128(s.w2, s.w1);
        UInt128 h = fixedTop(FIXED_FACT, 20);
        for (int n = 19; n >= 9; n--)
        {
            h = fixedTop(FIXED_FACT, n) + multiplyHigh128(h, s2);
        }
        FixedThreeWords p = fixedOf(h);
        for (int n = 8; n >= 2; n--)
        {
            p = fixedAdd(fixedLoad(FIXED_FACT, n), fixedMultiply(p, s), out _);
        }
        FixedThreeWords e = fixedAdd(s, fixedMultiply(fixedSquare(s), p), out _);
        // Last bits of error, all told: e below 2.7, m below 4.5 (2^-192); a below 1.9, and
        // y below 6 (2^-188). Times 10^33, that is below 2^-75 of a unit in the last place.
        FixedThreeWords m = fixedLoad(EXP_T3, i3);
        m = fixedAdd(fixedAdd(m, e, out _), fixedMultiply(m, e), out _);
        FixedThreeWords a = fixedLoad(EXP_T1, (int)i1);
        a = fixedAdd(a, fixedMultiply(a, fixedLoad(EXP_T2, i2)), out _);
        y = fixedAdd(a, fixedMultiply(a, m), out _);
        kOut = k;
        return true;
    }

    /// <summary>The same times 10^n or, when less1, minus 1, as its 34 digits z * 10^e10 and
    /// whether the fraction after z is above a half; the error is below 2^-window of a unit.
    /// With less1 the result must be at least 10^33 (x at least 77). False when that does
    /// not decide the rounding, or near the ends of the range.</summary>
    internal static bool expFixed(Span<ulong> o, bool neg, long n, bool less1, int window, out UInt128 zOut,
                                  out bool aboveHalf, out int e10Out)
    {
        zOut = 0;
        aboveHalf = false;
        e10Out = 0;
        if (!expCore(o, neg, out FixedThreeWords y, out long k))
        {
            return false;
        }
        Span<ulong> w = stackalloc ulong[5];
        Span<ulong> ten = stackalloc ulong[2] { p10lo(33), p10hi(33) };
        Span<ulong> yw = stackalloc ulong[3] { y.w0, y.w1, y.w2 };
        wordsMultiply(w, yw, 3, ten, 2);
        UInt128 z = wordsToUnsigned128((w[3] >> 60) | (w[4] << 4), (w[2] >> 60) | (w[3] << 4));
        UInt128 fr = wordsToUnsigned128((w[2] << 4) | (w[1] >> 60), (w[1] << 4) | (w[0] >> 60));
        if (less1)
        {
            if (k < 33)
            {
                return false;
            }
            // 1 is 10^(33 - k) of a unit: the whole unit at k = 33, a fraction of 128 bits up
            // to k = 71, and beyond that below the error.
            UInt128 one = UInt128.Zero;
            if (k == 33)
            {
                z -= UInt128.One;
            }
            else if (k - 33 <= 38)
            {
                one = fixedUnitOverTen((int)(k - 33));
            }
            if (fr < one)
            {
                z -= UInt128.One;
            }
            fr -= one;
        }
        UInt128 gap = UInt128.One << (128 - window);
        UInt128 half = UInt128.One << 127;
        if ((fr + gap < gap * 2) || (fr - half + gap < gap * 2))
        {
            return false;
        }
        // The last exponent in range is left out, for rounding up to the next.
        long e10 = k + n - 33;
        UInt128 ten33 = fixedTen(33);
        if ((z < ten33) || (z >= ten33 * 10) || (e10 < -6176) || (e10 > 6110))
        {
            return false;
        }
        zOut = z;
        aboveHalf = fr >= half;
        e10Out = (int)e10;
        return true;
    }

    /// <summary>s += f</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void addFraction(Span<ulong> s, ulong f0, ulong f1, ulong f2)
    {
        s[0] = add64(s[0], f0, 0, out ulong c);
        s[1] = add64(s[1], f1, c, out c);
        s[2] = add64(s[2], f2, c, out c);
        s[3] += c;
    }

    /// <summary>s += k (whole + f / 2^256), to within a last bit</summary>
    internal static void addMultiple(Span<ulong> s, ReadOnlySpan<ulong> f, ulong whole, long k)
    {
        ulong a = (k < 0) ? 0UL - (ulong)k : (ulong)k;
        Span<ulong> p = stackalloc ulong[5];
        Span<ulong> aw = stackalloc ulong[1] { a };
        wordsMultiply(p, aw, 1, f, 4);
        p[4] += whole * a;
        ulong b = 0;
        if (k >= 0)
        {
            for (int i = 0; i < 4; i++)
            {
                s[i] = add64(s[i], p[i + 1], b, out b);
            }
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                s[i] = sub64(s[i], p[i + 1], b, out b);
            }
        }
    }

    /// <summary>v = (1 + v) a / 2^bits - 1, exactly, with a / 2^bits just above 1 / (1 +
    /// v)</summary>
    private static void shrink(Span<ulong> v, ulong a, int bits)
    {
        Span<ulong> w = stackalloc ulong[4];
        Span<ulong> aw = stackalloc ulong[1] { a };
        wordsMultiply(w, aw, 1, v, 3);
        w[3] += a;
        for (int i = 0; i < 3; i++)
        {
            v[i] = (w[i] >> bits) | (w[i + 1] << (64 - bits));
        }
    }

    /// <summary>s += ln(1 + v), to within 3 last bits. It overwrites v.</summary>
    internal static void lnCore(Span<ulong> v, Span<ulong> s)
    {
        int i = (int)(v[2] >> 61);
        addFraction(s, LOG_T1[3 * i], LOG_T1[3 * i + 1], LOG_T1[3 * i + 2]);
        shrink(v, LOG_A1[i], 6);
        i = (int)(v[2] >> 58);
        addFraction(s, LOG_T2[3 * i], LOG_T2[3 * i + 1], LOG_T2[3 * i + 2]);
        shrink(v, LOG_A2[i], 9);
        i = (int)(v[2] >> 55);
        addFraction(s, LOG_T3[3 * i], LOG_T3[3 * i + 1], LOG_T3[3 * i + 2]);
        shrink(v, LOG_A3[i], 12);
        // ln(1 + z) = z - z^2 (1/2 - z/3 + ... - z^23/25). The high terms need 128 bits.
        FixedThreeWords z = new FixedThreeWords(v[0], v[1], v[2]);
        UInt128 z2 = wordsToUnsigned128(z.w2, z.w1);
        UInt128 h = fixedTop(FIXED_INV, 25);
        for (int n = 24; n >= 9; n--)
        {
            h = fixedTop(FIXED_INV, n) - multiplyHigh128(h, z2);
        }
        FixedThreeWords p = fixedOf(h);
        for (int n = 8; n >= 2; n--)
        {
            p = fixedSubtract(fixedLoad(FIXED_INV, n), fixedMultiply(p, z));
        }
        FixedThreeWords l = fixedSubtract(z, fixedMultiply(fixedSquare(z), p));
        addFraction(s, l.w0, l.w1, l.w2);
    }

    /// <summary>|ln(1 + d * 10^q)| or, when neg, |ln(1 - d * 10^q)|, as m / 2^(the return
    /// value), for d * 10^q below 2^-16. The error is below 2^-187 of it.</summary>
    internal static int lnNear1(UInt128 d, int q, bool neg, Span<ulong> m)
    {
        Span<ulong> p = stackalloc ulong[7];
        int sh = wordsDecimal(p, d, q);
        int top = 6;
        while (p[top] == 0)
        {
            top--;
        }
        int cut = 64 * top + bitLen_u64(p[top]) - 192;
        // |x - 1| = z / 2^(192 + g), and the same as a fraction
        Span<ulong> zw = stackalloc ulong[3];
        wordsShiftRight(zw, 3, p, 7, cut);
        int g = sh - cut - 192;
        Span<ulong> fw = stackalloc ulong[3];
        wordsShiftRight(fw, 3, zw, 3, g);
        FixedThreeWords z = new FixedThreeWords(zw[0], zw[1], zw[2]);
        FixedThreeWords f = new FixedThreeWords(fw[0], fw[1], fw[2]);
        FixedThreeWords h = fixedLoad(FIXED_INV, 13);
        for (int n = 12; n >= 2; n--)
        {
            FixedThreeWords t1 = fixedMultiply(h, f);
            h = neg ? fixedAdd(fixedLoad(FIXED_INV, n), t1, out _) : fixedSubtract(fixedLoad(FIXED_INV, n), t1);
        }
        FixedThreeWords t = fixedMultiply(z, fixedMultiply(f, h));
        ulong carry = 0;
        FixedThreeWords y;
        if (neg)
        {
            y = fixedAdd(z, t, out carry);
        }
        else
        {
            y = fixedSubtract(z, t);
        }
        m[0] = y.w0;
        m[1] = y.w1;
        m[2] = y.w2;
        m[3] = carry;
        return 192 + g;
    }
}

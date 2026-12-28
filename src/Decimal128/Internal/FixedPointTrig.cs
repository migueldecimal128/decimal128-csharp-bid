// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The trigonometric functions in fixed point. The half-revolution kernels: sin and cos of pi g
// from a table of step 1/1024 and short series in 192 bits; for g below 2^-12 the series alone,
// on pi g normalized; tan and cot as sin times a Newton reciprocal of cos, and the reverse. sin,
// cos and tan of x through |x| / pi with 512 bits of 1/pi, its integer part split off exactly and
// its fraction folded as for the half-revolution forms, then the same kernels. The inverse
// functions: the angle of a point (x, y) from a table of atan((2j + 1)/128), j from 0 to 63, one
// division and a short series; for y/x below 2^-11 the series alone; asin and acos through the
// root of 1 - a^2 by a Newton reciprocal root. Near 0, the series in x itself in a 4-word binary
// floating point (Base2FloatArithmetic.cs). Like FixedPointHyperbolic.cs's function, each
// returns true with the correctly rounded result and its flags in ctxnull when its error bound
// decides the rounding, and false, with no result and no flags, when it does not; the caller then
// takes the base-2 float kernel (Base2FloatKernel.cs).
//
// Ported from decimal128-c (core/src/FixedPointTrig.c and core/include/FixedPointTrig.h). The
// tables are in FixedPointTrigTables.cs.
//
// In C#: C's unsigned __int128 is UInt128; the C's F3 is FixedThreeWords and its f3_* the
// fixed* functions of FixedPointExpLog.cs; the C's word buffers are stackalloc'd spans, and its
// out-pointers are out parameters, as in FixedPointHyperbolic.cs. W is the C's 256-bit W(name)
// and Base2Float256 its Base2Float. The C's hexadecimal floating-point constants are the exact
// powers of two below.

using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.FixedPointTrigTables;
using static Decimal128.Internal.Base2FloatTables;
using W = Decimal128.Internal.Base2FloatArithmetic<Decimal128.Internal.WideWords4>;
using Base2Float256 = Decimal128.Internal.Base2Float<Decimal128.Internal.WideWords4>;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

internal static class FixedPointTrig
{
    // 2^64, 2^-64 and 2^-128, exactly (the C's 0x1p64, 0x1p-64 and 0x1p-128).
    private const double TWO_TO_THE_64 = 18446744073709551616.0;
    private const double TWO_TO_THE_MINUS_64 = 1.0 / 18446744073709551616.0;
    private const double TWO_TO_THE_MINUS_128 = TWO_TO_THE_MINUS_64 * TWO_TO_THE_MINUS_64;

    private static readonly FixedThreeWords zero = new FixedThreeWords(0, 0, 0);
    private static readonly FixedThreeWords allOnes = new FixedThreeWords(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue);

    /// <summary>v times 10^e10, v at least 10^-42 and below 2^128, rounded, its relative error
    /// being below 2^-(window + 114) (a 34-digit value is below 2^113 units).</summary>
    private static bool roundValue(Base2Float256 v, int e10, int window, bool neg, Round rounding, context? ctxnull,
                                   out d128 result)
    {
        result = default;
        Span<ulong> vw = W.words(ref v);
        Span<ulong> m = stackalloc ulong[5] { 0, vw[0], vw[1], vw[2], vw[3] }; // v = m / 2^(320 - v.e)
        int guess = (int)Math.Floor(((double)v.e - 1) * 0.30102999566398120);
        if (!fixedDecimal(m, 5, 320 - v.e, ref guess, window, out UInt128 z, out bool aboveHalf))
        {
            return false;
        }
        result = roundFixed(neg, z, aboveHalf, guess - 33 + e10, rounding, ctxnull);
        return true;
    }

    /// <summary>sin t / t = 1 - t^2/3! + t^4/5! - ..., for t below 2^-9.9: ten terms leave out less
    /// than 2^-250.</summary>
    private static Base2Float256 sinOverT(Base2Float256 t2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 10; n >= 1; n--)
        {
            s = W.sub(one, W.divw(W.mul(t2, s), (2 * n) * (2 * n + 1)));
        }
        return s;
    }

    /// <summary>cos t = 1 - t^2/2! + t^4/4! - ...</summary>
    private static Base2Float256 cosSeries(Base2Float256 t2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 10; n >= 1; n--)
        {
            s = W.sub(one, W.divw(W.mul(t2, s), (2 * n - 1) * (2 * n)));
        }
        return s;
    }

    /// <summary>The 192-bit fraction a shifted left by 2, its top 2 bits being 0.</summary>
    private static FixedThreeWords fixedShiftLeft2(FixedThreeWords a)
    {
        return new FixedThreeWords(a.w0 << 2, (a.w1 << 2) | (a.w0 >> 62), (a.w2 << 2) | (a.w1 >> 62));
    }

    private static FixedThreeWords fixedShiftLeft1(FixedThreeWords a)
    {
        return new FixedThreeWords(a.w0 << 1, (a.w1 << 1) | (a.w0 >> 63), (a.w2 << 1) | (a.w1 >> 63));
    }

    /// <summary>a shifted left by z, 0 &lt;= z &lt; 64, its top z bits being 0.</summary>
    private static FixedThreeWords fixedShiftLeft(FixedThreeWords a, int z)
    {
        if (z == 0)
        {
            return a;
        }
        return new FixedThreeWords(a.w0 << z, (a.w1 << z) | (a.w0 >> (64 - z)), (a.w2 << z) | (a.w1 >> (64 - z)));
    }

    /// <summary>a shifted right by s, s at least 0 (the C's f3_shr).</summary>
    private static FixedThreeWords fixedShiftRight(FixedThreeWords a, int s)
    {
        Span<ulong> aw = stackalloc ulong[3] { a.w0, a.w1, a.w2 };
        Span<ulong> r = stackalloc ulong[3];
        wordsShiftRight(r, 3, aw, 3, s);
        return new FixedThreeWords(r[0], r[1], r[2]);
    }

    /// <summary>1/(2d) for d in [0.5, 1), in (0.5, 1): two Newton steps from a double, 53 -&gt; 106
    /// -&gt; 212 bits. Each step is at most the true value (1/d (1 - (1 - dY)^2)), and the products
    /// are low, so Y never passes 1. The result is low by below 4 last bits.</summary>
    private static FixedThreeWords halfReciprocal(FixedThreeWords d)
    {
        double y = 0.5 / ((double)d.w2 * TWO_TO_THE_MINUS_64 + (double)d.w1 * TWO_TO_THE_MINUS_128);
        FixedThreeWords r = new FixedThreeWords(0, 0, (y >= 1) ? ulong.MaxValue : (ulong)(y * TWO_TO_THE_64));
        FixedThreeWords half = new FixedThreeWords(0, 0, 1UL << 63);
        for (int i = 0; i < 2; i++) // r += 2 r (1/2 - d r)
        {
            FixedThreeWords p = fixedMultiply(d, r);
            if ((p.w2 >> 63) != 0)
            {
                r = fixedSubtract(r, fixedShiftLeft1(fixedMultiply(r, fixedSubtract(p, half))));
            }
            else
            {
                r = fixedAdd(r, fixedShiftLeft1(fixedMultiply(r, fixedSubtract(half, p))), out _);
            }
        }
        return r;
    }

    /// <summary>From s2 = s^2, below 2^-16.7: p = 1/3! - s^2/5! + ... + s^14/17! and q = 1/2! -
    /// s^2/4! + ... + s^14/16!, so that sin s = s - s s^2 p and vers s = 1 - cos s = s^2 q. They
    /// leave out s^19/19! and s^18/18!, below 2^-215 and 2^-202, and are low by below 4 last
    /// bits.</summary>
    private static void sinVersSeries(FixedThreeWords s2, out FixedThreeWords p, out FixedThreeWords q)
    {
        p = fixedLoad(FIXED_FACT, 17);
        q = fixedLoad(FIXED_FACT, 16);
        for (int i = 15; i >= 3; i -= 2)
        {
            p = fixedSubtract(fixedLoad(FIXED_FACT, i), fixedMultiply(s2, p));
        }
        for (int i = 14; i >= 2; i -= 2)
        {
            q = fixedSubtract(fixedLoad(FIXED_FACT, i), fixedMultiply(s2, q));
        }
    }

    /// <summary>The rotation by the angle A = pi j / 1024 of the table: from sin s and vers s = 1 -
    /// cos s to sin(A + s) and vers(A + s), with sin A and vers A from the table.
    ///   sin(A + s) = sin A - sin A vers s + sin s - vers A sin s
    ///   vers(A + s) = vers A + vers s - vers A vers s + sin A sin s
    /// Every term is in [0, 1), and the sums are too; the arithmetic wraps, so the order is
    /// free.</summary>
    private static void rotate(int j, ref FixedThreeWords sn, ref FixedThreeWords vs)
    {
        FixedThreeWords sa = fixedLoad(TRIG_SIN, j), va = fixedLoad(TRIG_VERS, j);
        FixedThreeWords s = fixedAdd(fixedSubtract(sa, fixedMultiply(sa, vs)), fixedSubtract(sn, fixedMultiply(va, sn)),
                                     out _);
        FixedThreeWords v = fixedAdd(fixedSubtract(fixedAdd(va, vs, out _), fixedMultiply(va, vs)), fixedMultiply(sa, sn),
                                     out _);
        sn = s;
        vs = v;
    }

    /// <summary>m / 2^sh times 10^e10, m three words, rounded: sh at least 0 is made at least 192
    /// by three words below m. A negative sh (from a large tan or cot) leaves m / 2^sh a whole
    /// number, with no fraction bits to round by: fixedDecimal, which cannot take that shift, would
    /// decline it, below 10^34 as within any window of 0 and above it as more than 34 digits. It
    /// is declined here.</summary>
    private static bool roundWords(FixedThreeWords m, int sh, int e10, int window, bool neg, Round rounding,
                                   context? ctxnull, out d128 result)
    {
        result = default;
        if (sh < 0)
        {
            return false;
        }
        Span<ulong> w = stackalloc ulong[6] { 0, 0, 0, m.w0, m.w1, m.w2 };
        int top = (m.w2 != 0) ? 128 + bitLen_u64(m.w2) : (m.w1 != 0) ? 64 + bitLen_u64(m.w1) : bitLen_u64(m.w0);
        int guess = (int)Math.Floor((double)(top - sh - 1) * 0.30102999566398120);
        if (!fixedDecimal(w, 6, sh + 192, ref guess, window, out UInt128 z, out bool aboveHalf))
        {
            return false;
        }
        result = roundFixed(neg, z, aboveHalf, guess - 33 + e10, rounding, ctxnull);
        return true;
    }

    /// <summary>fn of pi g for the g that base2FloatTrigPi takes: for cos, at least
    /// 10^-18.</summary>
    internal static bool fixedPointTrigPi(TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding,
                                          context? ctxnull, out d128 result)
    {
        int sci = digitLen_u128((ulong)n, (ulong)(n >> 64)) - k; // g is below 10^sci
        if (sci <= -40) // the series' second term is below 10^-79 of the first
        {
            // not taken: see the caller
            if ((fn != TrigPiFunction.TRIG_PI_FUNCTION_SIN) && (fn != TrigPiFunction.TRIG_PI_FUNCTION_TAN))
            {
                result = default;
                return false;
            }
            // pi n / 2^a / 100, times 10^(2 - k), below 10^33 for fixedDecimal: sin a little below,
            // tan a little above
            Base2Float256 v = W.divPow10w(W.scale(W.mul(W.load(BASE2_FLOAT_PI, 2), W.of128(n)), -a), 2);
            return roundValue(v, 2 - k, 130, neg, rounding, ctxnull, out result);
        }
        Span<ulong> o = stackalloc ulong[7];
        int sh = wordsDecimal(o, n, -k) + a; // g = o / 2^sh, o at least 2^255
        return trigPiOfWords(fn, neg, o, 7, sh, 250, rounding, ctxnull, out result);
    }

    /// <summary>fn of pi g, g = o / 2^sh in (0, 1/4], o of no words (at most 10) and at least
    /// 2^255, its relative error below 2^-rel.</summary>
    private static bool trigPiOfWords(TrigPiFunction fn, bool neg, ReadOnlySpan<ulong> o, int no, int sh, int rel,
                                      Round rounding, context? ctxnull, out d128 result)
    {
        // sin pi g = sn / 2^(192 + zs), vers pi g = vs / 2^192
        FixedThreeWords sn, vs, p, q;
        int zs;
        int top = no - 1;
        while (o[top] == 0)
        {
            top--;
        }
        int bits = 64 * top + bitLen_u64(o[top]); // g in [2^(bits - 1 - sh), 2^(bits - sh))
        int zg = sh - bits;                       // g = G 2^-zg, G in [1/2, 1)
        if ((fn == TrigPiFunction.TRIG_PI_FUNCTION_COS) && (zg >= 61)) // 1 - (pi g)^2/2, below a tenth of a unit from 1
        {
            result = fixedNudge(neg, UInt128.One, 0, false, rounding, ctxnull);
            return true;
        }
        if (zg >= 13) // g below 2^-12: t = pi g = T 2^(2 - zg), T = (pi/4) G in [0.39, 0.79)
        {
            Span<ulong> gw = stackalloc ulong[3];
            wordsShiftRight(gw, 3, o, no, bits - 192); // G's 192 bits, low by below 1
            FixedThreeWords t = fixedMultiply(fixedLoad(TRIG_PI_OVER_4, 0), new FixedThreeWords(gw[0], gw[1], gw[2]));
            FixedThreeWords t2 = fixedShiftRight(fixedSquare(t), 2 * zg - 4); // t^2 = tt 2^(4 - 2 zg), 2 zg - 4 at least 22
            sinVersSeries(t2, out p, out q);
            sn = fixedSubtract(t, fixedMultiply(t, fixedMultiply(t2, p)));
            vs = fixedMultiply(t2, q);
            zs = zg - 2;
        }
        else
        {
            // g = j/1024 + h, h below 2^-10, and s = pi h below 2^-8.3
            Span<ulong> f = stackalloc ulong[4];
            wordsShiftRight(f, 4, o, no, sh - 256); // g's 256 fraction bits
            int j = (int)(f[3] >> 54);
            FixedThreeWords h = new FixedThreeWords(f[1], f[2], f[3] & ((1UL << 54) - 1));
            FixedThreeWords s = fixedMultiply(fixedLoad(TRIG_PI_OVER_4, 0), fixedShiftLeft2(h)), s2 = fixedSquare(s);
            sinVersSeries(s2, out p, out q);
            sn = fixedSubtract(s, fixedMultiply(s, fixedMultiply(s2, p)));
            vs = fixedMultiply(s2, q);
            rotate(j, ref sn, ref vs);
            zs = 0;
        }
        // Error. Table: g's 192 bits are low by below 1 last bit (2^-192), so s is by below 1 + pi/4
        // + 1; the series are low by below 4; the rotation adds 0.5 for each table value and below 1
        // for each product: sin and vers are within 16 last bits, 2^-188, and sin is at least
        // sin(pi 2^-12), above 2^-10.4: within 2^-177.6 of it. Series: T is within 3 of its last bits
        // and T at least 0.39, so sin is within 2^-188 of it, vers within 2^-190. cos = 1 - vers is
        // at least cos(pi/4), above 2^-0.6: within 2^-187.4 of it. The reciprocals are low by below 4
        // last bits of 1/2 and the products by 1: tan and cot are within 2^-177.4 of them.
        // Windows: R - 114, R being 177 or 187. An error of g below 2^-rel of it adds below 2^(1 - rel)
        // to each result (sin pi g, cos pi g, tan pi g and cot pi g change by at most 1.6 times as much
        // as g, relatively, for g in (0, 1/4]): the windows are at most rel - 116.
        int cap = rel - 116;
        if (cap < 20)
        {
            result = default;
            return false;
        }
        // 1 - vers; for a g below about 2^-96 vers is 0 in 192 bits, and 1 - 2^-192 stands for 1
        FixedThreeWords c = ((vs.w0 | vs.w1 | vs.w2) == 0) ? allOnes : fixedSubtract(zero, vs);
        switch (fn)
        {
            case TrigPiFunction.TRIG_PI_FUNCTION_SIN:
                return roundWords(sn, 192 + zs, 0, (cap < 62) ? cap : 62, neg, rounding, ctxnull, out result);
            case TrigPiFunction.TRIG_PI_FUNCTION_COS:
                return roundWords(c, 192, 0, (cap < 72) ? cap : 72, neg, rounding, ctxnull, out result);
            case TrigPiFunction.TRIG_PI_FUNCTION_TAN: // sin / cos = 2 sin (1/(2 cos))
                return roundWords(fixedMultiply(sn, halfReciprocal(c)), 191 + zs, 0, (cap < 62) ? cap : 62, neg,
                                  rounding, ctxnull, out result);
            default: // cos / sin, sin normalized to [1/2, 1) by z
            {
                int z = 64 - bitLen_u64(sn.w2);
                return roundWords(fixedMultiply(c, halfReciprocal(fixedShiftLeft(sn, z))), 191 - z - zs, 0,
                                  (cap < 62) ? cap : 62, neg, rounding, ctxnull, out result);
            }
        }
    }

    /// <summary>c mod 10^k, and whether c / 10^k, rounded down, is odd: k from 1 to 34, c below
    /// 10^34.</summary>
    internal static UInt128 fixedFractionOfTen(UInt128 c, int k, out bool odd)
    {
        ulong t = p10lo((k < 19) ? k : 19);
        UInt128 q = unsignedDividePow10(c, (k < 19) ? k : 19, out ulong r);
        if (k <= 19)
        {
            odd = ((ulong)q & 1) != 0;
            return r;
        }
        ulong q2 = udiv128_pow10(0, (ulong)q, k - 19, out ulong r2); // q is below 10^15
        odd = (q2 & 1) != 0;
        return (UInt128)r2 * t + r;
    }

    // Ten-word numbers, least significant word first.

    private static void tenWordsShiftLeft1(Span<ulong> r, ReadOnlySpan<ulong> a)
    {
        for (int i = 9; i > 0; i--)
        {
            r[i] = (a[i] << 1) | (a[i - 1] >> 63);
        }
        r[0] = a[0] << 1;
    }

    private static bool tenWordsLess(ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b)
    {
        for (int i = 9; i >= 0; i--)
        {
            if (a[i] != b[i])
            {
                return a[i] < b[i];
            }
        }
        return false;
    }

    private static void tenWordsSubtract(Span<ulong> r, ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b)
    {
        ulong borrow = 0;
        for (int i = 0; i < 10; i++)
        {
            r[i] = sub64(a[i], b[i], borrow, out borrow);
        }
    }

    /// <summary>fn of pi g for g = G / (2^(512 + a) 10^k), G of ten words, whose error is below
    /// 2^(128 + a) of its last places: G scaled by 10^-k as wordsDecimal does
    /// (FixedPointExpLog.cs), its relative error then 2^-250 more.</summary>
    private static bool trigPiOfFraction(TrigPiFunction fn, bool neg, ReadOnlySpan<ulong> g, int a, int k,
                                         Round rounding, context? ctxnull, out d128 result)
    {
        int top = 9;
        while ((top >= 0) && (g[top] == 0))
        {
            top--;
        }
        if (top < 0)
        {
            result = default;
            return false;
        }
        int bits = 64 * top + bitLen_u64(g[top]);
        if (bits < 256) // too near a multiple of pi/2 for 192 bits
        {
            result = default;
            return false;
        }
        int rel = bits - 1 - 128 - a;
        if (rel > 250)
        {
            rel = 250;
        }
        Span<ulong> a4 = stackalloc ulong[4];
        wordsShiftRight(a4, 4, g, 10, bits - 256); // the top 256 bits, low by below 2^-255 of them
        if (k == 0)
        {
            return trigPiOfWords(fn, neg, a4, 4, 768 + a - bits, rel, rounding, ctxnull, out result);
        }
        int j = (15 + k) >> 4;
        Span<ulong> m = stackalloc ulong[1] { p10lo(16 * j - k) };
        Span<ulong> t5 = stackalloc ulong[5];
        Span<ulong> o = stackalloc ulong[9];
        wordsMultiply(t5, a4, 4, m, 1);
        wordsMultiply(o, t5, 5, FIXED_P10.Slice(FIXED_P10_ROW_WORDS * j, FIXED_P10_ROW_WORDS), 4);
        return trigPiOfWords(fn, neg, o, 9, FIXED_P10_SHIFT[j] + 768 + a - bits, rel, rounding, ctxnull, out result);
    }

    /// <summary>sin, cos or tan of x = (-1)^xneg c 10^q, |x| at least 10^-20 and, for q above 0, c
    /// 10^q below 2^128: |x| / pi with 512 bits of 1/pi, its integer part split off exactly and its
    /// fraction folded as fixedPointTrigPi's caller does, then the same kernels. The bits a
    /// fraction loses near a multiple of pi/2 narrow the rounding window, so that a result it
    /// cannot decide goes to the base-2 float kernel (base2FloatTrig).</summary>
    internal static bool fixedPointTrig(TrigFunction fn, bool xneg, UInt128 c, int q, Round rounding, context? ctxnull,
                                        out d128 result)
    {
        // |x| / pi = c 10^q / pi = y / (2^512 10^k): y low by below X 2^-512 of a unit, below 2^128 last
        // places.
        UInt128 x = c;
        for (int i = q; i > 0; i -= 19)
        {
            ulong t = p10lo((i < 19) ? i : 19);
            x = (UInt128)(ulong)x * t + new UInt128((ulong)(x >> 64) * t, 0);
        }
        int k = (q < 0) ? -q : 0;
        Span<ulong> y = stackalloc ulong[10];
        Span<ulong> xw = stackalloc ulong[2] { (ulong)x, (ulong)(x >> 64) };
        wordsMultiply(y, TRIG_INV_PI, 8, xw, 2);
        if (k > 34) // |x| below 1/10: g = |x| / pi
        {
            TrigPiFunction kn0 = (fn == TrigFunction.TRIG_FUNCTION_SIN) ? TrigPiFunction.TRIG_PI_FUNCTION_SIN
                                 : (fn == TrigFunction.TRIG_FUNCTION_COS) ? TrigPiFunction.TRIG_PI_FUNCTION_COS
                                 : TrigPiFunction.TRIG_PI_FUNCTION_TAN;
            return trigPiOfFraction(kn0, (fn == TrigFunction.TRIG_FUNCTION_COS) ? false : xneg, y, 0, k, rounding,
                                    ctxnull, out result);
        }
        // |x| / pi = m + N / D, D = 10^k 2^512, m odd or even: the integer part of y, below 2^112,
        // split exactly by 10^k
        bool odd;
        UInt128 yi = new UInt128(y[9], y[8]), ri = UInt128.Zero;
        if (k == 0)
        {
            odd = (y[8] & 1) != 0;
        }
        else
        {
            ri = fixedFractionOfTen(yi, k, out odd);
        }
        UInt128 ten = fixedTen(k);
        Span<ulong> n = stackalloc ulong[10] { y[0], y[1], y[2], y[3], y[4], y[5], y[6], y[7], (ulong)ri, (ulong)(ri >> 64) };
        Span<ulong> d = stackalloc ulong[10] { 0, 0, 0, 0, 0, 0, 0, 0, (ulong)ten, (ulong)(ten >> 64) };
        Span<ulong> n2 = stackalloc ulong[10];
        Span<ulong> n4 = stackalloc ulong[10];
        Span<ulong> g = stackalloc ulong[10];
        // sin pi (m + f) = (-1)^m sin pi f, cos likewise; tan has the period 1
        bool neg = (fn == TrigFunction.TRIG_FUNCTION_SIN) ? (xneg != odd)
                   : (fn == TrigFunction.TRIG_FUNCTION_COS) ? odd : xneg;
        tenWordsShiftLeft1(n2, n);
        if (tenWordsLess(d, n2)) // f above 1/2: sin pi (1 - f) = sin pi f, cos and tan change sign
        {
            tenWordsSubtract(n, d, n);
            tenWordsShiftLeft1(n2, n);
            if (fn != TrigFunction.TRIG_FUNCTION_SIN)
            {
                neg = !neg;
            }
        }
        tenWordsShiftLeft1(n4, n2);
        bool near = !tenWordsLess(d, n4); // f at most 1/4
        TrigPiFunction kn;
        switch (fn)
        {
            case TrigFunction.TRIG_FUNCTION_SIN:
                kn = near ? TrigPiFunction.TRIG_PI_FUNCTION_SIN : TrigPiFunction.TRIG_PI_FUNCTION_COS;
                break;
            case TrigFunction.TRIG_FUNCTION_COS:
                kn = near ? TrigPiFunction.TRIG_PI_FUNCTION_COS : TrigPiFunction.TRIG_PI_FUNCTION_SIN;
                break;
            default:
                kn = near ? TrigPiFunction.TRIG_PI_FUNCTION_TAN : TrigPiFunction.TRIG_PI_FUNCTION_COT;
                break;
        }
        if (near)
        {
            return trigPiOfFraction(kn, neg, n, 0, k, rounding, ctxnull, out result);
        }
        tenWordsSubtract(g, d, n2); // 1/2 - f, times 2
        return trigPiOfFraction(kn, neg, g, 1, k, rounding, ctxnull, out result);
    }

    /// <summary>The same for |x| from 10^-20 to below 10^-3, in a 4-word binary floating point and
    /// a window of 130 bits, for the short x whose series' first terms are exact in 34 digits and so
    /// leave the result too near a rounding boundary for fixedPointTrig.</summary>
    internal static bool fixedPointTrigNearZero(TrigFunction fn, bool xneg, UInt128 c, int q, Round rounding,
                                                context? ctxnull, out d128 result)
    {
        // The series in x itself, each 4-word step within 2^-252 of it: R above 244, so the window
        // can be 130, as for the hyperbolic functions near 0. It must be that wide for a short x,
        // whose first terms can be exact in 34 digits: cos 1E-15 = 1 - 5E-31 + 4.2E-62.
        Base2Float256 x = W.pow10(W.of128(c), q), x2 = W.sqr(x), v;
        switch (fn)
        {
            case TrigFunction.TRIG_FUNCTION_SIN:
                v = W.mul(x, sinOverT(x2));
                break;
            case TrigFunction.TRIG_FUNCTION_COS:
                v = cosSeries(x2);
                break;
            default:
                v = W.div(W.mul(x, sinOverT(x2)), cosSeries(x2));
                break;
        }
        return roundValue(v, 0, 130, (fn == TrigFunction.TRIG_FUNCTION_COS) ? false : xneg, rounding, ctxnull,
                          out result);
    }

    // ---- The inverse functions: the angle of a point (x, y), from atan((2j + 1)/128) and one division.

    // The terms of the arctangent series: for r below 2^-6.9 (the table's steps), 14 leave out below
    // r^31/31 < 2^-216 of r; for t below 2^-11 (the small arguments), 9 leave out below t^20 < 2^-220.
    private const int ATAN_TABLE_TERMS = 14;
    private const int ATAN_SMALL_TERMS = 9;

    /// <summary>atan r = r - r r^2 (1/3 - r^2/5 + ...), from r and r^2, low by below 4 last
    /// bits.</summary>
    private static FixedThreeWords atanSeries(FixedThreeWords r, FixedThreeWords r2, int terms)
    {
        FixedThreeWords p = fixedLoad(TRIG_ODD_INV, terms);
        for (int k = terms - 1; k >= 1; k--)
        {
            p = fixedSubtract(fixedLoad(TRIG_ODD_INV, k), fixedMultiply(r2, p));
        }
        return fixedSubtract(r, fixedMultiply(r, fixedMultiply(r2, p)));
    }

    /// <summary>c 10^q, c nonzero and q from -80 to 76, as m 2^(e - 192), m's top bit set: within
    /// 2^-189 of it.</summary>
    private static void decimalToBinary(UInt128 c, int q, out FixedThreeWords m, out int e)
    {
        Span<ulong> mw = stackalloc ulong[3];
        if (q < 0) // c 10^q = p / 2^sh, p at least 2^255 (c at least 1, 10^q's words normalized)
        {
            Span<ulong> p = stackalloc ulong[7];
            int sh = wordsDecimal(p, c, q), ptop = 6;
            while (p[ptop] == 0)
            {
                ptop--;
            }
            int pbits = 64 * ptop + bitLen_u64(p[ptop]);
            wordsShiftRight(mw, 3, p, 7, pbits - 192);
            m = new FixedThreeWords(mw[0], mw[1], mw[2]);
            e = pbits - sh;
            return;
        }
        if ((q == 0) && (c == UInt128.One)) // 1, as atan's x
        {
            m = new FixedThreeWords(0, 0, 1UL << 63);
            e = 1;
            return;
        }
        Span<ulong> w = stackalloc ulong[9]; // the value is w / 2^192: three zero words, then c 10^q
        w.Clear();
        UInt128 t = fixedTen((q < 38) ? q : 38);
        Span<ulong> cw = stackalloc ulong[2] { (ulong)c, (ulong)(c >> 64) };
        Span<ulong> tw = stackalloc ulong[2] { (ulong)t, (ulong)(t >> 64) };
        wordsMultiply(w.Slice(3), cw, 2, tw, 2);
        if (q > 38)
        {
            Span<ulong> u = stackalloc ulong[4] { w[3], w[4], w[5], w[6] };
            t = fixedTen(q - 38);
            tw[0] = (ulong)t;
            tw[1] = (ulong)(t >> 64);
            wordsMultiply(w.Slice(3), u, 4, tw, 2);
        }
        int top = 8;
        while (w[top] == 0)
        {
            top--;
        }
        int bits = 64 * top + bitLen_u64(w[top]);
        wordsShiftRight(mw, 3, w, 9, bits - 192);
        m = new FixedThreeWords(mw[0], mw[1], mw[2]);
        e = bits - 192;
    }

    /// <summary>atan(y/x) for y/x from 2^-12 to 1 (and a little beyond, from a rounded y or x), x in
    /// [1/4, 1/2) and y at most x, in 192 fraction bits: j from the doubles of y/x, c = (2j + 1)/128
    /// and atan(y/x) = atan c + atan r, r = (y - c x)/(x + c y), |r| at most 1/128 and a
    /// little.</summary>
    private static FixedThreeWords atanOfTable(FixedThreeWords y, FixedThreeWords x)
    {
        double t = ((double)y.w2 + (double)y.w1 * TWO_TO_THE_MINUS_64) /
                   ((double)x.w2 + (double)x.w1 * TWO_TO_THE_MINUS_64);
        uint j = (uint)(t * 64);
        if (j > 63)
        {
            j = 63;
        }
        FixedThreeWords c = new FixedThreeWords(0, 0, (ulong)(2 * j + 1) << 57);
        FixedThreeWords num = fixedSubtract(y, fixedMultiply(c, x));
        bool below = (num.w2 >> 63) != 0; // y/x below c
        if (below)
        {
            num = fixedSubtract(zero, num);
        }
        FixedThreeWords den = fixedAdd(x, fixedMultiply(c, y), out _); // in [1/4, 1)
        int s = 1;
        if ((den.w2 >> 63) == 0)
        {
            den = fixedShiftLeft1(den);
            s = 2;
        }
        FixedThreeWords r = fixedShiftLeft(fixedMultiply(num, halfReciprocal(den)), s);
        FixedThreeWords a = atanSeries(r, fixedSquare(r), ATAN_TABLE_TERMS);
        return below ? fixedSubtract(fixedLoad(TRIG_ATAN_MID, (int)j), a)
                     : fixedAdd(fixedLoad(TRIG_ATAN_MID, (int)j), a, out _);
    }

    /// <summary>The angle of the point (x, y) or, if left, (-x, y), x = xm 2^(ex - 192) and y = ym
    /// 2^(ey - 192) above 0, xm and ym with their top bits set, each within 2^-186 of it; in
    /// radians, or divided by pi if pi; times 10^e10, with the sign neg, rounded.</summary>
    private static bool angleRound(bool pi, bool neg, bool left, FixedThreeWords ym, int ey, FixedThreeWords xm, int ex,
                                   int e10, Round rounding, context? ctxnull, out d128 result)
    {
        bool swap = (ey > ex) ||
                    ((ey == ex) && ((ym.w2 > xm.w2) ||
                                    ((ym.w2 == xm.w2) && ((ym.w1 > xm.w1) || ((ym.w1 == xm.w1) && (ym.w0 > xm.w0))))));
        if (swap) // the angle is pi/2 less atan(x/y)
        {
            (ym, xm) = (xm, ym);
            (ey, ex) = (ex, ey);
        }
        int d = ey - ex, zt; // y/x below 2^(d + 1)
        FixedThreeWords phi; // atan(y/x) = phi 2^-(192 + zt)
        if (d <= -12)        // below 2^-11: the series alone, on y/x normalized
        {
            FixedThreeWords t = fixedMultiply(ym, halfReciprocal(xm)); // ym / (2 xm) in (1/4, 1)
            int s = ((t.w2 >> 63) != 0) ? 0 : 1;
            t = fixedShiftLeft(t, s);
            zt = s - d - 1; // y/x = t 2^-zt, zt at least 11
            phi = atanSeries(t, fixedShiftRight(fixedSquare(t), 2 * zt), ATAN_SMALL_TERMS);
        }
        else
        {
            phi = atanOfTable(fixedShiftRight(ym, 1 - d), fixedShiftRight(xm, 1));
            zt = 0;
        }
        FixedThreeWords v;
        int sh;
        if (!swap && !left)
        {
            v = phi;
            sh = 192 + zt;
        }
        else // 190 fraction bits: TRIG_PI_OVER_4 is pi in them
        {
            FixedThreeWords pi190 = fixedLoad(TRIG_PI_OVER_4, 0), p = fixedShiftRight(phi, zt + 2);
            v = swap ? fixedSubtract(fixedShiftRight(pi190, 1), p) : p;
            if (left)
            {
                v = fixedSubtract(pi190, v);
            }
            sh = 190;
        }
        if (pi)
        {
            v = fixedMultiply(v, fixedLoad(TRIG_INV_PI.Slice(5), 0)); // 1/pi in 192 bits, low by below 1
        }
        // Error. y/x is within 2^-185 of it (each part within 2^-186), and atan changes relatively less
        // than its argument; the series and the reductions add below 8 last bits of 2^-192 and of the
        // table value, and phi is at least atan 2^-12 on the table: phi is within 2^-172.9 of it. After
        // a subtraction from pi/2 or pi, at least pi/4, below 2^-185; the product by 1/pi adds 2^-189:
        // R is at least 172, and the window, R - 114, 56 leaves a margin.
        return roundWords(v, sh, e10, 56, neg, rounding, ctxnull, out result);
    }

    /// <summary>The angle of the point (xc, yc 10^q) or, if left, (-xc, yc 10^q), yc and xc
    /// nonzero, in radians or, if pi, in half-revolutions, times 10^e10, with the sign neg. q from
    /// -73 to 73.</summary>
    internal static bool fixedPointAngle(bool pi, bool neg, bool left, UInt128 yc, UInt128 xc, int q, int e10,
                                         Round rounding, context? ctxnull, out d128 result)
    {
        decimalToBinary(yc, q, out FixedThreeWords ym, out int ey);
        decimalToBinary(xc, 0, out FixedThreeWords xm, out int ex);
        return angleRound(pi, neg, left, ym, ey, xm, ex, e10, rounding, ctxnull, out result);
    }

    /// <summary>1/(2 sqrt v) for v in [1/4, 1), in (1/2, 1]: two Newton steps from a double, 53 -&gt;
    /// 106 -&gt; 212 bits, s += 2 s (1/4 - v s^2). Within 4 last bits.</summary>
    private static FixedThreeWords halfRootReciprocal(FixedThreeWords v)
    {
        double y = 0.5 / Math.Sqrt((double)v.w2 * TWO_TO_THE_MINUS_64 + (double)v.w1 * TWO_TO_THE_MINUS_128);
        FixedThreeWords s = new FixedThreeWords(0, 0, (y >= 1) ? ulong.MaxValue : (ulong)(y * TWO_TO_THE_64));
        FixedThreeWords quarter = new FixedThreeWords(0, 0, 1UL << 62);
        for (int i = 0; i < 2; i++)
        {
            FixedThreeWords e = fixedSubtract(fixedMultiply(v, fixedSquare(s)), quarter); // v s^2 - 1/4, small
            if ((e.w2 >> 63) != 0)
            {
                s = fixedAdd(s, fixedShiftLeft1(fixedMultiply(s, fixedSubtract(zero, e))), out _);
            }
            else
            {
                s = fixedSubtract(s, fixedShiftLeft1(fixedMultiply(s, e)));
            }
        }
        return s;
    }

    /// <summary>asin (or acos, if acos) of a = (-1)^neg c 10^q, |a| from 10^-74 to below 1, in
    /// radians or, if pi, in half-revolutions.</summary>
    internal static bool fixedPointArcSinCos(bool acos, bool pi, bool neg, UInt128 c, int q, Round rounding,
                                             context? ctxnull, out d128 result)
    {
        decimalToBinary(c, q, out FixedThreeWords am, out int ea);
        // 1 - a^2 = vm 2^(ev - 192)
        FixedThreeWords vm;
        int ev;
        if (q + digitLen_u128((ulong)c, (ulong)(c >> 64)) == 0) // a from 1/10 to 1: (1 - a)(1 + a), 1 - a exact
        {
            UInt128 one = fixedTen(-q);
            decimalToBinary(one - c, q, out FixedThreeWords um, out int eu);
            decimalToBinary(one + c, q, out FixedThreeWords wm, out int ew);
            vm = fixedMultiply(um, wm);
            ev = eu + ew;
            if ((vm.w2 >> 63) == 0)
            {
                vm = fixedShiftLeft1(vm);
                ev--;
            }
        }
        else // a below 1/10, a^2 below 1/100; for an a below about 2^-96, a^2 is 0 in 192 bits, and
             // 1 - 2^-192 stands for 1
        {
            FixedThreeWords a2 = fixedShiftRight(fixedSquare(am), -2 * ea);
            vm = ((a2.w0 | a2.w1 | a2.w2) == 0) ? allOnes : fixedSubtract(zero, a2);
            ev = 0;
        }
        // its root, rm 2^(er - 192): v in [1/4, 1) times 2^(an even power)
        if ((ev & 1) != 0)
        {
            vm = fixedShiftRight(vm, 1);
            ev++;
        }
        FixedThreeWords rm = fixedShiftLeft1(fixedMultiply(vm, halfRootReciprocal(vm))); // 2 v / (2 sqrt v), in [1/2, 1)
        int er = ev / 2;
        if ((rm.w2 >> 63) == 0) // only for a v of 1/4 less its last bits
        {
            rm = fixedShiftLeft1(rm);
            er--;
        }
        // asin a = atan2(a, root), acos a = atan2(root, a)
        if (acos)
        {
            return angleRound(pi, false, neg, rm, er, am, ea, 0, rounding, ctxnull, out result);
        }
        return angleRound(pi, neg, false, am, ea, rm, er, 0, rounding, ctxnull, out result);
    }

    /// <summary>asin (if asin) or atan of t = (yc / xc) 10^q, |t| from 10^-41 to below 10^-3, with
    /// the sign neg, in a 4-word binary floating point and a window of 130 bits, for the short t
    /// that leave the result too near a rounding boundary for fixedPointAngle and
    /// fixedPointArcSinCos.</summary>
    internal static bool fixedPointArcNearZero(bool asin, bool neg, UInt128 yc, UInt128 xc, int q, Round rounding,
                                               context? ctxnull, out d128 result)
    {
        // As fixedPointTrigNearZero: the series in t = y/x itself, for a short t whose first terms can
        // be exact in 34 digits (asin 6E-16 = 6E-16 + 3.6E-47 + ...). t below 10^-3: 13 terms leave out
        // below t^28 < 2^-279 of it; each 4-word step is within 2^-252, so R is above 244 and the window
        // 130.
        Base2Float256 t = W.div(W.pow10(W.of128(yc), q), W.of128(xc)), t2 = W.sqr(t), one = W.of(1), s;
        if (asin) // asin t = t (1 + t^2/6 (1 + 9 t^2/20 (1 + ...))), the ratios (2k - 1)^2 / (2k (2k + 1))
        {
            s = one;
            for (ulong k = 13; k >= 1; k--)
            {
                s = W.add(one, W.divw(W.mulw(W.mul(t2, s), (2 * k - 1) * (2 * k - 1)), (2 * k) * (2 * k + 1)));
            }
        }
        else // atan t = t (1 - t^2/3 + t^4/5 - ...)
        {
            s = W.divw(one, 27);
            for (ulong k = 12;; k--)
            {
                s = W.sub(W.divw(one, 2 * k + 1), W.mul(t2, s));
                if (k == 0)
                {
                    break;
                }
            }
        }
        return roundValue(W.mul(t, s), 0, 130, neg, rounding, ctxnull, out result);
    }
}

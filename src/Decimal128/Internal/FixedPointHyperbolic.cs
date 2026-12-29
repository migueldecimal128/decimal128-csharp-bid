// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// sinh, cosh and tanh on the fixed-point e^x of FixedPointExpLog.cs (expCore), asinh, acosh and
// atanh on its ln(1 + v) (lnCore), with short series near 0 and a 4-word binary floating point
// (Base2FloatArithmetic.cs) between them. Like FixedPointElementary.cs's functions, each
// returns true with the correctly rounded result and its flags in ctxnull when its error bound
// decides the rounding, and false, with no result and no flags, when it does not; the caller then
// takes the base-2 float kernel (Base2FloatKernel.cs).
//
// Ported from decimal128-c (core/src/FixedPointHyperbolic.c and
// core/include/FixedPointHyperbolic.h).
//
// Error bounds. A value v with a relative error below 2^-R, rounded to 34 digits (v below 10^34
// units, 10^34 < 2^113), is off by less than 2^(113 - R) of a unit: fixedDecimal's window is R -
// 114. expCore's e^|x| = y 10^k has y in [1, 10) and an error below 6 of its 188 fraction bits, a
// relative error below 2^-185.4; the 4-word arithmetic adds a few in 2^-250 at each step. lnCore's
// s = ln v has an absolute error below 6 of its 192 fraction bits, 2^-189.4, all told.
//
// In C#: C's unsigned __int128 is UInt128; the C's word buffers are stackalloc'd spans, and its
// out-pointers are out parameters, as in FixedPointElementary.cs. W is the C's 256-bit W(name)
// and Base2Float256 its Base2Float.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.FixedPointElementary;
using W = Decimal128.Internal.Base2FloatArithmetic<Decimal128.Internal.WideWords4>;
using Base2Float256 = Decimal128.Internal.Base2Float<Decimal128.Internal.WideWords4>;

namespace Decimal128.Internal;

internal static class FixedPointHyperbolic
{
    /// <summary>|x| = c 10^q as a 4-word number, from c times or divided by 19 digits at a
    /// time: |q| at most 76.</summary>
    private static Base2Float256 decimalValue(UInt128 c, int q)
    {
        return W.pow10(W.of128(c), q);
    }

    /// <summary>y 10^k from expCore: y has 188 fraction bits.</summary>
    private static Base2Float256 expValue(Fixed192 y, int k)
    {
        Span<ulong> w = stackalloc ulong[5] { 0, 0, y.w0, y.w1, y.w2 };
        return W.pow10(W.norm(w, 5, 4, false), k);
    }

    /// <summary>v, at least 10^-42 and below 2^128, rounded, its error being below 2^-window of
    /// a unit.</summary>
    private static bool roundValue(out d128 result, Base2Float256 v, int window, bool neg, Round rounding,
                                   context? ctxnull)
    {
        result = default;
        if (window < 20)
        {
            return false;
        }
        Span<ulong> vw = W.words(ref v);
        Span<ulong> m = stackalloc ulong[5] { 0, vw[0], vw[1], vw[2], vw[3] }; // v = m / 2^(320 - v.e)
        int guess = (int)Math.Floor(((double)v.e - 1) * 0.30102999566398120);
        if (!fixedDecimal(out UInt128 z, out bool aboveHalf, m, 5, 320 - v.e, ref guess, window))
        {
            return false;
        }
        result = roundFixed(neg, z, aboveHalf, guess - 33, rounding, ctxnull);
        return true;
    }

    /// <summary>s = ln v, for v at least 1: 192 fraction bits and a whole word.</summary>
    private static void lnOfValue(Span<ulong> s, Base2Float256 v)
    {
        // v = 2^(e - 1) (1 + f), f being the 192 bits after the first
        Span<ulong> vw = W.words(ref v);
        Span<ulong> f = stackalloc ulong[3]
        {
            (vw[1] << 1) | (vw[0] >> 63), (vw[2] << 1) | (vw[1] >> 63), (vw[3] << 1) | (vw[2] >> 63)
        };
        s.Slice(0, 4).Clear();
        addMultiple(s, FIXED_LN2, 0, v.e - 1);
        lnCore(f, s);
    }

    /// <summary>s = ln 2|x| for |x| = c 10^q at least 10^30, which is asinh |x| and acosh |x|
    /// but for 1/(4x^2), below 2^-199.</summary>
    private static void lnOfTwice(Span<ulong> s, UInt128 c, int q)
    {
        ulong hi = (ulong)(c >> 64);
        int e = ((hi != 0) ? 64 + bitLen_u64(hi) : bitLen_u64((ulong)c)) - 1;
        UInt128 cf = (e == 0) ? UInt128.Zero : c << (128 - e); // c = 2^e (1 + v)
        Span<ulong> v = stackalloc ulong[3] { 0, (ulong)cf, (ulong)(cf >> 64) };
        s.Slice(0, 4).Clear();
        addMultiple(s, FIXED_LN10, 2, q);
        addMultiple(s, FIXED_LN2, 0, e + 1);
        lnCore(v, s);
    }

    /// <summary>s, a logarithm with an absolute error below 2^-189.4 and at least 2^-190, or,
    /// when halve, half of it, rounded.</summary>
    private static bool roundLog(out d128 result, Span<ulong> s, bool halve, bool neg, Round rounding,
                                 context? ctxnull)
    {
        result = default;
        int top = 3;
        while ((top > 0) && (s[top] == 0))
        {
            top--;
        }
        int b = 64 * top + bitLen_u64(s[top]); // s is in [2^(b - 193), 2^(b - 192)): R = b - 4
        if (halve)
        {
            for (int i = 0; i < 3; i++)
            {
                s[i] = (s[i] >> 1) | (s[i + 1] << 63);
            }
            s[3] >>= 1;
            b--;
        }
        int window = b - 118;
        if (window < 20)
        {
            return false;
        }
        if (window > 100)
        {
            window = 100;
        }
        int guess = (int)Math.Floor((double)(b - 193) * 0.30102999566398120);
        if (!fixedDecimal(out UInt128 z, out bool aboveHalf, s, 4, 192, ref guess, window))
        {
            return false;
        }
        result = roundFixed(neg, z, aboveHalf, guess - 33, rounding, ctxnull);
        return true;
    }

    /// <summary>The odd series near 0, for |x| below 2^-16: seven terms leave out less than
    /// 2^-224 of it. sinh x / x = 1 + x^2/3! + x^4/5! + ...</summary>
    private static Base2Float256 sinhOverX(Base2Float256 x2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 7; n >= 1; n--)
        {
            s = W.add(one, W.divw(W.mul(x2, s), (2 * n) * (2 * n + 1)));
        }
        return s;
    }

    /// <summary>cosh x = 1 + x^2/2! + x^4/4! + ...</summary>
    private static Base2Float256 coshSeries(Base2Float256 x2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 7; n >= 1; n--)
        {
            s = W.add(one, W.divw(W.mul(x2, s), (2 * n - 1) * (2 * n)));
        }
        return s;
    }

    /// <summary>asinh x / x = 1 - x^2/6 + 3x^4/40 - ..., the ratio of the terms being -x^2 (2n -
    /// 1)^2 / (2n (2n + 1))</summary>
    private static Base2Float256 asinhOverX(Base2Float256 x2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 7; n >= 1; n--)
        {
            s = W.sub(one, W.divw(W.mulw(W.mul(x2, s), (2 * n - 1) * (2 * n - 1)), (2 * n) * (2 * n + 1)));
        }
        return s;
    }

    /// <summary>atanh x / x = 1 + x^2/3 + x^4/5 + ..., the ratio of the terms being x^2 (2n - 1)
    /// / (2n + 1)</summary>
    private static Base2Float256 atanhOverX(Base2Float256 x2)
    {
        Base2Float256 one = W.of(1), s = one;
        for (ulong n = 7; n >= 1; n--)
        {
            s = W.add(one, W.divw(W.mulw(W.mul(x2, s), 2 * n - 1), 2 * n + 1));
        }
        return s;
    }

    /// <summary>The series near 0. Each 4-word step is low by less than 2^-255 of its value,
    /// and the series leave out less than 2^-224: R is above 244, so the window can be 130. It
    /// must be that wide for a short x, whose first terms can be exact in 34 digits: cosh 4E-16 =
    /// 1 + 8E-32 + 6.7E-64.</summary>
    private static bool nearZero(out d128 result, HyperbolicFunction fn, bool neg, Base2Float256 x, Round rounding,
                                 context? ctxnull)
    {
        Base2Float256 x2 = W.sqr(x), v;
        switch (fn)
        {
            case HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH:
                v = W.mul(x, sinhOverX(x2));
                break;
            case HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH:
                v = coshSeries(x2);
                break;
            case HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH:
                v = W.div(W.mul(x, sinhOverX(x2)), coshSeries(x2));
                break;
            case HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH:
                v = W.mul(x, asinhOverX(x2));
                break;
            default:
                v = W.mul(x, atanhOverX(x2)); // atanh
                break;
        }
        return roundValue(out result, v, 130, neg, rounding, ctxnull);
    }

    /// <summary>sinh, cosh and tanh</summary>
    private static bool expBased(out d128 result, HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding,
                                 context? ctxnull)
    {
        result = default;
        Span<ulong> o = stackalloc ulong[5];
        ofDecimal_fixed64_256(o, c, q); // |x|, below 10^5 here, and at least 10^-20
        if ((o[4] == 0) && ((o[3] >> 48) == 0)) // below 2^-16
        {
            return nearZero(out result, fn, neg, decimalValue(c, q), rounding, ctxnull);
        }
        if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH)
        {
            if (o[4] >= 40) // 1 - 2e^-2|x| (1 - ...), and 2e^-80 is below half a unit below 1
            {
                result = fixedNudge(neg, UInt128.One, 0, false, rounding, ctxnull);
                return true;
            }
            // tanh |x| = 1 - 2 / (e^2|x| + 1). With t its value, the error is below 2^-185.3 (1 -
            // t): R = 184.3 + t.e.
            for (int i = 4; i > 0; i--)
            {
                o[i] = (o[i] << 1) | (o[i - 1] >> 63);
            }
            o[0] <<= 1;
            if (!expCore(out Fixed192 y, out long k, o, false))
            {
                return false;
            }
            Base2Float256 one = W.of(1), t = W.sub(one, W.scale(W.inv(W.add(expValue(y, (int)k), one)), 1));
            return roundValue(out result, t, 69 + t.e, neg, rounding, ctxnull);
        }
        if (o[4] >= 70) // e^|x| / 2 = e^(|x| - ln 2): e^-|x| is below 2^-89 of a unit, and expFixed's error 2^-75
        {
            if (o[4] >= 14200) // e^14200 / 2 is above 10^6166
            {
                result = finalizeOverflow_ctxnull(neg, rounding, ctxnull);
                return true;
            }
            ulong b = 0;
            for (int i = 0; i < 4; i++)
            {
                o[i] = sub64(out b, o[i], FIXED_LN2[i], b);
            }
            o[4] -= b;
            if (!expFixed(out UInt128 z, out bool aboveHalf, out int e10, o, false, 0, false, 74))
            {
                return false;
            }
            result = roundFixed(neg, z, aboveHalf, e10, rounding, ctxnull);
            return true;
        }
        // (e^|x| -+ e^-|x|) / 2. The error of each is below 2^-185.4 of it: for the difference d
        // and the sum s, below 2^-185.4 s, so R = 184.4 - (s.e - d.e).
        Span<ulong> o2 = stackalloc ulong[5] { o[0], o[1], o[2], o[3], o[4] };
        if (!expCore(out Fixed192 y1, out long k1, o, false) || !expCore(out Fixed192 y2, out long k2, o2, true))
        {
            return false;
        }
        Base2Float256 e1 = expValue(y1, (int)k1), e2 = expValue(y2, (int)k2), sum = W.add(e1, e2);
        if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
        {
            return roundValue(out result, W.scale(sum, -1), 69, false, rounding, ctxnull);
        }
        Base2Float256 d = W.sub(e1, e2);
        return roundValue(out result, W.scale(d, -1), 69 - (sum.e - d.e), neg, rounding, ctxnull);
    }

    /// <summary>asinh, acosh and atanh</summary>
    private static bool lnBased(out d128 result, HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding,
                                context? ctxnull)
    {
        int sci = q + digitLen_u128((ulong)c, (ulong)(c >> 64)) - 1;
        Span<ulong> s = stackalloc ulong[4];
        if (sci >= 30) // asinh or acosh: ln 2|x|
        {
            lnOfTwice(s, c, q);
            return roundLog(out result, s, false, neg, rounding, ctxnull);
        }
        Base2Float256 x = decimalValue(c, q), one = W.of(1);
        if ((fn != HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH) && (x.e <= -16)) // below 2^-16
        {
            return nearZero(out result, fn, neg, x, rounding, ctxnull);
        }
        if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH)
        {
            lnOfValue(s, W.add(x, W.sqrt(W.add(W.sqr(x), one)))); // ln(|x| + sqrt(x^2 + 1))
            return roundLog(out result, s, false, neg, rounding, ctxnull);
        }
        // |x - 1|, exactly when q is from -34 to 0
        Base2Float256 less = ((q <= 0) && (q >= -34))
                      ? decimalValue((c < powerOfTen128(-q)) ? powerOfTen128(-q) - c : c - powerOfTen128(-q), q)
                      : W.sub(x, one);
        less.neg = false;
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH) && (less.e <= -16)) // d = x - 1 below 2^-16: 2 asinh sqrt(d/2), as nearZero
        {
            Base2Float256 half = W.scale(less, -1), y = W.sqrt(half);
            return roundValue(out result, W.scale(W.mul(y, asinhOverX(half)), 1), 130, false, rounding, ctxnull);
        }
        if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH) // ln(1 + d + sqrt(d (d + 2))), d = x - 1
        {
            lnOfValue(s, W.add(one, W.add(less, W.sqrt(W.mul(less, W.add(less, W.of(2)))))));
            return roundLog(out result, s, false, false, rounding, ctxnull);
        }
        lnOfValue(s, W.div(W.add(one, x), less)); // atanh: ln((1 + |x|) / (1 - |x|)) / 2
        return roundLog(out result, s, true, neg, rounding, ctxnull);
    }

    /// <summary>fn of x = (-1)^neg c 10^q, for the x that base2FloatHyperbolic takes and with
    /// |x| at least 10^-20 (D128Hyperbolic.cs nudges smaller ones); tanh's |x| is below
    /// 100.</summary>
    internal static bool fixedPointHyperbolic(out d128 result, HyperbolicFunction fn, bool neg, UInt128 c, int q,
                                              Round rounding, context? ctxnull)
    {
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH))
        {
            return expBased(out result, fn, neg, c, q, rounding, ctxnull);
        }
        return lnBased(out result, fn, neg, c, q, rounding, ctxnull);
    }
}

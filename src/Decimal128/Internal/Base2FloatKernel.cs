// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The base-2 float kernel: Base2Float384, then Base2Float768 (Base2FloatArithmetic.cs), for the
// results the fixed-point paths cannot decide. Slow, simple and right: exp, ln, the rounding
// test, the hyperbolic functions, the trig functions and the inverse trig functions (angle), to
// which the half-revolution forms are added. Each operation is right to a few last bits;
// BASE2_FLOAT_SAFE_BIT_COUNT leaves 80 bits for all of them.
//
// Ported from decimal128-c (core/src/Base2FloatKernel.c, core/src/Base2FloatKernelBody.h
// and core/include/Base2FloatKernel.h), which ported it from decimal128-c-libbid 648b420
// (src/bid_wide.c, src/bid_wide_impl.h); c-libbid checks it against a 20,000-bit oracle.
//
// In C#: C includes the body once for each width (384 and 768); here Base2FloatKernel<TWords> holds
// it, derived from Base2FloatArithmetic<TWords> (Base2FloatArithmetic.cs) for its
// functions' names, and Base2FloatKernel takes 6 words, then 12.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Base2FloatTables;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

internal enum HyperbolicFunction
{
    HYPERBOLIC_FUNCTION_SINH,
    HYPERBOLIC_FUNCTION_COSH,
    HYPERBOLIC_FUNCTION_TANH,
    HYPERBOLIC_FUNCTION_ASINH,
    HYPERBOLIC_FUNCTION_ACOSH,
    HYPERBOLIC_FUNCTION_ATANH
}

/// <summary>The half-revolution kernels: sin, cos, tan and cot of pi g, for g in (0, 1/4] after
/// the exact reduction of D128TrigPi.cs.</summary>
internal enum TrigPiFunction
{
    TRIG_PI_FUNCTION_SIN,
    TRIG_PI_FUNCTION_COS,
    TRIG_PI_FUNCTION_TAN,
    TRIG_PI_FUNCTION_COT
}

internal enum TrigFunction
{
    TRIG_FUNCTION_SIN,
    TRIG_FUNCTION_COS,
    TRIG_FUNCTION_TAN
}

internal enum ArcFunction
{
    ARC_FUNCTION_ATAN2,
    ARC_FUNCTION_ASIN,
    ARC_FUNCTION_ACOS
}

internal static class Base2FloatKernel
{
    /// <summary>fn of x = (-1)^neg c 10^q, correctly rounded, with every flag. |x| below 10^5
    /// for sinh and cosh; not 0, and inside the domain (acosh: x > 1; atanh: |x| &lt; 1); not
    /// an exact result.</summary>
    internal static d128 base2FloatHyperbolic(HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding,
                                              context? ctxnull)
    {
        if (Base2FloatKernel<WideWords6>.hyperbolic(fn, neg, c, q, rounding, ctxnull, out d128 r))
        {
            return r;
        }
        if (Base2FloatKernel<WideWords12>.hyperbolic(fn, neg, c, q, rounding, ctxnull, out r))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>fn of pi g, g = n 10^-k / 2^a (n nonzero, k at least 1, a 0 or 1) in (0, 1/4],
    /// with the sign neg, correctly rounded, with every flag. Never an exact result
    /// (D128TrigPi.cs takes those), and for cos, g at least 10^-18 (D128TrigPi.cs nudges 1 below
    /// that).</summary>
    internal static d128 base2FloatTrigPi(TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding,
                                          context? ctxnull)
    {
        if (Base2FloatKernel<WideWords6>.trigPi(fn, neg, n, k, a, rounding, ctxnull, out d128 r))
        {
            return r;
        }
        if (Base2FloatKernel<WideWords12>.trigPi(fn, neg, n, k, a, rounding, ctxnull, out r))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>sin, cos or tan of x = (-1)^xneg c 10^q, c nonzero and |x| at least 10^-21,
    /// correctly rounded, with every flag.</summary>
    internal static d128 base2FloatTrig(TrigFunction fn, bool xneg, UInt128 c, int q, Round rounding, context? ctxnull)
    {
        if (Base2FloatKernel<WideWords6>.trig(fn, xneg, c, q, rounding, ctxnull, out d128 r))
        {
            return r;
        }
        if (Base2FloatKernel<WideWords12>.trig(fn, xneg, c, q, rounding, ctxnull, out r))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>The angle of the point (x, y), x = (-1)^left xc 10^xq and y = yc 10^yq, in
    /// radians, or in half-revolutions if pi, with the sign neg, correctly rounded, with every
    /// flag: atan2 (atan is atan2(y, 1)); for asin, y = c 10^q is the argument and x the root of 1
    /// - y^2; for acos, x is |argument| and y the root of 1 - x^2. Not both of x and y are 0; asin
    /// and acos of an argument below 1 in magnitude; never an exact result.</summary>
    internal static d128 base2FloatAngle(ArcFunction fn, bool pi, bool neg, bool left, UInt128 yc, int yq, UInt128 xc,
                                         int xq, Round rounding, context? ctxnull)
    {
        if (Base2FloatKernel<WideWords6>.angle(fn, pi, neg, left, yc, yq, xc, xq, rounding, ctxnull, out d128 r))
        {
            return r;
        }
        if (Base2FloatKernel<WideWords12>.angle(fn, pi, neg, left, yc, yq, xc, xq, rounding, ctxnull, out r))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }
}

internal abstract class Base2FloatKernel<TWords> : Base2FloatArithmetic<TWords>
    where TWords : struct, IWideWords
{
    private static int BASE2_FLOAT_SAFE_BIT_COUNT => 64 * BN - 80;

    private static Base2Float<TWords> exp(Base2Float<TWords> a) // |a| below 2^20
    {
        if (isZero(a) || (a.e < -64 * BN))
        {
            return add(of(1), a);
        }
        int k = (int)Math.Floor(toDouble((a.e < -900) ? of(0) : a) * 1.4426950408889634 + 0.5);
        Base2Float<TWords> r = sub(a, scale(mulw(load(BASE2_FLOAT_LN2, 0), (ulong)((k < 0) ? -k : k)), 0));
        if (k < 0)
        {
            r = add(a, mulw(load(BASE2_FLOAT_LN2, 0), (ulong)-k));
        }
        r.e -= 12;
        Base2Float<TWords> s = of(1);
        for (int n = 64 * BN / 12; n >= 1; n--)
        {
            s = add(of(1), divw(mul(s, r), (ulong)n));
        }
        for (int i = 0; i < 12; i++)
        {
            s = sqr(s);
        }
        return scale(s, k);
    }

    private static Base2Float<TWords> ln(Base2Float<TWords> a) // a > 0
    {
        int k = a.e;
        a.e = 0;
        if (toDouble(a) < 0.7)
        {
            a.e = 1;
            k--;
        }
        Base2Float<TWords> y = ofDouble(Math.Log(toDouble(a)));
        Base2Float<TWords> t = sub(mul(a, exp(negate(y))), of(1)), s = of(0);
        if (!isZero(t))
        {
            for (int n = 64 * BN / -t.e + 2; n >= 1; n--)
            {
                s = sub(divw(of(1), (ulong)n), mul(t, s));
            }
            s = mul(s, t);
        }
        Base2Float<TWords> l = mulw(load(BASE2_FLOAT_LN2, 0), (ulong)((k < 0) ? -k : k));
        l.neg = k < 0;
        // Near 1, where they would cancel, k is 0.
        return add(l, add(y, s));
    }

    /// <summary>Rounds v, whose error is below 2^(v.e - safe). False when undecided; 12 words
    /// take the result as it is.</summary>
    private static bool round(Base2Float<TWords> v, int safe, Round rounding, context? ctxnull, out d128 result)
    {
        result = default;
        if (isZero(v) || ((safe < 130) && (BN != 12)))
        {
            return false;
        }
        bool neg = v.neg;
        v.neg = false;
        int d = (int)Math.Floor(((double)v.e - 1) * 0.30102999566398120);
        WideBuffer oBuffer = default, aBuffer = default;
        Span<ulong> o = ((Span<ulong>)oBuffer).Slice(0, BN + 2);
        Span<ulong> a = ((Span<ulong>)aBuffer).Slice(0, BN + 2);
        Span<ulong> f = stackalloc ulong[4];
        for (int tries = 0; tries < 4; tries++)
        {
            Base2Float<TWords> y = pow10(v, 33 - d);
            if ((y.e < 100) || (y.e > 127))
            {
                return false; // y is near 10^33 to 10^34
            }
            a.Clear();
            Span<ulong> yw = words(ref y);
            for (int i = 0; i < BN; i++)
            {
                a[i] = yw[i];
            }
            // the value is a / 2^(64 BN - y.e): the integer, and the 256 bits below it
            shr_u64Array(o, 6, a, BN, (64 * BN - y.e - 256 < 0) ? 0 : 64 * BN - y.e - 256);
            UInt128 z = new UInt128(o[5], o[4]);
            if (z >= powerOfTen128(34))
            {
                d++;
                continue;
            }
            if (z < powerOfTen128(33))
            {
                d--;
                continue;
            }
            f[0] = o[0] << 1;
            f[1] = (o[1] << 1) | (o[0] >> 63);
            f[2] = (o[2] << 1) | (o[1] >> 63);
            f[3] = (o[3] << 1) | (o[2] >> 63);
            int window = safe - y.e;
            if (window > 250)
            {
                window = 250;
            }
            const ulong ones = ~0UL;
            ulong all0 = 0, all1 = ones;
            for (int left = window - 1, i = 3; (left > 0) && (i >= 0); left -= 64, i--)
            {
                ulong mask = (left >= 64) ? ones : ~(ones >> left);
                all0 |= f[i] & mask;
                all1 &= f[i] | ~mask;
            }
            if (((window < 8) || (all0 == 0) || (all1 == ones)) && (BN != 12))
            {
                return false;
            }
            Residue residue = ((o[3] >> 63) != 0) ? Residue.RESIDUE_GT_HALF : Residue.RESIDUE_LT_HALF;
            result = finalize_128_ctxnull(neg, d - 33, new U128(z), residue, rounding, ctxnull);
            return true;
        }
        return false;
    }

    /// <summary>|x| = c 10^q, below 10^5 for sinh and cosh.</summary>
    internal static bool hyperbolic(HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding, context? ctxnull,
                                    out d128 result)
    {
        Base2Float<TWords> x = pow10(of128(c), q), one = of(1), v;
        int safe = BASE2_FLOAT_SAFE_BIT_COUNT;
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH))
        {
            Base2Float<TWords> e = exp(x), i = inv(e), sum = add(e, i), diff = sub(e, i);
            if (fn != HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            {
                safe -= e.e - diff.e; // for a small x
            }
            v = (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH) ? div(diff, sum)
                : scale((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) ? diff : sum, -1);
        }
        else
        {
            // |x - 1| exactly, for x near 1
            UInt128 unit = ((q <= 0) && (q >= -34)) ? powerOfTen128(-q) : UInt128.Zero;
            Base2Float<TWords> less = (unit != UInt128.Zero)
                                         ? pow10(of128((unit < c) ? c - unit : unit - c), q)
                                         : sub(x, one);
            less.neg = false;
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH)
            {
                v = scale(ln(div(add(one, x), less)), -1);
            }
            else
            {
                Base2Float<TWords> sq = (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH) ? mul(less, add(x, one))
                                                                         : add(sqr(x), one);
                v = ln(add(x, sqrt(sq)));
            }
            if (v.e < 0)
            {
                safe += v.e - 1; // the logarithm of a value near 1
            }
        }
        v.neg = neg;
        return round(v, safe, rounding, ctxnull, out result);
    }

    /// <summary>sin a, for 0 &lt;= a &lt;= pi/2</summary>
    private static Base2Float<TWords> sin(Base2Float<TWords> a)
    {
        Base2Float<TWords> q = sqr(a), s = of(1);
        for (int n = 12 * BN + 12; n >= 1; n--)
        {
            s = sub(of(1), divw(mul(q, s), (ulong)(2 * n * (2 * n + 1))));
        }
        return mul(a, s);
    }

    /// <summary>fn of pi g, g = n 10^-k / 2^a in (0, 1/4]: sin pi g, and cos pi g as sin pi (1/2
    /// - g).</summary>
    internal static bool trigPi(TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding, context? ctxnull,
                                out d128 result)
    {
        Base2Float<TWords> g = scale(pow10(of128(n), -k), -a), pi = load(BASE2_FLOAT_PI, 2);
        Base2Float<TWords> sn = sin(mul(pi, g)), v = sn;
        if (fn != TrigPiFunction.TRIG_PI_FUNCTION_SIN)
        {
            Base2Float<TWords> cs = sin(mul(pi, sub(scale(of(1), -1), g)));
            v = (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS) ? cs
                : (fn == TrigPiFunction.TRIG_PI_FUNCTION_TAN) ? div(sn, cs) : div(cs, sn);
        }
        v.neg = neg;
        return round(v, BASE2_FLOAT_SAFE_BIT_COUNT, rounding, ctxnull, out result);
    }

    /// <summary>x / pi, plus 1/2 if asked, is k + f. Returns f's distance to the nearest integer,
    /// whether k is odd, whether f is above 1/2, and 1/2 less that distance. |x| = c 10^q at least
    /// 10^-21. The 7 words beyond BN cover 126 bits that a distance can lose, 70 for a small x, and
    /// c's 113.</summary>
    private static Base2Float<TWords> turns(UInt128 c, int q, bool plusHalf, out bool odd, out bool above,
                                           out Base2Float<TWords> toHalf)
    {
        Span<ulong> w = stackalloc ulong[BASE2_FLOAT_INV_PI_WORDS + 2];
        Span<ulong> cw = stackalloc ulong[2] { (ulong)c, (ulong)(c >> 64) };
        int n = BN + 7 + ((q > 0) ? q * 10 / 192 + 1 : 0); // log2(10) / 64 is below 10 / 192
        mul_u64Array(w, BASE2_FLOAT_INV_PI.Slice(BASE2_FLOAT_INV_PI_WORDS - n), n, cw, 2);
        for (; q < 0; q += 19)
        {
            int t = (q > -19) ? -q : 19;
            ulong r = 0;
            for (int i = n + 1; i >= 0; i--)
            {
                w[i] = udiv128_pow10(r, w[i], t, out r);
            }
            if (q > -19)
            {
                break;
            }
        }
        for (; q > 0; q -= 19) // only the lowest word of the integer is kept
        {
            ulong t = p10lo((q < 19) ? q : 19), carry = 0;
            for (int i = 0; i <= n; i++)
            {
                ulong hi = mul64(w[i], t, out ulong lo);
                w[i] = add64(lo, carry, 0, out ulong cy);
                carry = hi + cy;
            }
        }
        if (plusHalf)
        {
            w[n - 1] = add64(w[n - 1], 1UL << 63, 0, out ulong cy);
            w[n] += cy;
        }
        odd = (w[n] & 1) != 0;
        above = (w[n - 1] >> 63) != 0;
        if (above)
        {
            neg_u64Array(w, n);
        }
        Base2Float<TWords> d = norm(w, n, 0, false);
        neg_u64Array(w, n);
        w[n - 1] ^= 1UL << 63;
        toHalf = norm(w, n, 0, false);
        return d;
    }

    /// <summary>sin, cos or tan of x = (-1)^xneg c 10^q: decimal128-c-libbid's trig.</summary>
    internal static bool trig(TrigFunction fn, bool xneg, UInt128 c, int q, Round rounding, context? ctxnull,
                              out d128 result)
    {
        Base2Float<TWords> pi = load(BASE2_FLOAT_PI, 2);
        Base2Float<TWords> v = sin(mul(pi, turns(c, q, fn == TrigFunction.TRIG_FUNCTION_COS, out bool odd,
                                                out bool above, out Base2Float<TWords> toHalf)));
        if (fn == TrigFunction.TRIG_FUNCTION_TAN)
        {
            v = div(v, sin(mul(pi, toHalf)));
        }
        v.neg = (fn == TrigFunction.TRIG_FUNCTION_SIN) ? (xneg != odd)
            : (fn == TrigFunction.TRIG_FUNCTION_COS) ? odd : (xneg != above);
        return round(v, BASE2_FLOAT_SAFE_BIT_COUNT, rounding, ctxnull, out result);
    }

    /// <summary>atan t, for 0 &lt;= t &lt;= 1: y + atan((t cos y - sin y) / (cos y + t sin y)), y =
    /// atan t in double. A t below 2^-64 BN is its own arctangent to more than BN words (atan t = t
    /// - t^3/3 + ...).</summary>
    private static Base2Float<TWords> atan(Base2Float<TWords> t)
    {
        if (isZero(t) || (t.e < -64 * BN))
        {
            return t;
        }
        Base2Float<TWords> y = ofDouble(Math.Atan(toDouble(t)));
        if (!isZero(y))
        {
            Base2Float<TWords> sn = sin(y), cs = sin(sub(load(BASE2_FLOAT_PI, 1), y));
            t = div(sub(mul(t, cs), sn), add(cs, mul(t, sn)));
        }
        if (isZero(t))
        {
            return y;
        }
        Base2Float<TWords> q = sqr(t), s = of(0); // t is below 2^-45
        for (int n = 64 * BN / (-2 * t.e) + 2; n >= 0; n--)
        {
            s = sub(divw(of(1), (ulong)(2 * n + 1)), mul(q, s));
        }
        return add(y, mul(t, s));
    }

    /// <summary>The angle of the point (xc 10^xq, yc 10^yq), or of (-xc 10^xq, yc 10^yq) if left,
    /// in radians, or divided by pi if pi. Not both are 0. For asin and acos, where one of them is
    /// at most 1 (the other's c and q are not used), the other is the root of 1 less its square,
    /// which is exact for an argument near 1.</summary>
    internal static bool angle(ArcFunction fn, bool pi, bool neg, bool left, UInt128 yc, int yq, UInt128 xc, int xq,
                               Round rounding, context? ctxnull, out d128 result)
    {
        Base2Float<TWords> y = pow10(of128(yc), yq), x = pow10(of128(xc), xq), one = of(1);
        if (fn != ArcFunction.ARC_FUNCTION_ATAN2)
        {
            Base2Float<TWords> a = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? y : x;
            UInt128 c = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? yc : xc;
            int q = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? yq : xq;
            Base2Float<TWords> less = sub(one, a);
            if ((q <= 0) && (q >= -34))
            {
                less = pow10(of128(powerOfTen128(-q) - c), q); // exact, near 1
            }
            Base2Float<TWords> root = sqrt(mul(less, add(one, a)));
            if (fn == ArcFunction.ARC_FUNCTION_ASIN)
            {
                x = root;
            }
            else
            {
                y = root;
            }
        }
        Base2Float<TWords> d = sub(x, y), v, half = load(BASE2_FLOAT_PI, 1);
        if (d.neg)
        {
            v = sub(half, atan(div(x, y)));
        }
        else
        {
            v = atan(div(y, x));
        }
        if (left)
        {
            v = sub(load(BASE2_FLOAT_PI, 2), v);
        }
        if (pi)
        {
            v = div(v, load(BASE2_FLOAT_PI, 2));
        }
        v.neg = neg;
        return round(v, BASE2_FLOAT_SAFE_BIT_COUNT, rounding, ctxnull, out result);
    }
}

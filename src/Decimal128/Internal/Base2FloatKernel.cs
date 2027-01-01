// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
// The base-2 float kernel: 6 words, then 12 (Base2FloatArithmetic.cs), for the results the
// fixed-point paths cannot decide. Slow, simple and right: ported from decimal128-c
// (core/src/Base2FloatKernel.c and core/include/Base2FloatKernel.h), itself ported from
// decimal128-c-libbid 648b420 (src/bid_wide.c, src/bid_wide_impl.h), which checks it against a
// 20,000-bit oracle: exp, ln, the rounding test, the hyperbolic functions, its trig functions
// and its inverse trig functions (angle), to which the half-revolution forms are added.
// Each operation is right to a few last bits; base2FloatSafeBitCount leaves 80 bits for all
// of them.
//
// In C#: the C's functions name_base2Float(bn, ...) are static functions here with the C's
// names, and they call the arithmetic's (Base2FloatArithmetic.cs) by their C names.
// atan, floor, log and sqrt are Math.Atan, Math.Floor, Math.Log and Math.Sqrt; addCarry64 is
// add64.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Base2FloatTables;
using static Decimal128.Internal.DivPow10U64Reciprocal;
using static Decimal128.Internal.Base2FloatArithmetic;

namespace Decimal128.Internal;

/// <summary>The hyperbolic functions (the C's HyperbolicFunction).</summary>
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
/// the exact reduction of D128TrigPi.cs (the C's TrigPiFunction).</summary>
internal enum TrigPiFunction
{
    TRIG_PI_FUNCTION_SIN,
    TRIG_PI_FUNCTION_COS,
    TRIG_PI_FUNCTION_TAN,
    TRIG_PI_FUNCTION_COT
}

/// <summary>sin, cos and tan (the C's TrigFunction).</summary>
internal enum TrigFunction
{
    TRIG_FUNCTION_SIN,
    TRIG_FUNCTION_COS,
    TRIG_FUNCTION_TAN
}

/// <summary>The inverse functions as the angle of a point (the C's ArcFunction).</summary>
internal enum ArcFunction
{
    ARC_FUNCTION_ATAN2,
    ARC_FUNCTION_ASIN,
    ARC_FUNCTION_ACOS
}

internal static class Base2FloatKernel
{
    /// <summary>fn of x = (-1)^neg c 10^q, correctly rounded, with every flag. |x| below 10^5 for
    /// sinh and cosh; not 0, and inside the domain (acosh: x &gt; 1; atanh: |x| &lt; 1); not an
    /// exact result.</summary>
    internal static d128 base2FloatHyperbolic(HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding,
                                              context? ctxnull)
    {
        if (hyperbolic(6, out d128 r, fn, neg, c, q, rounding, ctxnull))
        {
            return r;
        }
        if (hyperbolic(12, out r, fn, neg, c, q, rounding, ctxnull))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>fn of pi g, g = n 10^-k / 2^a (n nonzero, k at least 1, a 0 or 1) in (0, 1/4], with
    /// the sign neg, correctly rounded, with every flag. Never an exact result (D128TrigPi.cs takes
    /// those), and for cos, g at least 10^-18 (D128TrigPi.cs nudges 1 below that).</summary>
    internal static d128 base2FloatTrigPi(TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding,
                                          context? ctxnull)
    {
        if (trigPi(6, out d128 r, fn, neg, n, k, a, rounding, ctxnull))
        {
            return r;
        }
        if (trigPi(12, out r, fn, neg, n, k, a, rounding, ctxnull))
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
        if (trig(6, out d128 r, fn, xneg, c, q, rounding, ctxnull))
        {
            return r;
        }
        if (trig(12, out r, fn, xneg, c, q, rounding, ctxnull))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>The angle of the point (x, y), x = (-1)^left xc 10^xq and y = yc 10^yq, in radians,
    /// or in half-revolutions if pi, with the sign neg, correctly rounded, with every flag: atan2
    /// (atan is atan2(y, 1)); for asin, y = c 10^q is the argument and x the root of 1 - y^2; for
    /// acos, x is |argument| and y the root of 1 - x^2. Not both of x and y are 0; asin and acos of
    /// an argument below 1 in magnitude; never an exact result.</summary>
    internal static d128 base2FloatAngle(ArcFunction fn, bool pi, bool neg, bool left, UInt128 yc, int yq, UInt128 xc,
                                         int xq, Round rounding, context? ctxnull)
    {
        if (angle(6, out d128 r, fn, pi, neg, left, yc, yq, xc, xq, rounding, ctxnull))
        {
            return r;
        }
        if (angle(12, out r, fn, pi, neg, left, yc, yq, xc, xq, rounding, ctxnull))
        {
            return r;
        }
        verify("12 words round every result", false);
        return d128.D128_QNAN0;
    }

    /// <summary>The bits of a bn-word result that are right: 80 are left for the error of the
    /// operations.</summary>
    private static int base2FloatSafeBitCount(int bn)
    {
        return 64 * bn - 80;
    }

    /// <summary>|a| below 2^20</summary>
    private static Base2Float exp(int bn, Base2Float a)
    {
        if (isZero(bn, a) || (a.e < -64 * bn))
        {
            return add(bn, of(bn, 1), a);
        }
        int k = (int)Math.Floor(
            toDouble(bn, (a.e < -900) ? of(bn, 0) : a) * 1.4426950408889634 +
            0.5);
        Base2Float r = sub(bn, a, scale(
                   mulw(bn, load(bn, BASE2_FLOAT_LN2, 0), (ulong)((k < 0) ? -k : k)),
                   0));
        if (k < 0)
        {
            r = add(bn, a, mulw(bn, load(bn, BASE2_FLOAT_LN2, 0), (ulong)-k));
        }
        r.e -= 12;
        Base2Float s = of(bn, 1);
        for (int n = 64 * bn / 12; n >= 1; n--)
        {
            s = add(bn, of(bn, 1),
                divw(bn, mul(bn, s, r), (ulong)n));
        }
        for (int i = 0; i < 12; i++)
        {
            s = sqr(bn, s);
        }
        return scale(s, k);
    }

    /// <summary>a &gt; 0</summary>
    private static Base2Float ln(int bn, Base2Float a)
    {
        int k = a.e;
        a.e = 0;
        if (toDouble(bn, a) < 0.7)
        {
            a.e = 1;
            k--;
        }
        Base2Float y = ofDouble(bn, Math.Log(toDouble(bn, a)));
        Base2Float t = sub(bn, mul(bn, a, exp(bn, negate(y))),
            of(bn, 1));
        Base2Float s = of(bn, 0);
        if (!isZero(bn, t))
        {
            for (int n = 64 * bn / -t.e + 2; n >= 1; n--)
            {
                s = sub(bn, divw(bn, of(bn, 1), (ulong)n),
                    mul(bn, t, s));
            }
            s = mul(bn, s, t);
        }
        Base2Float l = mulw(bn, load(bn, BASE2_FLOAT_LN2, 0),
                                                      (ulong)((k < 0) ? -k : k));
        l.neg = k < 0;
        // Near 1, where they would cancel, k is 0.
        return add(bn, l, add(bn, y, s));
    }

    /// <summary>Rounds v, whose error is below 2^(v.e - safe). False when undecided; 12 words
    /// take the result as it is.</summary>
    private static bool round(int bn, out d128 result, Base2Float v, int safe, Round rounding, context? ctxnull)
    {
        result = default;
        if (isZero(bn, v) || ((safe < 130) && (bn != 12)))
        {
            return false;
        }
        bool neg = v.neg;
        v.neg = false;
        int d = (int)Math.Floor(((double)v.e - 1) * 0.30102999566398120);
        Span<ulong> o = stackalloc ulong[14];
        Span<ulong> a = stackalloc ulong[14];
        Span<ulong> f = stackalloc ulong[4];
        for (int tries = 0; tries < 4; tries++)
        {
            Base2Float y = pow10(bn, v, 33 - d);
            if ((y.e < 100) || (y.e > 127))
            {
                return false; // y is near 10^33 to 10^34
            }
            a.Clear();
            for (int i = 0; i < bn; i++)
            {
                a[i] = y.w[i];
            }
            // the value is a / 2^(64 bn - y.e): the integer, and the 256 bits below it
            shr_u64Array(o, 6, a, bn, (64 * bn - y.e - 256 < 0) ? 0 : 64 * bn - y.e - 256);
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
            if (((window < 8) || (all0 == 0) || (all1 == ones)) && (bn != 12))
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
    internal static bool hyperbolic(int bn, out d128 result, HyperbolicFunction fn, bool neg, UInt128 c, int q, Round rounding,
                                    context? ctxnull)
    {
        Base2Float x = pow10(bn, of128(bn, c), q),
                  one = of(bn, 1), v;
        int safe = base2FloatSafeBitCount(bn);
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH))
        {
            Base2Float e = exp(bn, x), i = inv(bn, e), sum = add(bn, e, i),
                      diff = sub(bn, e, i);
            if (fn != HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            {
                safe -= e.e - diff.e; // for a small x
            }
            v = (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH)
                    ? div(bn, diff, sum)
                    : scale((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) ? diff : sum, -1);
        }
        else
        {
            // |x - 1| exactly, for x near 1
            UInt128 unit = ((q <= 0) && (q >= -34)) ? powerOfTen128(-q) : UInt128.Zero;
            Base2Float less = (unit != UInt128.Zero)
                                 ? pow10(bn, of128(bn, (unit < c) ? c - unit : unit - c), q)
                                 : sub(bn, x, one);
            less.neg = false;
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH)
            {
                v = scale(
                    ln(bn, div(bn, add(bn, one, x), less)), -1);
            }
            else
            {
                Base2Float sq = (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH)
                                   ? mul(bn, less, add(bn, x, one))
                                   : add(bn, sqr(bn, x), one);
                v = ln(bn, add(bn, x, sqrt(bn, sq)));
            }
            if (v.e < 0)
            {
                safe += v.e - 1; // the logarithm of a value near 1
            }
        }
        v.neg = neg;
        return round(bn, out result, v, safe, rounding, ctxnull);
    }

    /// <summary>sin a, for 0 &lt;= a &lt;= pi/2</summary>
    private static Base2Float sin(int bn, Base2Float a)
    {
        Base2Float q = sqr(bn, a), s = of(bn, 1);
        for (int n = 12 * bn + 12; n >= 1; n--)
        {
            s = sub(bn, of(bn, 1), divw(bn, mul(bn, q, s), (ulong)(2 * n * (2 * n + 1))));
        }
        return mul(bn, a, s);
    }

    /// <summary>fn of pi g, g = n 10^-k / 2^a in (0, 1/4]: sin pi g, and cos pi g as sin pi (1/2 -
    /// g).</summary>
    internal static bool trigPi(int bn, out d128 result, TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding,
                                context? ctxnull)
    {
        Base2Float g = scale(pow10(bn, of128(bn, n), -k), -a), pi = load(bn, BASE2_FLOAT_PI, 2);
        Base2Float sn = sin(bn, mul(bn, pi, g)), v = sn;
        if (fn != TrigPiFunction.TRIG_PI_FUNCTION_SIN)
        {
            Base2Float cs = sin(bn, mul(bn, pi, sub(bn, scale(of(bn, 1), -1), g)));
            v = (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS) ? cs
                : (fn == TrigPiFunction.TRIG_PI_FUNCTION_TAN) ? div(bn, sn, cs) : div(bn, cs, sn);
        }
        v.neg = neg;
        return round(bn, out result, v, base2FloatSafeBitCount(bn), rounding, ctxnull);
    }

    /// <summary>x / pi, plus 1/2 if asked, is k + f. Returns f's distance to the nearest integer,
    /// whether k is odd, whether f is above 1/2, and 1/2 less that distance. |x| = c 10^q at least
    /// 10^-21. The 7 words beyond bn cover 126 bits that a distance can lose, 70 for a small x, and
    /// c's 113.</summary>
    private static Base2Float turns(int bn, out bool odd, out bool above, out Base2Float toHalf, UInt128 c, int q,
                                    bool plusHalf)
    {
        Span<ulong> w = stackalloc ulong[BASE2_FLOAT_INV_PI_WORDS + 2];
        Span<ulong> cw = stackalloc ulong[2] { (ulong)c, (ulong)(c >> 64) };
        int n = bn + 7 + ((q > 0) ? q * 10 / 192 + 1 : 0); // log2(10) / 64 is below 10 / 192
        mul_u64Array(w, BASE2_FLOAT_INV_PI.Slice(BASE2_FLOAT_INV_PI_WORDS - n), n, cw, 2);
        for (; q < 0; q += 19)
        {
            int t = (q > -19) ? -q : 19;
            ulong r = 0;
            for (int i = n + 1; i >= 0; i--)
            {
                w[i] = udiv128_pow10(out r, r, w[i], t);
            }
            if (q > -19)
            {
                break;
            }
        }
        for (; q > 0; q -= 19)
        {
            // only the lowest word of the integer is kept
            ulong t = p10lo((q < 19) ? q : 19), carry = 0;
            for (int i = 0; i <= n; i++)
            {
                ulong hi = mul64(out ulong lo, w[i], t);
                lo += carry;
                hi += (lo < carry) ? 1UL : 0UL;
                w[i] = lo;
                carry = hi;
            }
        }
        if (plusHalf)
        {
            w[n - 1] = add64(out ulong cy, w[n - 1], 1UL << 63, 0);
            w[n] += cy;
        }
        odd = (w[n] & 1) != 0;
        above = (w[n - 1] >> 63) != 0;
        if (above)
        {
            neg_u64Array(w, n);
        }
        Base2Float d = norm(bn, w, n, 0, false);
        neg_u64Array(w, n);
        w[n - 1] ^= 1UL << 63;
        toHalf = norm(bn, w, n, 0, false);
        return d;
    }

    /// <summary>sin, cos or tan of x = (-1)^xneg c 10^q: decimal128-c-libbid's trig.</summary>
    internal static bool trig(int bn, out d128 result, TrigFunction fn, bool xneg, UInt128 c, int q, Round rounding,
                              context? ctxnull)
    {
        Base2Float pi = load(bn, BASE2_FLOAT_PI, 2),
                  v = sin(bn, mul(bn, pi, turns(bn, out bool odd, out bool above, out Base2Float toHalf, c, q,
                                        fn == TrigFunction.TRIG_FUNCTION_COS)));
        if (fn == TrigFunction.TRIG_FUNCTION_TAN)
        {
            v = div(bn, v, sin(bn, mul(bn, pi, toHalf)));
        }
        v.neg = (fn == TrigFunction.TRIG_FUNCTION_SIN) ? (xneg != odd)
            : (fn == TrigFunction.TRIG_FUNCTION_COS) ? odd : (xneg != above);
        return round(bn, out result, v, base2FloatSafeBitCount(bn), rounding, ctxnull);
    }

    /// <summary>atan t, for 0 &lt;= t &lt;= 1: y + atan((t cos y - sin y) / (cos y + t sin y)), y =
    /// atan t in double. A t below 2^-64 bn is its own arctangent to more than bn words (atan t = t
    /// - t^3/3 + ...).</summary>
    private static Base2Float atan(int bn, Base2Float t)
    {
        if (isZero(bn, t) || (t.e < -64 * bn))
        {
            return t;
        }
        Base2Float y = ofDouble(bn, Math.Atan(toDouble(bn, t)));
        if (!isZero(bn, y))
        {
            Base2Float sn = sin(bn, y), cs = sin(bn, sub(bn, load(bn, BASE2_FLOAT_PI, 1), y));
            t = div(bn, sub(bn, mul(bn, t, cs), sn), add(bn, cs, mul(bn, t, sn)));
        }
        if (isZero(bn, t))
        {
            return y;
        }
        Base2Float q = sqr(bn, t), s = of(bn, 0); // t is below 2^-45
        for (int n = 64 * bn / (-2 * t.e) + 2; n >= 0; n--)
        {
            s = sub(bn, divw(bn, of(bn, 1), (ulong)(2 * n + 1)), mul(bn, q, s));
        }
        return add(bn, y, mul(bn, t, s));
    }

    /// <summary>The angle of the point (xc 10^xq, yc 10^yq), or of (-xc 10^xq, yc 10^yq) if left, in
    /// radians, or divided by pi if pi. Not both are 0. For asin and acos, where one of them is at
    /// most 1 (the other's c and q are not used), the other is the root of 1 less its square, which
    /// is exact for an argument near 1.</summary>
    internal static bool angle(int bn, out d128 result, ArcFunction fn, bool pi, bool neg, bool left, UInt128 yc, int yq, UInt128 xc,
                               int xq, Round rounding, context? ctxnull)
    {
        Base2Float y = pow10(bn, of128(bn, yc), yq), x = pow10(bn, of128(bn, xc), xq), one = of(bn, 1);
        if (fn != ArcFunction.ARC_FUNCTION_ATAN2)
        {
            Base2Float a = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? y : x;
            UInt128 c = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? yc : xc;
            int q = (fn == ArcFunction.ARC_FUNCTION_ASIN) ? yq : xq;
            Base2Float less = sub(bn, one, a);
            if ((q <= 0) && (q >= -34))
            {
                less = pow10(bn, of128(bn, powerOfTen128(-q) - c), q); // exact, near 1
            }
            Base2Float root = sqrt(bn, mul(bn, less, add(bn, one, a)));
            if (fn == ArcFunction.ARC_FUNCTION_ASIN)
            {
                x = root;
            }
            else
            {
                y = root;
            }
        }
        Base2Float d = sub(bn, x, y), v, half = load(bn, BASE2_FLOAT_PI, 1);
        if (d.neg)
        {
            v = sub(bn, half, atan(bn, div(bn, x, y)));
        }
        else
        {
            v = atan(bn, div(bn, y, x));
        }
        if (left)
        {
            v = sub(bn, load(bn, BASE2_FLOAT_PI, 2), v);
        }
        if (pi)
        {
            v = div(bn, v, load(bn, BASE2_FLOAT_PI, 2));
        }
        v.neg = neg;
        return round(bn, out result, v, base2FloatSafeBitCount(bn), rounding, ctxnull);
    }
}

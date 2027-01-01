// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
// Base2Float: radix-2 floating point whose significand is bn 64-bit words, bn = 4, 6 or 12 (256,
// 384 or 768 bits). A value is (-1)^neg * 0.w * 2^e, with the top bit of w[bn - 1] set, or zero,
// with w all 0; e is an int with no fixed range, and there are no subnormals, infinities or NaNs.
// Not an IEEE 754 format. The operations: add, multiply, divide, square root and times a power of
// ten, each right to a few last bits. Every function takes the word count bn; a number holds
// BASE2_FLOAT_WORD_COUNT words whatever its bn, and only the low bn are in use.
// Base2FloatKernel.cs calls with bn = 6, then 12; FixedPointTrig.cs and FixedPointHyperbolic.cs
// with bn = 4. Ported from decimal128-c (core/src/Base2FloatArithmetic.h), itself ported from
// decimal128-c-libbid 648b420 (src/bid_wide_impl.h).
//
// In C#: the C's functions name_base2Float(bn, ...) are the static functions of
// Base2FloatArithmetic, with the C's names. The number type, the C's Base2Float, is Base2Float,
// whose words are an inline array. The C's word buffers are stackalloc'd spans; udiv128 is
// divide128By64, addCarry64 and subBorrow64 add64 and sub64; ldexp is Math.ScaleB, and
// frexp is ported below.

using System.Runtime.CompilerServices;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.DivPow10U64Reciprocal;

namespace Decimal128.Internal;

/// <summary>The words of the widest number, least significant first: the low bn are in use.</summary>
[InlineArray(Base2FloatArithmetic.BASE2_FLOAT_WORD_COUNT)]
internal struct WideWords
{
    private ulong w0;
}

/// <summary>(-1)^neg * 0.w * 2^e (the C's Base2Float); the default value is zero.</summary>
internal struct Base2Float
{
    internal WideWords w;
    internal int e;
    internal bool neg;
}

internal static class Base2FloatArithmetic
{
    /// <summary>The words of the widest number.</summary>
    internal const int BASE2_FLOAT_WORD_COUNT = 12;

    // The C's 0x1p-64, exactly.
    private const double TWO_TO_MINUS_64 = 1.0 / 18446744073709551616.0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool isZero(int bn, in Base2Float a)
    {
        return a.w[bn - 1] == 0;
    }

    /// <summary>n words, at least bn + 1</summary>
    internal static Base2Float norm(int bn, ReadOnlySpan<ulong> w, int n, int e, bool neg)
    {
        Base2Float r = default;
        int top = n - 1;
        while ((top >= 0) && (w[top] == 0))
        {
            top--;
        }
        if (top < 0)
        {
            return r;
        }
        int sh = 64 - bitLen_u64(w[top]);
        for (int i = 0; i < bn; i++)
        {
            ulong hi = (top - i >= 0) ? w[top - i] : 0, lo = (top - i - 1 >= 0) ? w[top - i - 1] : 0;
            r.w[bn - 1 - i] = (sh == 0) ? hi : ((hi << sh) | (lo >> (64 - sh)));
        }
        r.e = e - 64 * (n - 1 - top) - sh;
        r.neg = neg;
        return r;
    }

    internal static Base2Float of(int bn, long v)
    {
        Span<ulong> w = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 1];
        w.Clear();
        w[bn] = (v < 0) ? 0UL - (ulong)v : (ulong)v;
        return norm(bn, w, bn + 1, 64, v < 0);
    }

    internal static Base2Float of128(int bn, UInt128 c)
    {
        Span<ulong> w = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 1];
        w.Clear();
        w[bn] = (ulong)(c >> 64);
        w[bn - 1] = (ulong)c;
        return norm(bn, w, bn + 1, 128, false);
    }

    /// <summary>The top bn words of a constant of BASE2_FLOAT_WORD_COUNT words.</summary>
    internal static Base2Float load(int bn, ReadOnlySpan<ulong> c, int e)
    {
        Base2Float r = default;
        r.e = e;
        for (int i = 0; i < bn; i++)
        {
            r.w[i] = c[BASE2_FLOAT_WORD_COUNT - bn + i];
        }
        return r;
    }

    internal static Base2Float mul(int bn, Base2Float a, Base2Float b)
    {
        Span<ulong> p = stackalloc ulong[2 * BASE2_FLOAT_WORD_COUNT];
        mul_u64Array(p, a.w, bn, b.w, bn);
        return norm(bn, p, 2 * bn, a.e + b.e, a.neg != b.neg);
    }

    /// <summary>a^2, the same as mul(a, a): the exact square, normalized.</summary>
    internal static Base2Float sqr(int bn, Base2Float a)
    {
        Span<ulong> p = stackalloc ulong[2 * BASE2_FLOAT_WORD_COUNT];
        sqr_u64Array(p, a.w, bn);
        return norm(bn, p, 2 * bn, 2 * a.e, false);
    }

    internal static Base2Float mulw(int bn, Base2Float a, ulong m)
    {
        Span<ulong> p = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 1];
        Span<ulong> mw = stackalloc ulong[1] { m };
        mul_u64Array(p, mw, 1, a.w, bn);
        return norm(bn, p, bn + 1, a.e + 64, a.neg);
    }

    internal static Base2Float divw(int bn, Base2Float a, ulong d)
    {
        Span<ulong> q = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 2];
        ulong r = 0;
        for (int i = bn + 1; i >= 0; i--)
        {
            q[i] = divide128By64(out r, r, (i >= 2) ? a.w[i - 2] : 0, d);
        }
        return norm(bn, q, bn + 2, a.e, a.neg);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Base2Float negate(Base2Float a)
    {
        a.neg = !a.neg;
        return a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Base2Float scale(Base2Float a, int n)
    {
        a.e += n;
        return a;
    }

    internal static Base2Float add(int bn, Base2Float a, Base2Float b)
    {
        if (isZero(bn, a))
        {
            return b;
        }
        if (isZero(bn, b))
        {
            return a;
        }
        if (a.e < b.e)
        {
            Base2Float t = a;
            a = b;
            b = t;
        }
        if (a.e - b.e > 64 * (bn + 1))
        {
            return a;
        }
        Span<ulong> x = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 2];
        Span<ulong> y = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 2];
        Span<ulong> z = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 2];
        x.Clear();
        y.Clear();
        ulong c = 0;
        for (int i = 0; i < bn; i++)
        {
            x[i + 1] = a.w[i];
            y[i + 1] = b.w[i];
        }
        shr_u64Array(z, bn + 2, y, bn + 2, a.e - b.e);
        if (a.neg == b.neg)
        {
            for (int i = 0; i < bn + 2; i++)
            {
                x[i] = add64(out c, x[i], z[i], c);
            }
            return norm(bn, x, bn + 2, a.e + 64, a.neg);
        }
        for (int i = 0; i < bn + 2; i++)
        {
            x[i] = sub64(out c, x[i], z[i], c);
        }
        if (c != 0)
        {
            neg_u64Array(x, bn + 2);
        }
        return norm(bn, x, bn + 2, a.e + 64, a.neg != (c != 0));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Base2Float sub(int bn, Base2Float a, Base2Float b)
    {
        return add(bn, a, negate(b));
    }

    /// <summary>for |exponent| below 1000</summary>
    internal static double toDouble(int bn, Base2Float a)
    {
        double d = Math.ScaleB((double)a.w[bn - 1] + (double)a.w[bn - 2] * TWO_TO_MINUS_64, a.e - 64);
        return a.neg ? -d : d;
    }

    /// <summary>C's frexp: d = m 2^e with |m| in [0.5, 1), or m = d and e = 0 for zero, an
    /// infinity or a NaN.</summary>
    private static double frexp(out int e, double d)
    {
        e = 0;
        if ((d == 0) || !double.IsFinite(d))
        {
            return d;
        }
        long bits = BitConverter.DoubleToInt64Bits(d);
        int biased = (int)((bits >> 52) & 0x7ff);
        if (biased == 0)
        {
            // subnormal: scale into the normal range first
            d *= 18014398509481984.0; // 2^54
            bits = BitConverter.DoubleToInt64Bits(d);
            biased = (int)((bits >> 52) & 0x7ff);
            e = -54;
        }
        e += biased - 1022;
        bits = (bits & ~(0x7ffL << 52)) | (1022L << 52);
        return BitConverter.Int64BitsToDouble(bits);
    }

    internal static Base2Float ofDouble(int bn, double d)
    {
        double m = frexp(out int e, d);
        return scale(of(bn, (long)Math.ScaleB(m, 53)), e - 53);
    }

    internal static Base2Float inv(int bn, Base2Float a)
    {
        int e = a.e;
        a.e = 0;
        Base2Float r = ofDouble(bn, 1 / toDouble(bn, a));
        for (int bits = 50; bits < 64 * bn; bits *= 2)
        {
            r = add(bn, r, mul(bn, r, sub(bn, of(bn, 1), mul(bn, a, r))));
        }
        return scale(r, -e);
    }

    internal static Base2Float div(int bn, Base2Float a, Base2Float b)
    {
        return mul(bn, a, inv(bn, b));
    }

    // a / 10^k, k from 0 to 19: divw by 10^k with reciprocal multiplies, no divide
    internal static Base2Float divPow10w(int bn, Base2Float a, int k)
    {
        Span<ulong> q = stackalloc ulong[BASE2_FLOAT_WORD_COUNT + 2];
        ulong r = 0;
        for (int i = bn + 1; i >= 0; i--)
        {
            q[i] = udiv128_pow10(out r, r, (i >= 2) ? a.w[i - 2] : 0, k);
        }
        return norm(bn, q, bn + 2, a.e, a.neg);
    }

    /// <summary>a * 10^j</summary>
    internal static Base2Float pow10(int bn, Base2Float a, int j)
    {
        int n = (j < 0) ? -j : j;
        if (n <= 76)
        {
            for (; n > 0; n -= 19)
            {
                int t = (n < 19) ? n : 19;
                a = (j < 0) ? divPow10w(bn, a, t) : mulw(bn, a, p10lo(t));
            }
            return a;
        }
        Base2Float r = of(bn, 1), p = of(bn, 10);
        for (; n > 0; n >>= 1)
        {
            if ((n & 1) != 0)
            {
                r = mul(bn, r, p);
            }
            p = sqr(bn, p);
        }
        return (j < 0) ? div(bn, a, r) : mul(bn, a, r);
    }

    /// <summary>a &gt;= 0</summary>
    internal static Base2Float sqrt(int bn, Base2Float a)
    {
        if (isZero(bn, a))
        {
            return a;
        }
        int half = a.e >> 1;
        a.e &= 1;
        Base2Float r = ofDouble(bn, 1 / Math.Sqrt(toDouble(bn, a)));
        for (int bits = 50; bits < 64 * bn; bits *= 2)
        {
            Base2Float t = sub(bn, of(bn, 1), mul(bn, a, sqr(bn, r)));
            r = add(bn, r, scale(mul(bn, r, t), -1));
        }
        return scale(mul(bn, a, r), half);
    }
}

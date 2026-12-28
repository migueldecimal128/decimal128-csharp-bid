// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Base2Float256, Base2Float384 and Base2Float768: radix-2 floating point whose significand
// is 4, 6 or 12 64-bit words (BN); the number is the significand width in bits. A value is
// (-1)^neg * 0.w * 2^e, with the top bit of w set, or zero, with w all 0; e is an int with no
// fixed range, and there are no subnormals, infinities or NaNs. Not an IEEE 754 format.
// The operations: add, multiply, divide, square root and times a power of ten, each right to a
// few last bits. Used at 256 bits by FixedPointTrig.cs and FixedPointHyperbolic.cs, and at 384
// and 768 by Base2FloatKernel.cs.
//
// Ported from decimal128-c (core/src/Base2FloatBody.h), which ported it from
// decimal128-c-libbid 648b420 (src/bid_wide_impl.h).
//
// In C#: C includes the body once for each width, its W(name) being name_base2Float<bits> and
// Base2Float the number type; here the word count is a type argument (WideWords4, WideWords6,
// WideWords12, inline arrays), Base2Float<TWords> is the C's Base2Float, and
// Base2FloatArithmetic<TWords> holds the functions under the C's names (a class, never
// instantiated, so that the kernel can derive from it and call them by name). The JIT compiles
// each word count on its own, so BN is a constant in each, as in C. The C's word buffers are
// fixed-size locals (WideBuffer, WideProduct), sliced to their C length: a stackalloc of BN
// words would be a dynamic one.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

/// <summary>The words of a Base2Float: BN of them.</summary>
internal interface IWideWords
{
    static abstract int Count { get; }
}

[InlineArray(4)]
internal struct WideWords4 : IWideWords
{
    private ulong w0;

    public static int Count => 4;
}

[InlineArray(6)]
internal struct WideWords6 : IWideWords
{
    private ulong w0;

    public static int Count => 6;
}

[InlineArray(12)]
internal struct WideWords12 : IWideWords
{
    private ulong w0;

    public static int Count => 12;
}

/// <summary>Scratch words for BN + 2 (at most 14) words.</summary>
[InlineArray(14)]
internal struct WideBuffer
{
    private ulong w0;
}

/// <summary>Scratch words for a product of 2 BN (at most 24) words.</summary>
[InlineArray(24)]
internal struct WideProduct
{
    private ulong w0;
}

/// <summary>(-1)^neg * 0.w * 2^e, the top bit of w set, or zero, w all 0 (the C's
/// Base2Float).</summary>
internal struct Base2Float<TWords> where TWords : struct, IWideWords
{
    internal TWords w;
    internal int e;
    internal bool neg;
}

internal abstract class Base2FloatArithmetic<TWords> where TWords : struct, IWideWords
{
    protected static int BN
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TWords.Count;
    }

    // 2^-64, exactly.
    private const double TWO_TO_THE_MINUS_64 = 1.0 / 18446744073709551616.0;

    /// <summary>The BN words of a, least significant first.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<ulong> words(ref Base2Float<TWords> a)
    {
        return MemoryMarshal.CreateSpan(ref Unsafe.As<TWords, ulong>(ref a.w), TWords.Count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool isZero(Base2Float<TWords> a)
    {
        return words(ref a)[BN - 1] == 0;
    }

    /// <summary>The n words of w, at least BN + 1, times 2^(e - 64 n), normalized.</summary>
    internal static Base2Float<TWords> norm(ReadOnlySpan<ulong> w, int n, int e, bool neg)
    {
        Base2Float<TWords> r = default;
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
        Span<ulong> rw = words(ref r);
        for (int i = 0; i < BN; i++)
        {
            ulong hi = (top - i >= 0) ? w[top - i] : 0, lo = (top - i - 1 >= 0) ? w[top - i - 1] : 0;
            rw[BN - 1 - i] = (sh == 0) ? hi : ((hi << sh) | (lo >> (64 - sh)));
        }
        r.e = e - 64 * (n - 1 - top) - sh;
        r.neg = neg;
        return r;
    }

    internal static Base2Float<TWords> of(long v)
    {
        WideBuffer buffer = default;
        Span<ulong> w = ((Span<ulong>)buffer).Slice(0, BN + 1);
        w[BN] = (v < 0) ? 0UL - (ulong)v : (ulong)v;
        return norm(w, BN + 1, 64, v < 0);
    }

    internal static Base2Float<TWords> of128(UInt128 c)
    {
        WideBuffer buffer = default;
        Span<ulong> w = ((Span<ulong>)buffer).Slice(0, BN + 1);
        w[BN] = (ulong)(c >> 64);
        w[BN - 1] = (ulong)c;
        return norm(w, BN + 1, 128, false);
    }

    /// <summary>The top BN of a 12-word constant, times 2^e.</summary>
    internal static Base2Float<TWords> load(ReadOnlySpan<ulong> c, int e)
    {
        Base2Float<TWords> r = default;
        r.e = e;
        Span<ulong> rw = words(ref r);
        for (int i = 0; i < BN; i++)
        {
            rw[i] = c[12 - BN + i];
        }
        return r;
    }

    internal static Base2Float<TWords> mul(Base2Float<TWords> a, Base2Float<TWords> b)
    {
        WideProduct product = default;
        Span<ulong> p = ((Span<ulong>)product).Slice(0, 2 * BN);
        wordsMultiply(p, words(ref a), BN, words(ref b), BN);
        return norm(p, 2 * BN, a.e + b.e, a.neg != b.neg);
    }

    /// <summary>a^2, the same as mul(a, a): the exact square, normalized.</summary>
    internal static Base2Float<TWords> sqr(Base2Float<TWords> a)
    {
        WideProduct product = default;
        Span<ulong> p = ((Span<ulong>)product).Slice(0, 2 * BN);
        wordsSquare(p, words(ref a), BN);
        return norm(p, 2 * BN, 2 * a.e, false);
    }

    internal static Base2Float<TWords> mulw(Base2Float<TWords> a, ulong m)
    {
        WideBuffer buffer = default;
        Span<ulong> p = ((Span<ulong>)buffer).Slice(0, BN + 1);
        wordsMultiply(p, new ReadOnlySpan<ulong>(in m), 1, words(ref a), BN);
        return norm(p, BN + 1, a.e + 64, a.neg);
    }

    internal static Base2Float<TWords> divw(Base2Float<TWords> a, ulong d)
    {
        WideBuffer buffer = default;
        Span<ulong> q = ((Span<ulong>)buffer).Slice(0, BN + 2);
        Span<ulong> aw = words(ref a);
        ulong r = 0;
        for (int i = BN + 1; i >= 0; i--)
        {
            q[i] = MultiPrecisionElementary.divide128By64(r, (i >= 2) ? aw[i - 2] : 0, d, out r);
        }
        return norm(q, BN + 2, a.e, a.neg);
    }

    /// <summary>a / 10^k, k from 0 to 19: divw by 10^k with reciprocal multiplies, no
    /// divide</summary>
    internal static Base2Float<TWords> divPow10w(Base2Float<TWords> a, int k)
    {
        WideBuffer buffer = default;
        Span<ulong> q = ((Span<ulong>)buffer).Slice(0, BN + 2);
        Span<ulong> aw = words(ref a);
        ulong r = 0;
        for (int i = BN + 1; i >= 0; i--)
        {
            q[i] = udiv128_pow10(r, (i >= 2) ? aw[i - 2] : 0, k, out r);
        }
        return norm(q, BN + 2, a.e, a.neg);
    }

    internal static Base2Float<TWords> negate(Base2Float<TWords> a)
    {
        a.neg = !a.neg;
        return a;
    }

    internal static Base2Float<TWords> scale(Base2Float<TWords> a, int n)
    {
        a.e += n;
        return a;
    }

    internal static Base2Float<TWords> add(Base2Float<TWords> a, Base2Float<TWords> b)
    {
        if (isZero(a))
        {
            return b;
        }
        if (isZero(b))
        {
            return a;
        }
        if (a.e < b.e)
        {
            Base2Float<TWords> t = a;
            a = b;
            b = t;
        }
        if (a.e - b.e > 64 * (BN + 1))
        {
            return a;
        }
        WideBuffer xBuffer = default, yBuffer = default, zBuffer = default;
        Span<ulong> x = ((Span<ulong>)xBuffer).Slice(0, BN + 2);
        Span<ulong> y = ((Span<ulong>)yBuffer).Slice(0, BN + 2);
        Span<ulong> z = ((Span<ulong>)zBuffer).Slice(0, BN + 2);
        Span<ulong> aw = words(ref a), bw = words(ref b);
        ulong c = 0;
        for (int i = 0; i < BN; i++)
        {
            x[i + 1] = aw[i];
            y[i + 1] = bw[i];
        }
        wordsShiftRight(z, BN + 2, y, BN + 2, a.e - b.e);
        if (a.neg == b.neg)
        {
            for (int i = 0; i < BN + 2; i++)
            {
                x[i] = add64(x[i], z[i], c, out c);
            }
            return norm(x, BN + 2, a.e + 64, a.neg);
        }
        for (int i = 0; i < BN + 2; i++)
        {
            x[i] = sub64(x[i], z[i], c, out c);
        }
        if (c != 0)
        {
            wordsNegate(x, BN + 2);
        }
        return norm(x, BN + 2, a.e + 64, a.neg != (c != 0));
    }

    internal static Base2Float<TWords> sub(Base2Float<TWords> a, Base2Float<TWords> b)
    {
        return add(a, negate(b));
    }

    /// <summary>For |exponent| below 1000.</summary>
    internal static double toDouble(Base2Float<TWords> a)
    {
        Span<ulong> aw = words(ref a);
        double d = Math.ScaleB((double)aw[BN - 1] + (double)aw[BN - 2] * TWO_TO_THE_MINUS_64, a.e - 64);
        return a.neg ? -d : d;
    }

    /// <summary>C's frexp: m in [0.5, 1) and e with d = m 2^e, or d and 0 for a zero.</summary>
    private static double frexp(double d, out int e)
    {
        if ((d == 0) || !double.IsFinite(d))
        {
            e = 0;
            return d;
        }
        e = Math.ILogB(d) + 1;
        return Math.ScaleB(d, -e);
    }

    internal static Base2Float<TWords> ofDouble(double d)
    {
        double m = frexp(d, out int e);
        return scale(of((long)Math.ScaleB(m, 53)), e - 53);
    }

    internal static Base2Float<TWords> inv(Base2Float<TWords> a)
    {
        int e = a.e;
        a.e = 0;
        Base2Float<TWords> r = ofDouble(1 / toDouble(a));
        for (int bits = 50; bits < 64 * BN; bits *= 2)
        {
            r = add(r, mul(r, sub(of(1), mul(a, r))));
        }
        return scale(r, -e);
    }

    internal static Base2Float<TWords> div(Base2Float<TWords> a, Base2Float<TWords> b)
    {
        return mul(a, inv(b));
    }

    /// <summary>a * 10^j</summary>
    internal static Base2Float<TWords> pow10(Base2Float<TWords> a, int j)
    {
        int n = (j < 0) ? -j : j;
        if (n <= 76)
        {
            for (; n > 0; n -= 19)
            {
                int t = (n < 19) ? n : 19;
                a = (j < 0) ? divPow10w(a, t) : mulw(a, p10lo(t));
            }
            return a;
        }
        Base2Float<TWords> r = of(1), p = of(10);
        for (; n > 0; n >>= 1)
        {
            if ((n & 1) != 0)
            {
                r = mul(r, p);
            }
            p = sqr(p);
        }
        return (j < 0) ? div(a, r) : mul(a, r);
    }

    /// <summary>a >= 0</summary>
    internal static Base2Float<TWords> sqrt(Base2Float<TWords> a)
    {
        if (isZero(a))
        {
            return a;
        }
        int half = a.e >> 1;
        a.e &= 1;
        Base2Float<TWords> r = ofDouble(1 / Math.Sqrt(toDouble(a)));
        for (int bits = 50; bits < 64 * BN; bits *= 2)
        {
            Base2Float<TWords> t = sub(of(1), mul(a, sqr(r)));
            r = add(r, scale(mul(r, t), -1));
        }
        return scale(mul(a, r), half);
    }
}

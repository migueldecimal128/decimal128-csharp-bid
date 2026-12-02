// The reciprocals of 10^j, j in [1, 76] (recip10_128_m / recip10_128_s, in
// PrimitiveTables), for the ties-to-even roundings that divide a wide value by a power of
// ten in one multiply (d128_multiply_tte, d128_add_tte, d128_fma_tte;
// GoUbdKernelGapWorkOrder.md L1, L5, FMA).
//
// The division by d = 10^j (1 <= j <= 76) is by a reciprocal. With l = bitLen(d) - 1,
// s = max(l - 6, 0) and m = floor(2^(128+s) / d), for a dividend p < d * 2^120 and
// a = floor(p / 2^s), the estimate qe = floor(a * m / 2^128) is q = floor(p / d) or
// q - 1:
//   - a < 2^127: for s = l - 6, a < d * 2^(120-s) < 2^(l+1+120-l+6); for s = 0,
//     d <= 100 < 2^7 and a = p < 2^127.
//   - m < 2^125, since m <= 2^(128+s) / 2^l.
//   - qe <= p / d, since a <= p / 2^s and m <= 2^(128+s) / d.
//   - p / d - a * m / 2^128 < (a + m + 1) / 2^128 < 1, so q < qe + 2.
// For j <= 34 the remainder p - qe * d is in [0, 2d), below 2^128 (2 * 10^34 < 2^115),
// so it is exact from the low 128 bits alone, and one comparison with d corrects qe.
// Past j = 34 (divRemPow10_256) the divisor and the remainder take four words; the
// bound on m and the proof are unchanged. The quotients here are below
// 10^34 + 1 < 2^120, inside the bound.
//
// mul64/add64/sub64 are Go's bits.Mul64/Add64/Sub64, so the ties-to-even kernels read
// as the Go reference does.
//
// In C#: the helpers are AggressiveInlining: Go writes them into their callers by hand
// (its inliner stops at cost 80); C# keeps them shared (WorkOrder section 5). A helper
// that returns several words in Swift returns the first and the rest through out
// parameters, named as Swift's tuple fields. shl64 / shr64 give 0 for a shift by 64, as
// Go's shifts do (C#'s mask the count).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class FinalizeTte
{
    // csharp-bid: the kernels are the UBD-form ports' (C#, decimal128-csharp), run on a
    // UBD-form high word [qExp:14 | sign:1 | coeffHi:49] decoded from an admitted operand.
    // An operand is admitted when it is a plain canonical finite: not the 11-steering
    // form (specials and the large-coefficient encoding, which is non-canonical) and a
    // coefficient below 10^34 (a non-canonical one is a zero, IEEE 754-2019 3.5.2).
    // Everything else goes to the general path with the operands as given.
    internal const long TTE_HI49 = (1L << 49) - 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool admit(d128 x)
    {
        ulong h = (ulong)x.bidHi64;
        ulong c1 = h & (ulong)TTE_HI49;
        return ((h >> 61) & 3) != 3
            && (c1 < (ulong)pow10_128_dw1(34) || (c1 == (ulong)pow10_128_dw1(34) && (ulong)x.bidLo64 < (ulong)pow10_128_dw0(34)));
    }

    /// <summary>The UBD-form high word of an admitted operand's BID high word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long ubdHi(long bidHi)
    {
        long e = (long)(((ulong)bidHi >> 49) & 0x3FFF) - 6176;
        return (e << 50) | ((long)((ulong)bidHi >> 63) << 49) | (bidHi & TTE_HI49);
    }

    /// <summary>The BID128 value of a UBD-form result (lo, uh), uh's exponent in range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 fromUbd(long lo, long uh)
    {
        return new d128(lo, (((uh >> 49) & 1) << 63) | (((uh >> 50) + 6176) << 49) | (uh & TTE_HI49));
    }

    /// <summary>A kernel's result from its two words, verified canonical.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 canonical_tte(long lo, long hi)
    {
        d128 r = new d128(lo, hi);
        verify("", d128.d128_isCanonical(r));
        return r;
    }

    /// <summary>a * b as (hi, lo): Go's bits.Mul64.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong mul64(ulong a, ulong b, out ulong lo)
    {
        return Math.BigMul(a, b, out lo);
    }

    /// <summary>a + b + c and its carry: Go's bits.Add64, c in {0, 1}.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong add64(ulong a, ulong b, ulong c, out ulong carry)
    {
        ulong s1 = a + b;
        ulong s2 = s1 + c;
        carry = (s1 < a ? 1UL : 0UL) | (s2 < s1 ? 1UL : 0UL);
        return s2;
    }

    /// <summary>a - b - c and its borrow: Go's bits.Sub64, c in {0, 1}.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong sub64(ulong a, ulong b, ulong c, out ulong borrow)
    {
        ulong d1 = a - b;
        ulong d2 = d1 - c;
        borrow = (a < b ? 1UL : 0UL) | (d1 < c ? 1UL : 0UL);
        return d2;
    }

    /// <summary>The number of significant bits of w (0 for 0): Go's bits.Len64.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int bitLen_u64(ulong w)
    {
        return 64 - System.Numerics.BitOperations.LeadingZeroCount(w);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong shl64(ulong x, int n)
    {
        return (n >= 64) ? 0UL : x << n;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong shr64(ulong x, int n)
    {
        return (n >= 64) ? 0UL : x >> n;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong p10lo(int p)
    {
        return (ulong)pow10_128_dw0(p);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong p10hi(int p)
    {
        return (ulong)pow10_128_dw1(p);
    }

    /// <summary>pow10_4 returns 10^t, t in [0, 77], as four words.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void pow10_4(int t, out ulong w0, out ulong w1, out ulong w2, out ulong w3)
    {
        if (t <= 38)
        {
            w0 = p10lo(t);
            w1 = p10hi(t);
            w2 = 0;
            w3 = 0;
            return;
        }
        w0 = (ulong)pow10_256_dw0(t - 39);
        w1 = (ulong)pow10_256_dw1(t - 39);
        w2 = (ulong)pow10_256_dw2(t - 39);
        w3 = (ulong)pow10_256_dw3(t - 39);
    }

    /// <summary>digitLen_u128 is the number of decimal digits of (hi:lo) (0 for 0): the
    /// estimate from the bit length is the count or one short, and it is short exactly
    /// when the value less 10^t does not borrow. No data-dependent branch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int digitLen_u128(ulong lo, ulong hi)
    {
        int n = (hi != 0) ? 64 + bitLen_u64(hi) : bitLen_u64(lo);
        int t = (n * 1233) >> 12;
        sub64(lo, p10lo(t), 0, out ulong b);
        sub64(hi, p10hi(t), b, out b);
        return t + 1 - (int)b;
    }

    /// <summary>digitLen_u256 is the number of decimal digits of (p3:p2:p1:p0), at most 77
    /// (0 for 0): the estimate from the bit length is the count or one short, and it is
    /// short exactly when the value less 10^t does not borrow. The bit length is taken by
    /// selects: the values of one band vary in which word is the top one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int digitLen_u256(ulong p0, ulong p1, ulong p2, ulong p3)
    {
        int n = bitLen_u64(p0);
        n = (p1 != 0) ? 64 + bitLen_u64(p1) : n;
        n = (p2 != 0) ? 128 + bitLen_u64(p2) : n;
        n = (p3 != 0) ? 192 + bitLen_u64(p3) : n;
        int t = (n * 1233) >> 12;
        pow10_4(t, out ulong w0, out ulong w1, out ulong w2, out ulong w3);
        sub64(p0, w0, 0, out ulong b);
        sub64(p1, w1, b, out b);
        sub64(p2, w2, b, out b);
        sub64(p3, w3, b, out b);
        return t + 1 - (int)b;
    }

    /// <summary>divRemPow10_recip128 returns (hi:lo) / 10^j and its remainder, for j in
    /// [1, 34] and a quotient below 2^120, by the reciprocal above and one correction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void divRemPow10_recip128(ulong lo, ulong hi, int j,
                                              out ulong q0, out ulong q1, out ulong r0, out ulong r1)
    {
        ulong d0 = p10lo(j), d1 = p10hi(j);
        int s = recip10_128_s(j & 63);
        int sh = s & 63;
        ulong a0 = (lo >> sh) | shl64(hi, 64 - sh);
        ulong a1 = hi >> sh;
        if (s >= 64)
        {
            a0 = hi >> sh;
            a1 = 0;
        }
        ulong m0 = recip10_128_m((j << 1) & 127);
        ulong m1 = recip10_128_m(((j << 1) | 1) & 127);
        ulong h00 = mul64(a0, m0, out _);
        ulong h01 = mul64(a0, m1, out ulong l01);
        ulong h10 = mul64(a1, m0, out ulong l10);
        ulong h11 = mul64(a1, m1, out ulong l11);
        ulong mid = add64(h00, l01, 0, out ulong c1);
        add64(mid, l10, 0, out ulong c2);
        q0 = add64(h01, h10, c1, out c1);
        q0 = add64(q0, l11, c2, out c2);
        q1 = h11 + c1 + c2;
        ulong rh = mul64(q0, d0, out ulong rl);
        rh += q0 * d1 + q1 * d0;
        r0 = sub64(lo, rl, 0, out ulong c);
        r1 = sub64(hi, rh, c, out _);
        sub64(r0, d0, 0, out ulong lt);
        sub64(r1, d1, lt, out lt);
        ulong ge = lt ^ 1; // 1 when the remainder reaches d
        q0 = add64(q0, ge, 0, out c);
        q1 += c;
        r0 = sub64(r0, d0 & (0 - ge), 0, out c);
        r1 = sub64(r1, d1 & (0 - ge), c, out _);
    }

    /// <summary>divRemPow10_256 returns (p3:p2:p1:p0) / 10^j and the remainder, for j in
    /// [1, 76] and a quotient below 2^120: the reciprocal above, with the divisor and the
    /// remainder in four words, and one correction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void divRemPow10_256(ulong p0, ulong p1, ulong p2, ulong p3, int j,
                                         out ulong q0, out ulong q1, out ulong r0, out ulong r1,
                                         out ulong r2, out ulong r3)
    {
        pow10_4(j, out ulong d0, out ulong d1, out ulong d2, out ulong d3);
        // a = p >> s, below 2^127: words w and w + 1 of p shifted by sh (s < 248, so
        // w <= 3; the words past p3 are zero).
        int s = recip10_128_s(j & 127);
        int w = s >> 6, sh = s & 63;
        ulong uw0 = (w == 0) ? p0 : (w == 1) ? p1 : (w == 2) ? p2 : p3;
        ulong uw1 = (w == 0) ? p1 : (w == 1) ? p2 : (w == 2) ? p3 : 0;
        ulong uw2 = (w == 0) ? p2 : (w == 1) ? p3 : 0;
        ulong a0 = (uw0 >> sh) | shl64(uw1, 64 - sh);
        ulong a1 = (uw1 >> sh) | shl64(uw2, 64 - sh);
        ulong m0 = recip10_128_m((j << 1) & 255);
        ulong m1 = recip10_128_m(((j << 1) | 1) & 255);
        ulong h00 = mul64(a0, m0, out _);
        ulong h01 = mul64(a0, m1, out ulong l01);
        ulong h10 = mul64(a1, m0, out ulong l10);
        ulong h11 = mul64(a1, m1, out ulong l11);
        ulong mid = add64(h00, l01, 0, out ulong c1);
        add64(mid, l10, 0, out ulong c2);
        q0 = add64(h01, h10, c1, out c1);
        q0 = add64(q0, l11, c2, out c2);
        q1 = h11 + c1 + c2;
        // r = p - q * d, modulo 2^256.
        ulong t1 = mul64(q0, d0, out ulong t0);
        ulong g1 = mul64(q0, d1, out ulong f1);
        ulong g2 = mul64(q0, d2, out ulong f2);
        ulong e1 = mul64(q1, d0, out ulong k1);
        ulong e2 = mul64(q1, d1, out ulong k2);
        ulong x1 = add64(t1, f1, 0, out ulong c);
        ulong x2 = add64(g1, f2, c, out ulong c3);
        ulong x3 = g2 + q0 * d3 + c3;
        x1 = add64(x1, k1, 0, out c);
        x2 = add64(x2, e1, c, out c3);
        x3 += c3;
        x2 = add64(x2, k2, 0, out c);
        x3 += e2 + q1 * d2 + c;
        r0 = sub64(p0, t0, 0, out c);
        r1 = sub64(p1, x1, c, out c);
        r2 = sub64(p2, x2, c, out c);
        r3 = sub64(p3, x3, c, out _);
        sub64(r0, d0, 0, out ulong lt);
        sub64(r1, d1, lt, out lt);
        sub64(r2, d2, lt, out lt);
        sub64(r3, d3, lt, out lt);
        ulong ge = lt ^ 1; // 1 when the remainder reaches d
        q0 = add64(q0, ge, 0, out c);
        q1 += c;
        ulong mask = 0 - ge;
        r0 = sub64(r0, d0 & mask, 0, out c);
        r1 = sub64(r1, d1 & mask, c, out c);
        r2 = sub64(r2, d2 & mask, c, out c);
        r3 = sub64(r3, d3 & mask, c, out _);
    }
}

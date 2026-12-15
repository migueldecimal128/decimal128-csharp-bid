// U320 multiplies, for the other U320 helpers (written for D48; nothing else in the
// library uses them now). In every port but Zig, each product is written
// out as 64x64 -> 128 limb products in comba (column) order into an accumulator wide
// enough that a column sum never loses a carry -- the shape of mul512_256x256
// (DivPow10RecipMul256).
//
// In C#: the products are Math.BigMul (umulh on arm64), into a three-ulong column
// accumulator (macCol320, DivPow10RecipMul256's macCol512). UInt128's * is never used:
// it is a software routine. The comba bodies are emitted by gen_recipmul320.py's
// csharp_comba, as the fixed-k kernels' are.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class U320Mul
{
    // acc0:acc1:acc2 += a * b.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void macCol320(ulong a, ulong b, ref ulong acc0, ref ulong acc1, ref ulong acc2)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        ulong sum0 = acc0 + lo;
        ulong c = (sum0 < acc0) ? 1UL : 0UL;
        ulong sum1 = acc1 + hi;
        ulong carry1 = (sum1 < acc1) ? 1UL : 0UL;
        ulong nextSum1 = sum1 + c;
        ulong cOut = carry1 + ((nextSum1 < sum1) ? 1UL : 0UL);
        acc0 = sum0;
        acc1 = nextSum1;
        acc2 += cOut;
    }

    // x * y for two 48-digit coefficients (each < 2^160, so the product is < 2^320): the
    // 3x3 comba, nine limb products.
    public static U320 mul_320_192x192(U192 x, U192 y)
    {
        ulong a0 = (ulong)x.dw0, a1 = (ulong)x.dw1, a2 = (ulong)x.dw2;
        ulong b0 = (ulong)y.dw0, b1 = (ulong)y.dw1, b2 = (ulong)y.dw2;
        ulong acc0 = 0UL;
        ulong acc1 = 0UL;
        ulong acc2 = 0UL;
        // column 0
        macCol320(a0, b0, ref acc0, ref acc1, ref acc2);
        ulong r0 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 1
        macCol320(a0, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b0, ref acc0, ref acc1, ref acc2);
        ulong r1 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 2
        macCol320(a0, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b0, ref acc0, ref acc1, ref acc2);
        ulong r2 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 3
        macCol320(a1, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b1, ref acc0, ref acc1, ref acc2);
        ulong r3 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 4
        macCol320(a2, b2, ref acc0, ref acc1, ref acc2);
        ulong r4 = acc0;
        ulong r5 = acc1;
        verify("mul_320_192x192 overflow", r5 == 0UL);
        return new U320((long)r0, (long)r1, (long)r2, (long)r3, (long)r4);
    }

    // The full 640-bit product x * y as (lo, hi) halves: the 5x5 comba, 25 limb
    // products. The recipmul divPow10 kernel's reciprocal multiply.
    public static U640 mulWide_640_320x320(U320 x, U320 y)
    {
        ulong a0 = (ulong)x.dw0, a1 = (ulong)x.dw1, a2 = (ulong)x.dw2, a3 = (ulong)x.dw3, a4 = (ulong)x.dw4;
        ulong b0 = (ulong)y.dw0, b1 = (ulong)y.dw1, b2 = (ulong)y.dw2, b3 = (ulong)y.dw3, b4 = (ulong)y.dw4;
        ulong acc0 = 0UL;
        ulong acc1 = 0UL;
        ulong acc2 = 0UL;
        // column 0
        macCol320(a0, b0, ref acc0, ref acc1, ref acc2);
        ulong r0 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 1
        macCol320(a0, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b0, ref acc0, ref acc1, ref acc2);
        ulong r1 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 2
        macCol320(a0, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b0, ref acc0, ref acc1, ref acc2);
        ulong r2 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 3
        macCol320(a0, b3, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a3, b0, ref acc0, ref acc1, ref acc2);
        ulong r3 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 4
        macCol320(a0, b4, ref acc0, ref acc1, ref acc2);
        macCol320(a1, b3, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a3, b1, ref acc0, ref acc1, ref acc2);
        macCol320(a4, b0, ref acc0, ref acc1, ref acc2);
        ulong r4 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 5
        macCol320(a1, b4, ref acc0, ref acc1, ref acc2);
        macCol320(a2, b3, ref acc0, ref acc1, ref acc2);
        macCol320(a3, b2, ref acc0, ref acc1, ref acc2);
        macCol320(a4, b1, ref acc0, ref acc1, ref acc2);
        ulong r5 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 6
        macCol320(a2, b4, ref acc0, ref acc1, ref acc2);
        macCol320(a3, b3, ref acc0, ref acc1, ref acc2);
        macCol320(a4, b2, ref acc0, ref acc1, ref acc2);
        ulong r6 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 7
        macCol320(a3, b4, ref acc0, ref acc1, ref acc2);
        macCol320(a4, b3, ref acc0, ref acc1, ref acc2);
        ulong r7 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 8
        macCol320(a4, b4, ref acc0, ref acc1, ref acc2);
        ulong r8 = acc0;
        ulong r9 = acc1;
        return new U640(new U320((long)r0, (long)r1, (long)r2, (long)r3, (long)r4),
                        new U320((long)r5, (long)r6, (long)r7, (long)r8, (long)r9));
    }

    // ----- Width-aware multiply by 10^k (Swift D-4) -----

    // x * 10^k, 0 <= k <= 96; the product must fit 320 bits.
    //
    // 10^k is read at its own width, never built as a five-limb value: 1 limb for
    // k <= 19 (10^19 < 2^64), 2 for k <= 38 (region A), 3 for k <= 57 (10^57 <
    // 2^192; region B's top dword is zero), 4 for k <= 77 (region B), 5 for
    // 78..96 (region C). Only x's nonzero limbs take part, so a three-limb 48-digit
    // coefficient times 10^k (k <= 19) costs three limb products, not fifteen.
    // Region B's zero low dword for k >= 64 is part of the value (2^64 divides
    // 10^k), not padding, and is not special-cased.
    public static U320 mulPow10_320(U320 x, int k)
    {
        verify("", (k >= 0) && (k <= 96));
        if (k == 0)
        {
            return x;
        }
        // A three-limb x (every 48-digit coefficient) times a three-limb 10^k (k <= 57):
        // the straight-line 3x3 product (Go's Phase 5 option A, as Java / Kotlin).
        if (((x.dw3 | x.dw4) == 0L) && (k <= 57))
        {
            U192 x3 = new U192(x.dw0, x.dw1, x.dw2);
            if (k <= 38)
            {
                return mul_320_192x192(x3, new U192(pow10_128_dw0(k), pow10_128_dw1(k), 0L));
            }
            int j = k - 39;
            return mul_320_192x192(x3, new U192(pow10_256_dw0(j), pow10_256_dw1(j), pow10_256_dw2(j)));
        }
        if (k <= 38)
        {
            return mulTrunc_320(x, pow10_128_dw0(k), pow10_128_dw1(k), 0L, 0L, 0L, (k <= 19) ? 1 : 2);
        }
        if (k <= 77)
        {
            int j = k - 39;
            return mulTrunc_320(x, pow10_256_dw0(j), pow10_256_dw1(j), pow10_256_dw2(j), pow10_256_dw3(j), 0L,
                                (k <= 57) ? 3 : 4);
        }
        int i = k - 78;
        return mulTrunc_320(x, pow10_320_dw0(i), pow10_320_dw1(i), pow10_320_dw2(i), pow10_320_dw3(i),
                            pow10_320_dw4(i), 5);
    }

    // x * m for an mLen-limb m, the product known to fit 320 bits: operand-scanning
    // schoolbook over x's nonzero limbs and m's limbs only.
    private static U320 mulTrunc_320(U320 x, long m0, long m1, long m2, long m3, long m4, int mLen)
    {
        Span<ulong> a = stackalloc ulong[5] { (ulong)x.dw0, (ulong)x.dw1, (ulong)x.dw2, (ulong)x.dw3, (ulong)x.dw4 };
        Span<ulong> m = stackalloc ulong[5] { (ulong)m0, (ulong)m1, (ulong)m2, (ulong)m3, (ulong)m4 };
        int xLen = U320.limbLen_320(x);
        verify("mulPow10_320 overflow", (xLen == 0) || (xLen + mLen <= 6));
        Span<ulong> r = stackalloc ulong[5] { 0UL, 0UL, 0UL, 0UL, 0UL };
        int i = 0;
        while (i < xLen)
        {
            ulong carry = 0UL;
            int j = 0;
            while ((j < mLen) && (i + j < 5))
            {
                ulong hi = Math.BigMul(a[i], m[j], out ulong lo);
                ulong s1 = lo + r[i + j];
                ulong s2 = s1 + carry;
                r[i + j] = s2;
                carry = hi + ((s1 < lo) ? 1UL : 0UL) + ((s2 < s1) ? 1UL : 0UL);
                j += 1;
            }
            if (i + mLen < 5)
            {
                r[i + mLen] = carry;
            }
            else
            {
                verify("mulPow10_320 overflow", carry == 0UL);
            }
            i += 1;
        }
        return new U320((long)r[0], (long)r[1], (long)r[2], (long)r[3], (long)r[4]);
    }

    // x * y for a one-limb y; the product must fit 320 bits (exp's range
    // reduction n * ln10).
    public static U320 mul_320_320x64(U320 x, long y)
    {
        return mulTrunc_320(x, y, 0L, 0L, 0L, 0L, (y == 0L) ? 0 : 1);
    }
}

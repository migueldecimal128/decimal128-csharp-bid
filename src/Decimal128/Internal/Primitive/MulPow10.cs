// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The mulPow10 family (PrimitiveLayer.md D4): multiply by 10^pow10, table-driven over
// the POW10 store (10^0..10^38 as two-dword entries, 10^39..10^77 as four-dword
// entries read through pow10_256_dw0..3), dispatching by result width and operand
// magnitude, and trapping where the result must fit. The Int exponent operand is
// implied by the op name.
//
// In C#: the multiplies call the specialized U256Mul and U128Arith multipliers.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class MulPow10
{
    // Returns the low 128 bits of `x * 10^pow10` (wrapping).
    internal static U128 mulPow10_128_128(long xDw0, long xDw1, int pow10)
    {
        return mul_128_128x128(xDw0, xDw1, pow10_128_dw0(pow10), pow10_128_dw1(pow10));
    }

    // Returns `x * 10^pow10` as a U256, trapping where the result must fit.
    internal static U256 mulPow10_256_128(long xDw0, long xDw1, int pow10)
    {
        if (pow10 <= 38)
        {
            return mul_256_128x128(xDw0, xDw1, pow10_128_dw0(pow10), pow10_128_dw1(pow10));
        }
        demand("mulPow10: pow10 exceeds maximum of 77", pow10 <= 77);
        int b = pow10 - 39;
        return mul_256_256x128(pow10_256_dw0(b), pow10_256_dw1(b), pow10_256_dw2(b), pow10_256_dw3(b), xDw0, xDw1);
    }

    // Returns `x * 10^pow10`, trapping where the result must fit.
    internal static U256 mulPow10_256_256(long xDw0, long xDw1, long xDw2, long xDw3, int pow10)
    {
        if (pow10 <= 0)
        {
            demand("", pow10 >= 0);
            return new U256(xDw0, xDw1, xDw2, xDw3);
        }
        bool hiZero = (xDw2 | xDw3) == 0;
        if (pow10 <= 19)
        {
            ulong p64 = (ulong)pow10_128_dw0(pow10);
            if (hiZero)
            {
                return mul_256_128x64(new U128(U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value), p64);
            }
            return mul_256_256x64(xDw0, xDw1, xDw2, xDw3, (long)p64);
        }
        if (pow10 <= 38)
        {
            if (hiZero)
            {
                return mul_256_128x128(xDw0, xDw1, pow10_128_dw0(pow10), pow10_128_dw1(pow10));
            }
            return mul_256_256x128(xDw0, xDw1, xDw2, xDw3, pow10_128_dw0(pow10), pow10_128_dw1(pow10));
        }
        demand("mulPow10: pow10 exceeds maximum of 77", pow10 <= 77);
        int b = pow10 - 39;
        long pd0 = pow10_256_dw0(b);
        long pd1 = pow10_256_dw1(b);
        long pd2 = pow10_256_dw2(b);
        long pd3 = pow10_256_dw3(b);
        if (hiZero)
        {
            if (xDw1 == 0)
            {
                return mul_256_256x64(pd0, pd1, pd2, pd3, xDw0);
            }
            return mul_256_256x128(pd0, pd1, pd2, pd3, xDw0, xDw1);
        }
        return mul_256_256x256(xDw0, xDw1, xDw2, xDw3, pd0, pd1, pd2, pd3);
    }

    // Returns `x * 10^pow10 + addend`, interleaving the limb products with
    // the addend's carry chain. Preconditions: pow10 in [0, 19], result
    // fits 77 digits.
    internal static U256 fusedMulPow10Add_256_256x64(U256 x, int pow10, ulong addend)
    {
        demand("fusedMulPow10Add: pow10 outside [0, 19]", pow10 >= 0 && pow10 <= 19);
        demand("overflows 77 digits", x.digitLen() + pow10 <= 77);
        ulong y = (ulong)pow10_128_dw0(pow10);

        ulong a0 = (ulong)x.dw0;
        ulong a1 = (ulong)x.dw1;
        ulong a2 = (ulong)x.dw2;
        ulong a3 = (ulong)x.dw3;

        ulong h0 = Math.BigMul(a0, y, out ulong l0);
        ulong h1 = Math.BigMul(a1, y, out ulong l1);
        ulong h2 = Math.BigMul(a2, y, out ulong l2);
        ulong h3 = Math.BigMul(a3, y, out ulong l3);
        verify("", h3 == 0);

        // r0, c0 := bits.Add64(l0, addend, 0)
        ulong r0 = l0 + addend;
        ulong c0 = (r0 < l0) ? 1UL : 0UL;

        // r1t, c1a := bits.Add64(h0, l1, 0)
        ulong r1t = h0 + l1;
        ulong c1a = (r1t < h0) ? 1UL : 0UL;
        // r1, c1b := bits.Add64(r1t, c0, 0)
        ulong r1 = r1t + c0;
        ulong c1b = (r1 < r1t) ? 1UL : 0UL;
        ulong c1 = c1a + c1b;

        // r2t, c2a := bits.Add64(h1, l2, 0)
        ulong r2t = h1 + l2;
        ulong c2a = (r2t < h1) ? 1UL : 0UL;
        // r2, c2b := bits.Add64(r2t, c1, 0)
        ulong r2 = r2t + c1;
        ulong c2b = (r2 < r2t) ? 1UL : 0UL;
        ulong c2 = c2a + c2b;

        // r3t, c3a := bits.Add64(h2, l3, 0)
        ulong r3t = h2 + l3;
        ulong c3a = (r3t < h2) ? 1UL : 0UL;
        // r3, c3b := bits.Add64(r3t, c2, 0)
        ulong r3 = r3t + c2;
        ulong c3b = (r3 < r3t) ? 1UL : 0UL;

        verify("", c3a == 0 && c3b == 0);

        return new U256((long)r0, (long)r1, (long)r2, (long)r3);
    }
}

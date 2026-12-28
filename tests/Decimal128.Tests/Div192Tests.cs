// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// divRem_q128r64_192x64 (PrimitiveLayer.md D54) against a BigInteger oracle, and
// the one-word-divisor branch of u256DivRem_128 / u256DivResidue_128 against the
// old full-quotient path (u256DivRem128 + 128-bit residue) that sqrt keeps.

using System.Numerics;
using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class Div192Tests
{
    private ulong rng = 0x0D54_D54D_54D5_4D54UL;

    private ulong NextRand()
    {
        rng ^= rng << 13;
        rng ^= rng >> 7;
        rng ^= rng << 17;
        return rng;
    }

    private static BigInteger Big(ulong x0, ulong x1, ulong x2) =>
        ((BigInteger)x2 << 128) | ((BigInteger)x1 << 64) | x0;

    // Round-trip oracle: q*y + r == x and 0 <= r < y uniquely determine (q, r).
    private static void CheckPrimitive(ulong x0, ulong x1, ulong x2, ulong y)
    {
        quot128Rem64 qr = U128DivRem.divRem_q128r64_192x64((long)x0, (long)x1, (long)x2, (long)y);
        BigInteger q = Big((ulong)qr.quotDw0, (ulong)qr.quotDw1, 0);
        BigInteger r = (ulong)qr.remDw0;
        Assert.True(q * y + r == Big(x0, x1, x2) && r < y,
            $"divRem_q128r64_192x64({x2:x16}:{x1:x16}:{x0:x16} / {y:x16}) round-trip fails");
    }

    // New one-word branch vs the old full-quotient path: identical q, r, residue.
    private static void CheckDifferential(ulong x0, ulong x1, ulong x2, ulong y)
    {
        U256 x = new U256((long)x0, (long)x1, (long)x2, 0);
        U128 d = U128Arith.fromLoHi_128_64x64((long)y, 0);
        quot256Rem128 old = U256Div.u256DivRem128(x, d);
        Residue oldRes = ResidueClassify.residueFromRemainderDivisor_128(old.remDw0, old.remDw1, d.dw0, d.dw1);
        quot128Rem128 got = U256Div.u256DivRem_128(x, d);
        Assert.True(got.quotDw0 == old.quotDw0 && got.quotDw1 == old.quotDw1 && old.quotDw2 == 0
            && old.quotDw3 == 0 && got.remDw0 == old.remDw0 && got.remDw1 == old.remDw1,
            $"u256DivRem_128 differs from old path (y={y:x16})");
        quot128Residue gr = U256Div.u256DivResidue_128(x, d);
        Assert.True(gr.quotDw0 == old.quotDw0 && gr.quotDw1 == old.quotDw1 && gr.residue == oldRes,
            $"u256DivResidue_128 differs from old path (y={y:x16})");
    }

    // Random (x2, y) with x2 <u y, the primitive's precondition.
    private (ulong, ulong, ulong, ulong) RandCase()
    {
        int bits = 1 + (int)(NextRand() % 64);
        ulong uy = NextRand() >> (64 - bits);
        if (uy < 2)
        {
            uy = 2;
        }
        ulong x0 = NextRand();
        ulong x1 = NextRand();
        ulong x2 = NextRand() % uy;
        return (x0, x1, x2, uy);
    }

    // Decimal digit count of the 128-bit value (c1:c0); 0 for zero.
    private static int DigitLen(ulong c0, ulong c1)
    {
        int n = 0;
        while (c0 != 0 || c1 != 0)
        {
            quot128Rem64 qr = U128DivRem.divRem_q128r64_128x64((long)c0, (long)c1, 10);
            c0 = (ulong)qr.quotDw0;
            c1 = (ulong)qr.quotDw1;
            n++;
        }
        return n;
    }

    [Fact]
    public void Div192()
    {
        const ulong m = ulong.MaxValue;
        ulong[] ys = { 1, 2, 3, 10, 0xFFFF, 0x10000, 0xFFFF_FFFF, 0x1_0000_0000,
            1UL << 62, 1UL << 63, m, 999_999_999_999_999_999UL, 1_000_000_000_000_000_000UL };
        (ulong, ulong)[] lows = { (0, 0), (m, m), (1, 0), (m, 0), (0, m) };
        foreach (ulong y in ys)
        {
            foreach (ulong x2 in new ulong[] { 0, 1, y / 2, y - 1 })
            {
                if (x2 >= y)
                {
                    continue;
                }
                foreach (var lo in lows)
                {
                    CheckPrimitive(lo.Item1, lo.Item2, x2, y);
                    CheckDifferential(lo.Item1, lo.Item2, x2, y);
                }
            }
        }
        for (int i = 0; i < 500_000; i++)
        {
            var (x0, x1, x2, y) = RandCase();
            CheckPrimitive(x0, x1, x2, y);
            CheckDifferential(x0, x1, x2, y);
        }
        // The d128 divide's own inputs: a coefficient of dx digits scaled by 10^k
        // over every one-word divisor width dy (1..19 digits), k making the
        // quotient 34-35 digits (the WD scaled path).
        for (int i = 0; i < 200_000; i++)
        {
            int dy = 1 + (int)(NextRand() % 19);
            int dx = 1 + (int)(NextRand() % 34);
            ulong lo = (ulong)PrimitiveTables.pow10_128_dw0(dy - 1);
            ulong y = lo + NextRand() % ((ulong)PrimitiveTables.pow10_128_dw0(dy) - lo);
            ulong c0 = NextRand();
            ulong c1 = NextRand() >> 15;
            while (DigitLen(c0, c1) > dx)
            {
                c0 = (c0 >> 3) | (c1 << 61);
                c1 >>= 3;
            }
            if (c0 == 0 && c1 == 0)
            {
                continue;
            }
            int k = 34 - (DigitLen(c0, c1) - dy);
            U256 x = MulPow10.mulPow10_256_128((long)c0, (long)c1, k);
            Assert.True(x.dw3 == 0, $"scaled dividend exceeds 192 bits (dx={dx} dy={dy} k={k})");
            CheckDifferential((ulong)x.dw0, (ulong)x.dw1, (ulong)x.dw2, y);
        }
    }
}

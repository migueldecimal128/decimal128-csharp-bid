// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Conformance for divPow10_q128res_192_recipmul (the 3x3 narrowed kernel: x/10^k
// when A = x>>(k-1) < 2^191, pow10 1..77 -> 128-bit quotient;
// DivPow10RecipMul192WorkOrder.md), checked against System.Numerics.BigInteger
// AND -- PRIMARY -- against the 4x4 divPow10_q128res_256_recipmul (bit-identical).
// Domain: x < 2^256, q = x/10^k < 2^128, AND the 3x3 gate A < 2^191 (x < 2^(190+k)).

using System.Numerics;
using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class DivPow10RecipMul192Tests
{
    private static readonly BigInteger TWO128 = BigInteger.One << 128;
    private static readonly BigInteger TWO256 = BigInteger.One << 256;
    private static readonly BigInteger TWO191 = BigInteger.One << 191;

    private static U256 ToU256(BigInteger x)
    {
        ulong dw0 = (ulong)(x & ulong.MaxValue);
        ulong dw1 = (ulong)((x >> 64) & ulong.MaxValue);
        ulong dw2 = (ulong)((x >> 128) & ulong.MaxValue);
        ulong dw3 = (ulong)((x >> 192) & ulong.MaxValue);
        return new U256((long)dw0, (long)dw1, (long)dw2, (long)dw3);
    }

    private static BigInteger U128Of(long dw0, long dw1) => ((BigInteger)(ulong)dw1 << 64) | (ulong)dw0;

    private static Residue ExpectedResidue(BigInteger r, BigInteger div)
    {
        if (r.IsZero)
        {
            return Residue.RESIDUE_EXACT;
        }
        int c = (r << 1).CompareTo(div);
        return c < 0 ? Residue.RESIDUE_LT_HALF : (c == 0 ? Residue.RESIDUE_HALF : Residue.RESIDUE_GT_HALF);
    }

    private static bool AFits191(BigInteger x, int k) => (x >> (k - 1)) < TWO191;

    // xCap = min(2^256-1, 10^k*2^128-1, 2^(190+k)-1).
    private static BigInteger XCap(BigInteger tenK, int k)
    {
        BigInteger cap = TWO256 - 1;
        BigInteger byQuot = tenK * TWO128 - 1;
        if (byQuot < cap)
        {
            cap = byQuot;
        }
        BigInteger byA = (BigInteger.One << (190 + k)) - 1;
        if (byA < cap)
        {
            cap = byA;
        }
        return cap;
    }

    private static void Check(BigInteger x, int k)
    {
        BigInteger div = BigInteger.Pow(10, k);
        BigInteger q = BigInteger.DivRem(x, div, out BigInteger r);
        quot128Residue g = DivPow10RecipMul192.divPow10_q128res_192_recipmul(ToU256(x), k);
        Assert.Equal(q, U128Of(g.quotDw0, g.quotDw1));
        Assert.Equal(ExpectedResidue(r, div), g.residue);
        // PRIMARY: bit-identical to the 4x4 256-kernel.
        quot128Residue g256 = DivPow10RecipMul256.divPow10_q128res_256_recipmul(ToU256(x), k);
        Assert.True(g.quotDw0 == g256.quotDw0 && g.quotDw1 == g256.quotDw1 && g.residue == g256.residue,
            $"3x3 != 4x4 x={x} 10^{k}");
    }

    [Fact]
    public void recipmul192_boundaryVectorsAllK()
    {
        for (int k = 1; k <= 77; k++)
        {
            BigInteger tenK = BigInteger.Pow(10, k);
            BigInteger half = tenK >> 1;
            BigInteger cap = XCap(tenK, k);
            BigInteger maxQ = cap / tenK;
            BigInteger[] ms = { 0, 1, 2, 3, maxQ >> 1, maxQ - 1, maxQ };
            foreach (BigInteger m in ms)
            {
                if (m < 0 || m > maxQ)
                {
                    continue;
                }
                BigInteger baseV = m * tenK;
                BigInteger[] offsets = { 0, 1, half - 1, half, half + 1, tenK - 1 };
                foreach (BigInteger off in offsets)
                {
                    BigInteger v = baseV + off;
                    if (v > cap || !AFits191(v, k))
                    {
                        continue;
                    }
                    Check(v, k);
                }
            }
        }
    }

    [Fact]
    public void recipmul192_randomSweepAllK()
    {
        ulong smState = 0x0192_0192_0192_0192UL;
        ulong SmNext()
        {
            smState += 0x9E37_79B9_7F4A_7C15UL;
            ulong z = smState;
            z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
            return z ^ (z >> 31);
        }
        BigInteger RandBelow(BigInteger bound)
        {
            BigInteger v = 0;
            for (int w = 0; w < 4; w++)
            {
                v = (v << 64) | SmNext();
            }
            return v % bound;
        }
        for (int k = 1; k <= 77; k++)
        {
            BigInteger tenK = BigInteger.Pow(10, k);
            BigInteger cap = XCap(tenK, k);
            BigInteger maxQexcl = cap / tenK + 1;
            BigInteger capIncl = cap + 1;
            for (int i = 0; i < 1500; i++)
            {
                // (a) q*10^k + r: hits every residue, respects all bounds.
                BigInteger q = RandBelow(maxQexcl);
                BigInteger r = RandBelow(tenK);
                BigInteger xa = q * tenK + r;
                if (xa <= cap && AFits191(xa, k))
                {
                    Check(xa, k);
                }
                // (b) a uniform x in [0, xCap] (A near 2^191 for large k).
                BigInteger xb = RandBelow(capIncl);
                if (AFits191(xb, k))
                {
                    Check(xb, k);
                }
            }
        }
    }

    // The dispatch gate (A = x >> (k - 1) < 2^191) equals the bit-length test
    // bitLen(x) <= 190 + k that div_256_pow10_q128res uses to pick the 3x3 kernel.
    [Fact]
    public void dispatch_gateEquivalence()
    {
        ulong smState = 0x0DE7_0DE7_0DE7_0DE7UL;
        int checkedN = 0;
        for (int k = 1; k <= 77; k++)
        {
            for (int i = 0; i < 500; i++)
            {
                smState += 0x9E37_79B9_7F4A_7C15UL;
                BigInteger x = RandBelowSeeded(TWO256, smState);
                U256 xU = ToU256(x);
                int bl = CalcBitLenDigitLen.bitLen_int_256(xU.dw0, xU.dw1, xU.dw2, xU.dw3);
                Assert.True(AFits191(x, k) == (bl <= 190 + k), $"gate mismatch k={k} x={x}");
                checkedN += 1;
            }
        }
        Assert.True(checkedN > 0);
    }

    // div_256_pow10_q128res is correct on both sides of the gate: q*10^k + r with
    // 2^128 <= x < 2^256, and both the 3x3 and the 4x4 branch are taken.
    [Fact]
    public void dispatch_correctBothBranches()
    {
        ulong smState = 0x0C0F_FEE0_C0FF_EE00UL;
        BigInteger two256m1 = TWO256 - 1;
        int took192 = 0;
        int took256 = 0;
        for (int k = 1; k <= 77; k++)
        {
            BigInteger powK = BigInteger.Pow(10, k);
            BigInteger maxQ = BigInteger.Min(TWO128 - 1, two256m1 / powK);
            BigInteger maxQexcl = maxQ + 1;
            for (int i = 0; i < 400; i++)
            {
                smState += 0x9E37_79B9_7F4A_7C15UL;
                BigInteger q = RandBelowSeeded(maxQexcl, smState);
                smState += 0x9E37_79B9_7F4A_7C15UL;
                BigInteger r = RandBelowSeeded(powK, smState);
                BigInteger x = q * powK + r;
                if (x < TWO128 || x > two256m1)
                {
                    continue;   // x.hi != 0, < 2^256
                }
                quot128Residue g = DivPow10.div_256_pow10_q128res(ToU256(x), k);
                Assert.True(q == U128Of(g.quotDw0, g.quotDw1), $"dispatch quot 10^{k} x={x}");
                Assert.True(ExpectedResidue(r, powK) == g.residue, $"dispatch residue 10^{k} x={x}");
                if (AFits191(x, k))
                {
                    took192 += 1;
                }
                else
                {
                    took256 += 1;
                }
            }
        }
        Assert.True(took192 > 0 && took256 > 0);   // both branches genuinely exercised
    }

    // Four SplitMix64 words from seed, reduced mod bound.
    private static BigInteger RandBelowSeeded(BigInteger bound, ulong seed)
    {
        ulong s = seed;
        BigInteger v = 0;
        for (int w = 0; w < 4; w++)
        {
            s += 0x9E37_79B9_7F4A_7C15UL;
            ulong z = s;
            z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
            z ^= z >> 31;
            v = (v << 64) | z;
        }
        return v % bound;
    }
}

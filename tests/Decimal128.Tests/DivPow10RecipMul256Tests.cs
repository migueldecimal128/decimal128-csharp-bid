// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.DivPow10RecipMul256;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Conformance for divPow10_q128res_256_recipmul (256-bit dividend / coefficient
// > 128 bits -> 128-bit quotient, pow10 1..77; PrimitiveLayer.md D47), checked
// against BigInteger: per-k boundary vectors hitting the EXACT/HALF/GT residue
// transitions exactly, plus a deterministic random sweep over all k. The
// 256-path constraint is q = x/10^k < 2^128 with x < 2^256.
public class DivPow10RecipMul256Tests
{
    private static readonly BigInteger TWO128 = (BigInteger.One << 128);
    private static readonly BigInteger TWO256 = (BigInteger.One << 256);

    private static BigInteger bi128(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    private static Residue expectedResidue(BigInteger rem, BigInteger div)
    {
        if (rem.Sign == 0)
        {
            return Residue.RESIDUE_EXACT;
        }
        int c = rem.CompareTo((div >> 1)); // rem vs div/2 (div even)
        return c < 0 ? Residue.RESIDUE_LT_HALF : (c == 0 ? Residue.RESIDUE_HALF : Residue.RESIDUE_GT_HALF);
    }

    // x must be < 2^256 with x/10^k < 2^128.
    private static void check(BigInteger x, int k)
    {
        BigInteger div = BigInteger.Pow(new BigInteger(10), k);
        var qr = BigInteger.DivRem(x, div);
        long dw0 = lo64(x);
        long dw1 = lo64((x >> 64));
        long dw2 = lo64((x >> 128));
        long dw3 = lo64((x >> 192));
        quot128Residue g = divPow10_q128res_256_recipmul(new U256(dw0, dw1, dw2, dw3), k);
        Check.Equal(qr.Quotient, bi128(g.quotDw0, g.quotDw1), "recipmul256 q " + x + " / 10^" + k);
        Check.Equal(expectedResidue(qr.Remainder, div), g.residue, "recipmul256 residue " + x + " / 10^" + k);
    }

    // maxQ = min(2^128 - 1, (2^256 - 1) / 10^k): the largest quotient keeping
    // x < 2^256 and < 2^128.
    private static BigInteger maxQuot(BigInteger tenK)
    {
        BigInteger byX = ((TWO256 - BigInteger.One) / tenK);
        BigInteger by128 = (TWO128 - BigInteger.One);
        return byX.CompareTo(by128) < 0 ? byX : by128;
    }

    [Fact]
    public void recipmul256_boundaryVectorsAllK()
    {
        for (int k = 1; k <= 77; k++)
        {
            BigInteger tenK = BigInteger.Pow(new BigInteger(10), k);
            BigInteger half = (tenK >> 1);
            BigInteger maxQ = maxQuot(tenK);
            BigInteger[] ms = {
                BigInteger.Zero, BigInteger.One, new BigInteger(2), new BigInteger(3),
                (maxQ >> 1), (maxQ - BigInteger.One), maxQ
            };
            foreach (BigInteger m in ms)
            {
                if (m.Sign < 0 || m.CompareTo(maxQ) > 0)
                {
                    continue;
                }
                BigInteger basis = (m * tenK);
                BigInteger[] offsets = {
                    BigInteger.Zero, BigInteger.One, (half - BigInteger.One),
                    half, (half + BigInteger.One), (tenK - BigInteger.One)
                };
                foreach (BigInteger off in offsets)
                {
                    BigInteger v = (basis + off);
                    if (v.CompareTo(TWO256) >= 0)
                    {
                        continue; // keep x < 2^256
                    }
                    check(v, k);
                }
            }
        }
    }

    [Fact]
    public void recipmul256_randomSweepAllK()
    {
        long smState = 0x0F1E_2D3C_4B5A_6987L;
        for (int k = 1; k <= 77; k++)
        {
            BigInteger tenK = BigInteger.Pow(new BigInteger(10), k);
            BigInteger maxQexcl = (maxQuot(tenK) + BigInteger.One);
            // xHiK = min(2^256 - 1, 10^k * 2^128 - 1)
            BigInteger xHiK = ((tenK * TWO128) - BigInteger.One);
            BigInteger cap = (TWO256 - BigInteger.One);
            if (xHiK.CompareTo(cap) > 0)
            {
                xHiK = cap;
            }
            BigInteger xHiKincl = (xHiK + BigInteger.One);
            for (int i = 0; i < 1500; i++)
            {
                // (a) q*10^k + r: hits every residue, q < 2^128 by construction.
                smState += unchecked((long)0x9E37_79B9_7F4A_7C15UL);
                BigInteger q = randBelow(maxQexcl, smState);
                smState += unchecked((long)0x9E37_79B9_7F4A_7C15UL);
                BigInteger r = randBelow(tenK, smState);
                BigInteger xa = ((q * tenK) + r);
                if (xa.CompareTo(TWO256) < 0)
                {
                    check(xa, k);
                }
                // (b) a uniform full-range x (exercises hi != 0, the 256-path).
                smState += unchecked((long)0x9E37_79B9_7F4A_7C15UL);
                check(randBelow(xHiKincl, smState), k);
            }
        }
    }

    // 256 deterministic random bits (4 SplitMix64 words from `seed`) reduced
    // mod `bound`.
    private static BigInteger randBelow(BigInteger bound, long seed)
    {
        long s = seed;
        BigInteger v = BigInteger.Zero;
        for (int w = 0; w < 4; w++)
        {
            s += unchecked((long)0x9E37_79B9_7F4A_7C15UL);
            long z = s;
            z = (z ^ (z >>> 30)) * unchecked((long)0xBF58_476D_1CE4_E5B9UL);
            z = (z ^ (z >>> 27)) * unchecked((long)0x94D0_49BB_1331_11EBUL);
            z = z ^ (z >>> 31);
            v = ((v << 64) | u(z));
        }
        return mod(v, bound);
    }
}

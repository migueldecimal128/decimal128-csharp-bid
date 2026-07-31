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
            return Residue.EXACT;
        }
        int c = (r << 1).CompareTo(div);
        return c < 0 ? Residue.LT_HALF : (c == 0 ? Residue.HALF : Residue.GT_HALF);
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
    public void Recipmul192_BoundaryVectorsAllK()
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
    public void Recipmul192_RandomSweepAllK()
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
}

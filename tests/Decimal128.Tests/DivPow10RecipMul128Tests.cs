// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.DivPow10RecipMul128;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

/// Validates divPow10_q128res_128_recipmul (the single-multiply reciprocal
/// kernel for U128 / 10^pow10, pow10 in 1..38) against an independent
/// BigInteger divide/mod reference. The reference is the definition of the
/// result, so any disagreement is a kernel (or M/S table) defect. The random
/// sweep is the real exercise of the table: large dividends are the worst case
/// for reciprocal exactness.
public class DivPow10RecipMul128Tests
{
    private static readonly BigInteger MOD128 = (BigInteger.One << 128);
    private static readonly BigInteger U128_MAX = (MOD128 - BigInteger.One);

    /// The defining result: floor quotient plus the residue of the discarded
    /// remainder relative to half an ulp.
    private static Residue referenceResidue(BigInteger r, BigInteger tenK)
    {
        if (r.Sign == 0)
        {
            return Residue.RESIDUE_EXACT;
        }
        int c = r.CompareTo((tenK >> 1));   // exact: tenK is even for k >= 1
        return c < 0 ? Residue.RESIDUE_LT_HALF : (c == 0 ? Residue.RESIDUE_HALF : Residue.RESIDUE_GT_HALF);
    }

    private static void check(BigInteger x, int k, string label)
    {
        BigInteger tenK = BigInteger.Pow(new BigInteger(10), k);
        var qr = BigInteger.DivRem(x, tenK);
        quot128Residue got = divPow10_q128res_128_recipmul(lo64(x), lo64((x >> 64)), k);
        BigInteger gotQ = ((u(got.quotDw1) << 64) | u(got.quotDw0));
        Check.Equal(qr.Quotient, gotQ, "quotient mismatch [" + label + "] x=" + x + " k=" + k);
        Check.Equal(referenceResidue(qr.Remainder, tenK), got.residue, "residue mismatch [" + label + "] x=" + x + " k=" + k);
    }

    // MARK: - Explicit edge vectors

    [Fact]
    public void explicitEdges()
    {
        // Each residue class at k=1, plus k=0-adjacent magnitudes.
        check(BigInteger.Zero, 1, "zero");
        check(new BigInteger(100), 2, "exact_100/100");
        check(new BigInteger(102), 2, "ltHalf_102/100");
        check(new BigInteger(150), 2, "half_150/100");
        check(new BigInteger(107), 2, "gtHalf_107/100");
        check(u(-1L), 1, "u64max");
        check(U128_MAX, 1, "u128max/10");
        check(U128_MAX, 38, "u128max/1e38");
        // Quotient that just spills past 64 bits.
        check((BigInteger.One << 70), 3, "2^70/1000");
    }

    // MARK: - Per-k boundary vectors

    /// Around each residue boundary m·10^k + {0, 1, half-1, half, half+1, tenK-1},
    /// for several multipliers m including the largest that keeps x <= U128.max.
    [Fact]
    public void boundariesAllK()
    {
        for (int k = 1; k <= 38; k++)
        {
            BigInteger tenK = BigInteger.Pow(new BigInteger(10), k);
            BigInteger half = (tenK >> 1);
            BigInteger maxM = ((U128_MAX - (tenK - BigInteger.One)) / tenK);
            BigInteger[] ms = {BigInteger.Zero, BigInteger.One, new BigInteger(2), new BigInteger(3),
                    (maxM >> 1), (maxM - BigInteger.One), maxM};
            foreach (BigInteger m in ms)
            {
                // Wrapping, as in the Swift original: m = 3 exceeds maxM at k = 38.
                BigInteger basis = mod((m * tenK), MOD128);
                check(basis, k, "exact m=" + m);
                check(mod((basis + BigInteger.One), MOD128), k, "lt-low m=" + m);
                check(mod((basis + (half - BigInteger.One)), MOD128), k, "lt-near m=" + m);
                check(mod((basis + half), MOD128), k, "half m=" + m);
                check(mod((basis + (half + BigInteger.One)), MOD128), k, "gt-near m=" + m);
                check(mod((basis + (tenK - BigInteger.One)), MOD128), k, "gt-high m=" + m);
            }
        }
    }

    // MARK: - Deterministic random sweep

    private long state;

    private long next()
    {
        state += unchecked((long)0x9E37_79B9_7F4A_7C15UL);
        long z = state;
        z = (z ^ (z >>> 30)) * unchecked((long)0xBF58_476D_1CE4_E5B9UL);
        z = (z ^ (z >>> 27)) * unchecked((long)0x94D0_49BB_1331_11EBUL);
        return z ^ (z >>> 31);
    }

    [Fact]
    public void randomSweepAllK()
    {
        state = 0x1234_5678_9ABC_DEF0L;
        int perK = 3000;
        for (int k = 1; k <= 38; k++)
        {
            for (int i = 0; i < perK; i++)
            {
                // Vary magnitude: mask to a random bit length so small
                // dividends are covered alongside full-width ones.
                int bits = (int) (long)((ulong)next() % (ulong)128) + 1;   // 1..128
                long lo = next();
                long hi = next();
                BigInteger raw = ((u(hi) << 64) | u(lo));
                BigInteger x = bits >= 128 ? raw : (raw & ((BigInteger.One << bits) - BigInteger.One));
                check(x, k, "rand#" + i);
            }
        }
    }
}

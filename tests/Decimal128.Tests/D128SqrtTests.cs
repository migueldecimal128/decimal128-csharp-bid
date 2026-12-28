// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.Comparison754;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.D128Parse;
using static Decimal128.Internal.D128Print;
using static Decimal128.Internal.D128Sqrt;
using static Decimal128.Internal.d128;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// d128_sqrt — IEEE 754-2019 §5.4.1 squareRoot.
//
// The value/flags coverage — exact perfect squares, the special non-finite /
// negative dispatch, and the correctly-rounded reference table (Python decimal,
// 34-digit ties-to-even) — now lives as native Rosetta cases in
// resources/rosetta/native/sqrt.txt.
//
// What remains here is genuinely structural, not an (op, operands, result)
// tuple: the directed-rounding bracket property over a large pseudo-random
// sweep. (root−1ulp)² rounded toward zero and (root+1ulp)² rounded toward +∞
// must straddle the radicand. Directed rounding only widens the bracket, so a
// correctly-rounded root never false-fails; a root off by >1 ulp is still
// caught.
public class D128SqrtTests
{
    private static readonly string[] BRACKET_CASES = {
        "1", "2", "3", "4", "5", "7", "11", "1.5", "0.5", "0.25",
        "1E-100", "1E+100", "1E-6000", "1E+6000", "7E-5000", "3E+5000",
        "1234567890123456789012345678901234",
        "9999999999999999999999999999999999",
        "1000000000000000000000000000000000",
        "9.999999999999999999999999999999999E+6144", "1E-6143",
    };

    [Fact]
    public void testBracketFixed()
    {
        foreach (string s in BRACKET_CASES)
        {
            bracket(s);
        }
    }

    private long state;

    private long next()
    {
        state = state * 6364136223846793005L + 1442695040888963407L;
        return state;
    }

    [Fact]
    public void testBracketPseudoRandom()
    {
        // Deterministic LCG — reproducible.
        state = 0x2545F4914F6CDD1DL;
        for (int i = 0; i < 20000; i++)
        {
            int digitLen = (int) (long)((ulong)next() % (ulong)34) + 1;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append((char) ('1' + (long)((ulong)next() % (ulong)9)));        // 1-9
            for (int d = 1; d < digitLen; d++)
            {
                sb.Append((char) ('0' + (long)((ulong)next() % (ulong)10)));   // 0-9
            }
            long exp = (long)((ulong)next() % (ulong)6111 + 6176) - 6176;
            bracket(sb + "E" + exp);
        }
    }

    /// A correctly-rounded sqrt s of r satisfies (s−1ulp)² ≤ r ≤ (s+1ulp)².
    /// The squares are rounded outward (minus toward zero, plus toward +∞)
    /// so the bracket only ever widens — no false failures, while a root off
    /// by more than 1 ulp still escapes the bracket.
    private static void bracket(string s)
    {
        (d128 radicand, bool ok) = d128_parse(s);
        Assert.True(ok, "bad radicand " + s);
        d128 root = d128_sqrt_tte(radicand);

        d128 minus = d128_nextDown_ctxnull(root, null);
        d128 minusSquared = d128_multiply_rnd(minus, minus, Round.ROUND_TOWARD_ZERO);
        d128 plus = d128_nextUp_ctxnull(root, null);
        d128 plusSquared = d128_multiply_rnd(plus, plus, Round.ROUND_TOWARD_POSITIVE);

        // "≤" is LT or EQ, i.e. compare code ≤ CMP754_EQ (excludes GT, UNORDERED).
        Assert.True(d128_cmp754Quiet(minusSquared, radicand) <= CMP754_EQ, "sqrt too high for " + s + ": root=" + d128_format(root, FORMAT_AUTO));
        Assert.True(d128_cmp754Quiet(radicand, plusSquared) <= CMP754_EQ, "sqrt too low for " + s + ": root=" + d128_format(root, FORMAT_AUTO));
    }
}

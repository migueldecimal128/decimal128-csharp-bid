// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using Xunit.Abstractions;
using static Decimal128.Internal.D128CodecBid;
using static Decimal128.Internal.d128;

namespace Decimal128.Tests;

// Bit-for-bit regression against the Kotlin-legacy ln/log10/exp/exp10 output
// (resources/rosetta/golden/kotlin_logexp.txt, Intel readtest.in format with Kotlin
// RESULT/FLAGS). Each case runs with the line's rounding mode; value (bitwiseEQ) and
// flags must match exactly. This is the faithful-port oracle for the transcendentals.
public class GoldenLogExpTests
{
    private readonly ITestOutputHelper output;

    public GoldenLogExpTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private static readonly Round[] ROUNDING_MAP =
    {
        Round.ROUND_TIES_TO_EVEN, Round.ROUND_TOWARD_NEGATIVE, Round.ROUND_TOWARD_POSITIVE,
        Round.ROUND_TOWARD_ZERO, Round.ROUND_TIES_TO_AWAY,
    };

    private sealed record GoldenCase(string text, Round rounding, d128 op1, d128 expected, int expFlags);

    // Golden lines whose Kotlin result is wrong, with the correct BID result (Swift
    // TestGoldenLogExp.kotlinErrors). exp of a tiny positive x under round-toward-positive:
    // e^x > 1, so the result is the next decimal128 above 1 (1.000…001, coefficient
    // 10^33 + 1), not 1. Kotlin's 38-digit exp rounded 1 + x to exactly 1; the
    // multiple-precision exp rounds it correctly.
    private static readonly Dictionary<string, string> KOTLIN_ERRORS = new()
    {
        ["bid128_exp 2 [00000000000000000000000000000001] [2ffe314dc6448d9338c15b0a00000000] 20"] =
            "[2ffe314dc6448d9338c15b0a00000001]",
        ["bid128_exp 2 [00000000000000000000000000000003] [2ffe314dc6448d9338c15b0a00000000] 20"] =
            "[2ffe314dc6448d9338c15b0a00000001]",
        ["bid128_exp 2 [0000106f4216d9dbbd95c90355555555] [2ffe314dc6448d9338c15b0a00000000] 20"] =
            "[2ffe314dc6448d9338c15b0a00000001]",
        ["bid128_exp 2 [00420000000000000000000000000001] [2ffe314dc6448d9338c15b0a00000000] 20"] =
            "[2ffe314dc6448d9338c15b0a00000001]",
        ["bid128_exp 2 [00420000000000000000000000000003] [2ffe314dc6448d9338c15b0a00000000] 20"] =
            "[2ffe314dc6448d9338c15b0a00000001]",
    };

    // Intel readtest flag byte -> the core's accumulated flag word.
    private static int flagsFromByte(int fr)
    {
        var f = new flags();
        if ((fr & 0x01) != 0)
        {
            f.set(Exception754.EXC754_INVALID_OPERATION);
        }
        if ((fr & 0x04) != 0)
        {
            f.set(Exception754.EXC754_DIVISION_BY_ZERO);
        }
        if ((fr & 0x08) != 0)
        {
            f.set(Exception754.EXC754_OVERFLOW);
        }
        if ((fr & 0x10) != 0)
        {
            f.set(Exception754.EXC754_UNDERFLOW);
        }
        if ((fr & 0x20) != 0)
        {
            f.set(Exception754.EXC754_INEXACT);
        }
        return (int)f.raw();
    }

    private static d128 parseBid(string hex)
    {
        (U128 bits, bool ok) = CodecHexParse.bid128ParseIntelHex(hex);
        Assert.True(ok, "bad golden hex " + hex);
        return d128_from_bid128(bits);
    }

    private static List<GoldenCase> load(string op)
    {
        string path = Path.Combine(Rosetta.ResourcesPath, "golden", "kotlin_logexp.txt");
        Assert.True(File.Exists(path), "golden resource missing: " + path);
        var cases = new List<GoldenCase>();
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("--"))
            {
                continue;
            }
            string[] t = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // <op> <rounding> [<op1>] [<res>] <flags>
            if (t.Length < 5 || t[0] != op)
            {
                continue;
            }
            Round rounding = ROUNDING_MAP[int.Parse(t[1])];
            int expFlags = flagsFromByte(Convert.ToInt32(t[4], 16));
            cases.Add(new GoldenCase(string.Join(" ", t), rounding, parseBid(t[2]), parseBid(t[3]), expFlags));
        }
        return cases;
    }

    private void run(string op, Func<d128, context, d128> fn)
    {
        List<GoldenCase> cases = load(op);
        Assert.True(cases.Count > 0, "no golden cases for " + op);
        int fails = 0;
        int corrected = 0;
        var sb = new System.Text.StringBuilder();
        foreach (GoldenCase c in cases)
        {
            context ctx = context.ieee754().withRounding(c.rounding);
            d128 actual = fn(c.op1, ctx);
            d128 expected = c.expected;
            if (KOTLIN_ERRORS.TryGetValue(c.text, out string? fix))
            {
                expected = parseBid(fix);
                corrected += 1;
            }
            bool valuesMatch = d128_bitwiseEQ(actual, expected);
            bool flagsMatch = ctx.flags.raw() == c.expFlags;
            if (!valuesMatch || !flagsMatch)
            {
                fails += 1;
                if (fails <= 5)
                {
                    sb.Append("\n  ").Append(op).Append(" mismatch: ").Append(c.text);
                }
            }
        }
        output.WriteLine($"=== golden {op}: {cases.Count} cases, {corrected} Kotlin errors corrected, {fails} mismatched ===");
        Assert.True(fails == 0, $"golden {op}: {fails}/{cases.Count} mismatched{sb}");
        int listed = KOTLIN_ERRORS.Keys.Count(k => k.StartsWith(op + " "));
        Assert.Equal(listed, corrected);
    }

    [Fact]
    public void testLn()
    {
        run("bid128_log", D128Log.d128_log_ctx);
    }

    [Fact]
    public void testLog10()
    {
        run("bid128_log10", D128Log.d128_log10_ctx);
    }

    [Fact]
    public void testExp()
    {
        run("bid128_exp", D128Exp.d128_exp_ctx);
    }

    [Fact]
    public void testExp10()
    {
        run("bid128_exp10", D128Exp.d128_exp10_ctx);
    }
}

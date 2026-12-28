// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;

namespace Decimal128.Tests;

// D48 gap lines (D48CsharpWorkOrder.md CS-11; Swift TestD48GapLines.swift, Java
// TestD48GapLines.java). The sweep files in resources/rosetta/native comment out each
// line the D48 configuration doesn't get right, recording the Zig prototype's D48 answer:
//   // gap: <line with the correct result> | d48: <D48 result>
//   // pow-cohort: ...   // compound-1+x: ...   (punchlist bugs, same note shape)
// C# has no D48: every transcendental function is correctly rounded, computed in fixed
// point where that decides (FixedPointElementary.cs, D128PowFixedPoint.cs) and otherwise in
// multiple precision as Go's math/decimal computes them (MultiPrecisionElementary.cs). So on
// every such line C# must give the line's own result, the correct one (bitwise: value and
// cohort), and never the D48 answer; the per-file tag counts must be the other ports'.
public class D48GapLinesTests
{
    private readonly ITestOutputHelper output;

    public D48GapLinesTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // Run one native-dialect line's operation through the Core `_rnd` entry.
    private static d128 evaluate(string op, Round mode, List<string> args)
    {
        d128 x = D128Parse.d128_parseOrNaN(args[0]);
        return op switch
        {
            "d128_exp_ctx" => D128Exp.d128_exp_rnd(x, mode),
            "d128_exp10_ctx" => D128Exp.d128_exp10_rnd(x, mode),
            "d128_log_ctx" => D128Log.d128_log_rnd(x, mode),
            "d128_log10_ctx" => D128Log.d128_log10_rnd(x, mode),
            "d128_logp1_ctx" => D128LogP1ExpM1.d128_logp1_rnd(x, mode),
            "d128_log2p1_ctx" => D128LogP1ExpM1.d128_log2p1_rnd(x, mode),
            "d128_log10p1_ctx" => D128LogP1ExpM1.d128_log10p1_rnd(x, mode),
            "d128_expm1_ctx" => D128LogP1ExpM1.d128_expm1_rnd(x, mode),
            "d128_exp10m1_ctx" => D128LogP1ExpM1.d128_exp10m1_rnd(x, mode),
            "d128_pow_ctx" => D128Pow.d128_pow_rnd(x, D128Parse.d128_parseOrNaN(args[1]), mode),
            "d128_pown_ctx" => D128Pown.d128_pown_rnd(x, int.Parse(args[1]), mode),
            "d128_rootn_ctx" => D128Rootn.d128_rootn_rnd(x, int.Parse(args[1]), mode),
            "d128_compound_ctx" => D128Compound.d128_compound_rnd(x, int.Parse(args[1]), mode),
            _ => throw new InvalidDataException("unknown op " + op)
        };
    }

    private static readonly string[] Tags = { "gap", "pow-cohort", "compound-1+x" };

    [Theory]
    // The 1,330 compound-1+x lines moved to transcendental_compound.txt (CompoundD48OnePlusXWorkOrder.md CX-6);
    // the 238 + 36 pow-cohort lines are active since PowInexactCohortWorkOrder.md.
    [InlineData("transcendental_sweep.txt", 49, 0, 0)]
    [InlineData("transcendental_stress.txt", 350, 0, 0)]
    [InlineData("transcendental_pown_rootn.txt", 5, 0, 0)]
    [InlineData("transcendental_rootn_sweep.txt", 54, 0, 0)]
    [InlineData("transcendental_expm1.txt", 3, 0, 0)]
    [InlineData("transcendental_pow.txt", 16, 0, 0)]
    public void everyRecordedD48GapIsCorrect(string file, int gap, int powCohort, int compound)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var diffs = new List<string>();
        foreach (string line in File.ReadLines(Path.Combine(Rosetta.ResourcesPath, "native", file)))
        {
            const string bar = " | d48: ";
            int barAt = line.IndexOf(bar, StringComparison.Ordinal);
            int colon = line.IndexOf(':');
            if (!line.StartsWith("// ", StringComparison.Ordinal) || (barAt < 0) || (colon < 0))
            {
                continue;
            }
            string tag = line.Substring(3, colon - 3);
            if (Array.IndexOf(Tags, tag) < 0)
            {
                continue;
            }
            var body = new List<string>(line.Substring(colon + 1, barAt - colon - 1)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            int arrow = body.IndexOf("->");
            if ((arrow < 0) || (arrow + 1 >= body.Count))
            {
                throw new InvalidDataException("bad note line: " + line);
            }
            string want = body[arrow + 1];
            d128 got = evaluate(body[0], Rosetta.roundingFromToken(body[1]), body.GetRange(2, arrow - 2));
            counts[tag] = counts.TryGetValue(tag, out int c) ? c + 1 : 1;
            if (!d128.d128_bitwiseEQ(got, D128Parse.d128_parseOrNaN(want)))
            {
                diffs.Add($"{tag}: {string.Join(" ", body)} | csharp: "
                          + D128Print.d128_format(got, D128Print.FORMAT_COEFFICIENT_QEXP));
            }
        }
        output.WriteLine($"=== {file} recorded D48 gaps: {string.Join(", ", counts)}, {diffs.Count} not correct ===");
        for (int i = 0; i < Math.Min(20, diffs.Count); i++)
        {
            output.WriteLine("    " + diffs[i]);
        }
        Assert.True(diffs.Count == 0, $"{diffs.Count} lines where C# differs from the line's own (correct) result");
        Assert.Equal(gap, counts.GetValueOrDefault("gap"));
        Assert.Equal(powCohort, counts.GetValueOrDefault("pow-cohort"));
        Assert.Equal(compound, counts.GetValueOrDefault("compound-1+x"));
    }
}

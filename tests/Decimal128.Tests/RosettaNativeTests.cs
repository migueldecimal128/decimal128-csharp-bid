// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Xunit;

namespace Decimal128.Tests;

// Rosetta — proof that the native dialect (Source.Native) runs through the same
// dispatch + reconcile core as the three corpora. A handful of arithmetic and
// predicate lines, exercising the single-case (assertOne) and inline-bulk
// (nativeLines) paths.
public class RosettaNativeTests
{
    // One native line through the core dispatch; it must pass.
    private static void assertOne(string line)
    {
        RosettaCase c = Rosetta.parseNativeLine(line, "inline");
        var (outcome, diag) = Rosetta.dispatch(c);
        Assert.True(outcome == Outcome.Pass, $"{line} :: {diag}");
    }

    // Several native lines through the core runner; every one must pass.
    private static void nativeLines(IReadOnlyList<string> lines)
    {
        var cases = new List<RosettaCase>();
        for (int i = 0; i < lines.Count; i++)
        {
            cases.Add(Rosetta.parseNativeLine(lines[i], $"inline:{i + 1}"));
        }
        RosettaResult res = Rosetta.runRosetta(cases);
        Assert.True(res.Failed == 0, "native lines failed:\n  " + string.Join("\n  ", res.Failures));
        Assert.Equal(lines.Count, res.Passed);
    }

    [Fact]
    public void assertOneArithmetic()
    {
        assertOne("d128_add_ctx TIES_TO_EVEN 1.5 2.5 -> 4.0");
        assertOne("d128_divide_ctx TIES_TO_EVEN 1 3 -> 0.3333333333333333333333333333333333 x");
    }

    [Fact]
    public void assertOnePredicate()
    {
        assertOne("d128_isLess_ctx TIES_TO_EVEN -Inf 0 -> 1");
    }

    [Fact]
    public void inlineArithmetic()
    {
        nativeLines(new[]
        {
            "d128_add_ctx TIES_TO_EVEN 1 2 -> 3",
            "d128_subtract_ctx TIES_TO_EVEN 5 2 -> 3",
            "d128_multiply_ctx TIES_TO_EVEN 1.5 2 -> 3.0",
            "d128_divide_ctx TIES_TO_EVEN 1 4 -> 0.25",
            "d128_fma_ctx TIES_TO_EVEN 2 3 4 -> 10",
            "d128_sqrt_ctx TIES_TO_EVEN 4 -> 2",
        });
    }

    [Fact]
    public void inlinePredicates()
    {
        nativeLines(new[]
        {
            "d128_isNaN TIES_TO_EVEN NaN -> 1",
            "d128_isNaN TIES_TO_EVEN 1 -> 0",
            "d128_isInf TIES_TO_EVEN Inf -> 1",
            "d128_isZero TIES_TO_EVEN 0 -> 1",
            "d128_isSigned TIES_TO_EVEN -1 -> 1",
            "d128_isLess_ctx TIES_TO_EVEN 1 2 -> 1",
            "d128_isGreater_ctx TIES_TO_EVEN 1 2 -> 0",
            "d128_isEqual_ctx TIES_TO_EVEN 1.0 1 -> 1",
            "d128_compare_ctx TIES_TO_EVEN 1 2 -> -1",
            "d128_compare_ctx TIES_TO_EVEN 2 2 -> 0",
            "d128_compareTotal TIES_TO_EVEN 1 2 -> -1",
        });
    }
}

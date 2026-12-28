// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Decimal128.Tests;

// Rosetta — what this port checks about the shared run set (R-2).
//
// The partition itself (every corpus token in exactly one of include / exclude, no
// stale keys, every skip matching a case, file lists matching the corpus
// directories) is checked once, in resources/rosetta/check_rosetta.py.
public class RosettaCoverageTests
{
    // The shared data loads, and every include value has a canonical entry with an
    // arity (and so a dispatch arm), so an included operator can't reach the runner
    // unrunnable. Dispatch is on strings, so the arity check stands in for Swift's
    // compile-time exhaustiveness over its canonical-op enum.
    [Fact]
    public void sharedDataLoads()
    {
        Assert.True(Rosetta.Shared.Errors.Count == 0, "shared Rosetta data:\n  " + string.Join("\n  ", Rosetta.Shared.Errors));
        var missing = new List<string>();
        foreach (string src in Rosetta.RosettaMappedSources)
        {
            Assert.True(Rosetta.sharedFiles(src).Count > 0, $"files.index lists no {src} files");
            Assert.True(Rosetta.Shared.Maps[src].Include.Count > 0, $"{src}.map includes nothing");
            foreach (var (tok, canonical) in Rosetta.Shared.Maps[src].Include)
            {
                Rosetta.tokenForCanonical(src, canonical, out string op);
                if (!Rosetta.rosettaArity.ContainsKey(op))
                {
                    missing.Add($"{src}: {tok} -> {canonical} -> {op}");
                }
            }
        }
        Assert.True(missing.Count == 0, "include target(s) with no arity:\n  " + string.Join("\n  ", missing));
    }

    // The dectest loader applies dectest.map's `rounding` and `null-operand` scope rules
    // itself; they must be exactly the data's. (`precision` it reads from the data, as
    // the fptest parser does its `format`.)
    [Fact]
    public void dectestScopeMatchesParser()
    {
        var listed = new HashSet<string>(Rosetta.sharedScope("dectest", "rounding").Split(','), StringComparer.Ordinal);
        foreach (string m in new[] { "ceiling", "down", "floor", "half_down", "half_even", "half_up", "up", "05up" })
        {
            var (r, ok) = Rosetta.parseDectestRounding("rounding: " + m);
            bool runs = ok && r != Rosetta.roundingUnsupported;
            Assert.True(runs == listed.Contains(m), $"dectest rounding '{m}': dectest.map lists it={listed.Contains(m)}, the parser runs it={runs}");
        }
        Assert.Equal("#", Rosetta.sharedScope("dectest", "null-operand"));
        string f = Path.Combine(Path.GetTempPath(), $"rosetta-hash-{Guid.NewGuid():N}.decTest");
        File.WriteAllText(f, "rounding: half_even\nt1 add # 1 -> NaN\n");
        try
        {
            Assert.True(Rosetta.loadDectestFile(f).Count == 0, "the loader no longer drops a bare '#' operand");
        }
        finally
        {
            File.Delete(f);
        }
        Assert.Equal("34", Rosetta.sharedScope("dectest", "precision"));
    }
}

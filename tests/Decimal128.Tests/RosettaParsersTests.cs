// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Decimal128.Tests;

// Rosetta — parser smoke tests. Each source parses its real corpus into canonical
// cases, every included operator is reached, every emitted op is a real include
// target (no stray keys), and operands/result survive verbatim.
public class RosettaParsersTests
{
    [Fact]
    public void fptestParserEmitsCanonicalCases()
    {
        var cases = new List<RosettaCase>();
        foreach (string file in Rosetta.sharedFiles("fptest"))
        {
            foreach (string line in File.ReadLines(Path.Combine(Rosetta.ResourcesPath, "fptest", file)))
            {
                RosettaCase? c = Rosetta.parseFptestLine(line);
                if (c != null)
                {
                    cases.Add(c);
                }
            }
        }
        check(cases, "fptest", Source.Fptest);
    }

    [Fact]
    public void intelParserEmitsCanonicalCases()
    {
        var cases = new List<RosettaCase>();
        foreach (string line in File.ReadLines(Path.Combine(Rosetta.ResourcesPath, "intel", "readtest.in")))
        {
            RosettaCase? c = Rosetta.parseIntelLine(line);
            if (c != null)
            {
                cases.Add(c);
            }
        }
        check(cases, "intel", Source.Intel);
    }

    [Fact]
    public void dectestParserEmitsCanonicalCases()
    {
        var cases = new List<RosettaCase>();
        foreach (string file in Rosetta.sharedFiles("dectest"))
        {
            cases.AddRange(Rosetta.loadDectestFile(Path.Combine(Rosetta.ResourcesPath, "dectest", file)));
        }
        check(cases, "dectest", Source.Dectest);
    }

    // Shared assertions for a source's emitted cases against its include map.
    private static void check(List<RosettaCase> cases, string source, Source src)
    {
        Assert.True(cases.Count > 0, source + " produced no RosettaCases");
        foreach (RosettaCase c in cases)
        {
            Assert.True(c.Src == src);
            Assert.True(c.Operands.Count > 0, "empty operands: " + c.Text);
            Assert.True(c.Result.Length > 0, "empty result: " + c.Text);
            Assert.True(c.Rounding.Length > 0, "empty rounding: " + c.Text);
        }

        var produced = new HashSet<string>(cases.Select(c => c.Operation), StringComparer.Ordinal);
        var expected = new HashSet<string>(StringComparer.Ordinal);
        foreach (string canonical in Rosetta.Shared.Maps[source].Include.Values)
        {
            Rosetta.tokenForCanonical(source, canonical, out string op);
            expected.Add(op);
        }
        var stray = new SortedSet<string>(produced.Where(op => !expected.Contains(op)), StringComparer.Ordinal);
        Assert.True(stray.Count == 0, "op(s) not in include map: " + string.Join(", ", stray));
        var unreached = new SortedSet<string>(expected.Where(op => !produced.Contains(op)), StringComparer.Ordinal);
        Assert.True(unreached.Count == 0, "included operator(s) produced no cases: " + string.Join(", ", unreached));
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Xunit;

namespace Decimal128.Tests;

// NativeCorpus.Select: native.index minus this port's native.exclude lines
// (NativeCorpusExclusionWorkOrder.md D-1..D-4), on inline text; and the real index.
public class NativeCorpusTests
{
    private const string Index = "# header comment\nadd.txt\npow.txt\n\npown.txt\n";

    private static List<string> run(string exclude, string runner) =>
        NativeCorpus.Select(Index, exclude, "csharp-bid", runner).Run;

    [Fact]
    public void NoExclusionsRunsTheIndexInOrder()
    {
        var sel = NativeCorpus.Select(Index, "# nothing excluded\n", "csharp-bid", "core");
        Assert.Equal(new[] { "add.txt", "pow.txt", "pown.txt" }, sel.Run);
        Assert.Empty(sel.Excluded);
    }

    [Fact]
    public void PortWideExclusionAppliesToEveryRunner()
    {
        foreach (string runner in new[] { "core", "wrapper", "net11" })
        {
            var sel = NativeCorpus.Select(Index, "csharp-bid  pow.txt  still on D38; remove at the D48 switch\n", "csharp-bid", runner);
            Assert.Equal(new[] { "add.txt", "pown.txt" }, sel.Run);
            Assert.Equal(new[] { ("pow.txt", "still on D38; remove at the D48 switch") }, sel.Excluded);
        }
    }

    [Fact]
    public void RunnerExclusionAppliesToThatRunnerOnly()
    {
        string ex = "csharp-bid:wrapper pown.txt not exposed on the wrapper\n";
        Assert.Equal(new[] { "add.txt", "pow.txt" }, run(ex, "wrapper"));
        Assert.Equal(new[] { "add.txt", "pow.txt", "pown.txt" }, run(ex, "core"));
    }

    [Fact]
    public void OtherPortsLinesAreIgnored()
    {
        string ex = "kotlin pow.txt a Kotlin reason\ncsharp pow.txt a shorter name is another port\nc gone.txt another port's stale line is not ours to report\n";
        Assert.Equal(new[] { "add.txt", "pow.txt", "pown.txt" }, run(ex, "core"));
    }

    [Fact]
    public void StaleExclusionFails()
    {
        var e = Assert.Throws<NativeCorpus.NativeCorpusException>(() => run("# comment\ncsharp-bid gone.txt removed long ago\n", "core"));
        Assert.Equal("native.exclude:2: gone.txt is not in native.index (stale exclusion)", e.Message);
    }

    [Fact]
    public void ExclusionWithoutReasonFails()
    {
        var e = Assert.Throws<NativeCorpus.NativeCorpusException>(() => run("csharp-bid:core pow.txt\n", "core"));
        Assert.Equal("native.exclude:1: exclusion has no reason", e.Message);
    }

    // The net11 runner drives .NET 11's own Decimal128, not this port's elementary
    // functions, so the four transcendental files from the D48 work stay excluded for it
    // alone (csharp:net11 lines, D48CsharpWorkOrder.md CS-18); core and wrapper run all
    // of them.
    [Fact]
    public void RealIndexNet11OmitsOnlyTheD48Files()
    {
        string[] d48Files = { "transcendental_sweep.txt", "transcendental_stress.txt", "transcendental_pown_rootn.txt", "transcendental_compound.txt" };
        var core = NativeCorpus.Files(Rosetta.ResourcesPath, "core", _ => { });
        var wrapper = NativeCorpus.Files(Rosetta.ResourcesPath, "wrapper", _ => { });
        var net11 = NativeCorpus.Files(Rosetta.ResourcesPath, "net11", _ => { });
        Assert.Equal(core, wrapper);
        foreach (string f in d48Files)
        {
            Assert.Contains(core, p => p.EndsWith(f));
            Assert.DoesNotContain(net11, p => p.EndsWith(f));
        }
        Assert.Equal(core.Count - d48Files.Length, net11.Count);
    }

    [Fact]
    public void RealIndexLoadsAndEveryFileExists()
    {
        var files = NativeCorpus.Files(Rosetta.ResourcesPath, "core", _ => { });
        Assert.Contains(files, f => f.EndsWith("transcendental_pown.txt"));
    }
}

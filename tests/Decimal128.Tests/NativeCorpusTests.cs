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

    [Fact]
    public void RealIndexLoadsAndEveryFileExists()
    {
        var files = NativeCorpus.Files(RosettaTests.ResourcesPath, "core", _ => { });
        Assert.Contains(files, f => f.EndsWith("pown.txt"));
    }
}

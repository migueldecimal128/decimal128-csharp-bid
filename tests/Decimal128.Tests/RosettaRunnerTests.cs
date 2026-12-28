// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Xunit;
using Xunit.Abstractions;

namespace Decimal128.Tests;

// Rosetta — the Core runner (RosettaHarnessAlignmentWorkOrder.md).
//
// One test per source, and one per native file, so they run in parallel. Each runs
// every file the shared data selects (files.index, or native.index minus
// native.exclude), logs the ROSETTA report lines, and checks every file's counts
// against resources/rosetta/expected.tsv. Green = no failures and every count
// exactly as expected.
public class RosettaRunnerTests
{
    private readonly ITestOutputHelper output;

    public RosettaRunnerTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void rosettaCoreDectest() => RosettaRun.Source("core", "dectest", Rosetta.runRosetta, output.WriteLine);

    [Fact]
    public void rosettaCoreFptest() => RosettaRun.Source("core", "fptest", Rosetta.runRosetta, output.WriteLine);

    [Fact]
    public void rosettaCoreIntel() => RosettaRun.Source("core", "intel", Rosetta.runRosetta, output.WriteLine);

    // The Cairo University vectors (CairoVectorsWorkOrder.md).
    [Fact]
    public void rosettaCoreCairo() => RosettaRun.Source("core", "cairo", Rosetta.runRosetta, output.WriteLine);

    // The native files run are exactly expected.tsv's native rows.
    [Fact]
    public void rosettaCoreNativeSelection() => RosettaRun.NativeSelection("core", output.WriteLine);

    public static IEnumerable<object[]> NativeFiles => RosettaRun.NativeFiles("core");

    // One test per native file, so they run in parallel.
    [Theory]
    [MemberData(nameof(NativeFiles))]
    public void rosettaCoreNative(string file) => RosettaRun.NativeFile("core", file, Rosetta.runRosetta, output.WriteLine);
}

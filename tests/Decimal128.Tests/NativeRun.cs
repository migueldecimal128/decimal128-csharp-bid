using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Decimal128.Tests;

// The native-corpus checks shared by the core and wrapper runners (D48CsharpWorkOrder.md
// CS-10): one test per selected file, no line lost in silence.
//
// For each file: cases = active lines = passed + failed + unsupported + skipped;
// 0 failed; 0 skipped (shouldSkip never applies to native lines); Unsupported only for
// an op in the runner's not-exposed list, and then on every line of that op.
internal static class NativeRun
{
    // Ops a runner has no surface for, by design: op -> reason. A native line of any
    // other op that comes back Unsupported fails the file.
    internal static readonly IReadOnlyDictionary<string, string> CoreNotExposed =
        new Dictionary<string, string>();

    internal static readonly IReadOnlyDictionary<string, string> WrapperNotExposed =
        new Dictionary<string, string>();

    // The active lines in the default selection, the same for both runners (all 40
    // native files since the D48 switch, D48CsharpWorkOrder.md Phase 4; 2,184 in 36
    // files before it). A floor (>=): exact today.
    internal const int NativeLinesFloor = 30981;

    // Theory data: the selected files' names.
    internal static IEnumerable<object[]> Files(string runner) =>
        NativeCorpus.Files(RosettaTests.ResourcesPath, runner, _ => { })
            .Select(p => new object[] { Path.GetFileName(p) });

    // Logs the selection with its exclusions and checks the active-line floor.
    internal static void CheckSelection(string runner, Action<string> log)
    {
        var files = NativeCorpus.Files(RosettaTests.ResourcesPath, runner, log);
        int lines = files.Sum(RosettaTests.nativeActiveLines);
        log($"native {runner}: {lines} active lines in {files.Count} files (floor {NativeLinesFloor})");
        Assert.True(lines >= NativeLinesFloor, $"native {runner}: {lines} active lines, floor {NativeLinesFloor}");
    }

    internal static void Check(string runner, string file, Func<List<RosettaCase>, RosettaResult> run,
                               IReadOnlyDictionary<string, string> notExposed, Action<string> log)
    {
        string path = Path.Combine(RosettaTests.ResourcesPath, "native", file);
        List<RosettaCase> cases = RosettaTests.loadNativeFile(path);
        int active = RosettaTests.nativeActiveLines(path);
        RosettaResult r = run(cases);

        log($"native {runner} {file}: {cases.Count} cases ({active} active lines), {r.Passed} passed, "
            + $"{r.Failed} failed, {r.Unsupported} unsupported, {r.Skipped} skipped");
        foreach (var (op, n) in r.FailedByOp) log($"    failed {op}: {n}");
        foreach (var (op, n) in r.UnsupportedByOp) log($"    unsupported {op}: {n}");

        var errors = new List<string>();
        if (cases.Count != active)
        {
            errors.Add($"{cases.Count} cases but {active} active lines");
        }
        if ((r.Passed + r.Failed + r.Unsupported + r.Skipped) != cases.Count)
        {
            errors.Add($"passed + failed + unsupported + skipped = "
                + $"{r.Passed + r.Failed + r.Unsupported + r.Skipped}, cases {cases.Count}");
        }
        if (r.Skipped != 0)
        {
            errors.Add($"{r.Skipped} skipped: " + string.Join(" | ", r.SkippedCases.Take(10)));
        }
        foreach (var (op, n) in r.UnsupportedByOp)
        {
            if (!notExposed.ContainsKey(op))
            {
                errors.Add($"{n} unsupported {op} (not in the not-exposed list)");
            }
        }
        foreach (var (op, reason) in notExposed)
        {
            int linesOfOp = cases.Count(c => c.Operation == op);
            int n = r.UnsupportedByOp.TryGetValue(op, out int u) ? u : 0;
            if (n != linesOfOp)
            {
                errors.Add($"{n} unsupported {op} ({reason}), but the file has {linesOfOp} lines of it");
            }
        }
        if (r.Failed != 0)
        {
            errors.Add($"{r.Failed} failed: " + string.Join(", ", r.FailedByOp.Select(kv => $"{kv.Key} {kv.Value}")));
            foreach (var f in r.Failures) log("FAIL: " + f);
        }
        Assert.True(errors.Count == 0, $"native {runner} {file}: " + string.Join("; ", errors));
    }
}

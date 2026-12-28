// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Decimal128.Tests;

// The shared report and count check (RosettaHarnessAlignmentWorkOrder.md R-3, R-4).
// Each runner runs one test per source, and one per native file. Each prints, per
// file and (except native) once for the source:
//
//   ROSETTA <port> <runner> <source> <file> cases=<n> passed=<n> skipped=<n> failed=<n>
//   ROSETTA <port> <runner> <source> TOTAL cases=<n> passed=<n> skipped=<n> failed=<n>
//   ROSETTA-SKIP <port> <runner> <source> <count> <reason-tag>
//
// and checks each file against its expected.tsv row: cases and skipped must be
// exactly the expected values, and no case may fail. A file run without a row, or
// a row of this runner and source never run, is a mismatch too.
internal sealed class RosettaReport
{
    private readonly string runner;
    private readonly string source;
    private readonly Action<string> log;
    private readonly List<string> mismatches = new();
    private readonly HashSet<string> reported = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> skipReasons = new(StringComparer.Ordinal);
    private readonly List<string> failures = new();
    private int cases, passed, skipped, failed;

    internal RosettaReport(string runner, string source, Action<string> log)
    {
        this.runner = runner;
        this.source = source;
        this.log = log;
        foreach (string e in Rosetta.Shared.Errors) mismatches.Add("shared data: " + e);
    }

    private string Prefix => $"ROSETTA {Rosetta.RosettaPort} {runner} {source}";

    private static readonly object appendLock = new();

    // Print one report line. With ROSETTA_REPORT_DIR set (CI), the line is
    // appended to <dir>/<port>-<runner>-<source>.txt instead of going to the log:
    // opened, written whole and closed, so that tests in parallel never split a
    // line. The CI step prints the totals and problems from those files.
    private void Emit(string line)
    {
        string? dir = Environment.GetEnvironmentVariable("ROSETTA_REPORT_DIR");
        if (!string.IsNullOrEmpty(dir))
        {
            string path = Path.Combine(dir, $"{Rosetta.RosettaPort}-{runner}-{source}.txt");
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            try
            {
                lock (appendLock)
                {
                    using var f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    f.Write(bytes, 0, bytes.Length);
                }
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"rosetta: cannot append to {path}");
            }
        }
        log(line);
    }

    // Record and print one file's outcome; check it against expected.tsv.
    internal void File(string file, RosettaResult r)
    {
        int c = r.Passed + r.Skipped + r.Failed;
        Emit($"{Prefix} {file} cases={c} passed={r.Passed} skipped={r.Skipped} failed={r.Failed}");
        cases += c;
        passed += r.Passed;
        skipped += r.Skipped;
        failed += r.Failed;
        foreach (var (tag, n) in r.SkipReasons) skipReasons[tag] = skipReasons.GetValueOrDefault(tag) + n;
        failures.AddRange(r.Failures.Select(f => $"{file}: {f}"));
        reported.Add(file);
        if (!Rosetta.Shared.Expected.TryGetValue(runner + "\t" + source + "\t" + file, out var want))
        {
            mismatches.Add($"{file}: ran, but expected.tsv has no {Rosetta.RosettaPort} {runner} {source} row");
        }
        else if (want.Cases != c || want.Skipped != r.Skipped)
        {
            mismatches.Add($"{file}: cases={c} skipped={r.Skipped}, expected cases={want.Cases} skipped={want.Skipped}");
        }
    }

    // Print the source total and its skip reasons; every expected row of this runner
    // and source must have been reported.
    internal void Finish()
    {
        Emit($"{Prefix} TOTAL cases={cases} passed={passed} skipped={skipped} failed={failed}");
        foreach (var (tag, n) in skipReasons) Emit($"ROSETTA-SKIP {Rosetta.RosettaPort} {runner} {source} {n} {tag}");
        CheckRows(reported);
    }

    // Every expected.tsv row of this runner and source is in files, and each of
    // files has a row.
    internal void CheckRows(ICollection<string> files)
    {
        foreach (string f in files.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!Rosetta.Shared.Expected.ContainsKey(runner + "\t" + source + "\t" + f))
            {
                mismatches.Add($"{f}: selected, but expected.tsv has no {Rosetta.RosettaPort} {runner} {source} row");
            }
        }
        string prefix = runner + "\t" + source + "\t";
        int rows = 0;
        foreach (string key in Rosetta.Shared.ExpectedKeys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
        {
            rows++;
            string f = key.Substring(prefix.Length);
            if (!files.Contains(f)) mismatches.Add($"expected.tsv row never run: {runner} {source} {f}");
        }
        if (rows == 0) mismatches.Add($"expected.tsv has no {Rosetta.RosettaPort} {runner} {source} rows");
    }

    private void PrintMismatches()
    {
        foreach (string m in mismatches) Emit($"ROSETTA-MISMATCH {Rosetta.RosettaPort} {runner} {source} {m}");
    }

    // The test-side verdict: cases ran, no failures, no count mismatches.
    internal void AssertClean()
    {
        PrintMismatches();
        foreach (string f in failures) log("FAIL: " + f);
        Assert.True(cases > 0, $"{runner} {source}: no Rosetta cases ran");
        Assert.True(failed == 0, $"{runner} {source}: {failed} Rosetta cases failed");
        Assert.True(mismatches.Count == 0, $"{runner} {source}: {mismatches.Count} mismatch(es) against expected.tsv (see ROSETTA-MISMATCH)");
    }

    // The verdict for a selection-only check (no cases run).
    internal void AssertSelection()
    {
        PrintMismatches();
        Assert.True(mismatches.Count == 0, $"{runner} {source}: the selected files differ from expected.tsv (see ROSETTA-MISMATCH)");
    }
}

// One runner over the shared run set: the body of each per-source and
// per-native-file test.
internal static class RosettaRun
{
    // The cases one runner runs from one corpus file, minus its runner.exclude tokens.
    internal static List<RosettaCase> Cases(string runner, string source, string file)
    {
        string path = Path.Combine(Rosetta.ResourcesPath, source, file);
        List<RosettaCase> all = source switch
        {
            "dectest" => Rosetta.loadDectestFile(path),
            "fptest" => File.ReadLines(path).Select(Rosetta.parseFptestLine).Where(c => c != null).Select(c => c!).ToList(),
            "cairo" => File.ReadLines(path).Select(Rosetta.parseCairoLine).Where(c => c != null).Select(c => c!).ToList(),
            "intel" => File.ReadLines(path).Select(Rosetta.parseIntelLine).Where(c => c != null).Select(c => c!).ToList(),
            "native" => Rosetta.loadNativeFile(path),
            _ => throw new ArgumentException($"unknown Rosetta source '{source}'"),
        };
        return all.Where(c => !Rosetta.sharedExcludes(runner, source, c.Token)).ToList();
    }

    // dectest, fptest, Intel or cairo: every file in files.index, then the source total.
    internal static void Source(string runner, string source, Func<List<RosettaCase>, RosettaResult> run, Action<string> log)
    {
        var report = new RosettaReport(runner, source, log);
        foreach (string file in Rosetta.sharedFiles(source)) report.File(file, run(Cases(runner, source, file)));
        report.Finish();
        report.AssertClean();
    }

    // One native file (a theory runs them in parallel).
    internal static void NativeFile(string runner, string file, Func<List<RosettaCase>, RosettaResult> run, Action<string> log)
    {
        var report = new RosettaReport(runner, "native", log);
        report.File(file, run(Cases(runner, "native", file)));
        report.AssertClean();
    }

    // The native files this runner runs (native.index minus native.exclude) are
    // exactly expected.tsv's native rows for it; logs the exclusions.
    internal static void NativeSelection(string runner, Action<string> log)
    {
        var files = NativeCorpus.Files(Rosetta.ResourcesPath, runner, log).Select(p => Path.GetFileName(p)!).ToList();
        var report = new RosettaReport(runner, "native", log);
        report.CheckRows(files);
        report.AssertSelection();
    }

    // The native files this runner runs, for a theory.
    internal static IEnumerable<object[]> NativeFiles(string runner) =>
        NativeCorpus.Files(Rosetta.ResourcesPath, runner, _ => { }).Select(p => new object[] { Path.GetFileName(p)! });
}

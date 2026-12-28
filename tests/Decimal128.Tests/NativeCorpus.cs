// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;

namespace Decimal128.Tests;

// The native corpus files a Rosetta runner runs: every file in
// resources/rosetta/native.index, minus this port's lines in
// resources/rosetta/native.exclude (NativeCorpusExclusionWorkOrder.md). Ports
// never list native/ themselves, so excluding or re-enabling a file is a change
// in decimal128-resources only.
//
// native.exclude lines: `<port>[:<runner>] <file> <reason>`, `#` comments. A line
// without a runner applies to every runner of the port. Errors (D-4): an
// exclusion of ours naming a file not in the index, an exclusion with no reason,
// an index entry with no file on disk. Mirrors the Swift reference
// (Tests/Decimal128Tests/rosetta/NativeCorpus.swift). Shared with
// Decimal128.Net11.Rosetta (runner "net11") by a linked Compile item.
internal static class NativeCorpus
{
    internal const string Port = "csharp-bid";

    internal sealed class Selection
    {
        internal readonly List<string> Run = new();
        internal readonly List<(string File, string Reason)> Excluded = new();
    }

    internal sealed class NativeCorpusException : Exception
    {
        internal NativeCorpusException(string message) : base(message) { }
    }

    // Lines that are not blank or # comments, trimmed, with 1-based numbers.
    private static List<(int Number, string Text)> contentLines(string text)
    {
        var outLines = new List<(int, string)>();
        string[] raw = text.Split('\n');
        for (int i = 0; i < raw.Length; i++)
        {
            string t = raw[i].Trim();
            if ((t.Length == 0) || t.StartsWith('#'))
            {
                continue;
            }
            outLines.Add((i + 1, t));
        }
        return outLines;
    }

    private static readonly char[] Blanks = { ' ', '\t' };

    // The selection for port/runner from the two files' text. Pure: no disk access.
    internal static Selection Select(string index, string exclude, string port, string runner)
    {
        var files = new List<string>();
        foreach (var (_, t) in contentLines(index))
        {
            files.Add(t);
        }
        var sel = new Selection();
        var excluded = new List<string>();
        foreach (var (n, t) in contentLines(exclude))
        {
            string[] fields = t.Split(Blanks, 3, StringSplitOptions.RemoveEmptyEntries);
            string scope = fields[0];
            int colon = scope.IndexOf(':');
            string linePort = (colon < 0) ? scope : scope.Substring(0, colon);
            string lineRunner = (colon < 0) ? "" : scope.Substring(colon + 1);
            if ((linePort != port) || ((lineRunner.Length != 0) && (lineRunner != runner)))
            {
                continue; // another port's or another runner's line
            }
            if ((fields.Length < 3) || (fields[2].Trim().Length == 0))
            {
                throw new NativeCorpusException($"native.exclude:{n}: exclusion has no reason");
            }
            if (!files.Contains(fields[1]))
            {
                throw new NativeCorpusException($"native.exclude:{n}: {fields[1]} is not in native.index (stale exclusion)");
            }
            if (!excluded.Contains(fields[1]))
            {
                excluded.Add(fields[1]);
                sel.Excluded.Add((fields[1], fields[2].Trim()));
            }
        }
        foreach (string f in files)
        {
            if (!excluded.Contains(f))
            {
                sel.Run.Add(f);
            }
        }
        return sel;
    }

    // The paths to run for one of this port's runners ("core", "wrapper" or
    // "net11"), read from <rosetta>/native.index and native.exclude; checks every
    // indexed file exists and writes the run count and each exclusion with its
    // reason to `log` (D-6).
    internal static List<string> Files(string rosetta, string runner, Action<string> log)
    {
        string index = File.ReadAllText(Path.Combine(rosetta, "native.index"));
        string exclude = File.ReadAllText(Path.Combine(rosetta, "native.exclude"));
        Selection sel = Select(index, exclude, Port, runner);
        var paths = new List<string>();
        foreach (string f in sel.Run)
        {
            string p = Path.Combine(rosetta, "native", f);
            if (!File.Exists(p))
            {
                throw new NativeCorpusException($"native.index lists {f}, which is not in native/");
            }
            paths.Add(p);
        }
        if (paths.Count == 0)
        {
            throw new NativeCorpusException($"native.index selects no files for {Port}:{runner}");
        }
        log($"native {runner}: {sel.Run.Count} files, {sel.Excluded.Count} excluded");
        foreach (var (file, reason) in sel.Excluded)
        {
            log($"    excluded {file}: {reason}");
        }
        return paths;
    }
}

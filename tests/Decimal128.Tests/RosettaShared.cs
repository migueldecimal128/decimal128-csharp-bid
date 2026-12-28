// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Decimal128.Tests;

// Rosetta — the shared run set (RosettaHarnessAlignmentWorkOrder.md R-1..R-4).
//
// What this harness runs from the dectest, fptest and Intel corpora is data in
// the resources submodule (resources/rosetta), read here, not tables in this
// port:
//
//   files.index      the corpus files
//   <source>.map     scope filters + operator include (-> canonical op) / exclude
//   <source>.skip    per-line skips, each with a reason tag
//   runner.exclude   operators one port's runner does not run
//   expected.tsv     exact cases / skipped per port x runner x source x file
//
// The only local table is rosettaCanonical: canonical op name -> this harness's
// dispatch token (C# dispatches on strings). dectest overrides two entries:
// dectest abs and minus run value-only, as Swift's dectestValueOnly rule does
// (their dectest vectors carry parse-time flags the quiet arms don't model). An
// include value missing from the table is a load error;
// TestRosettaIncludeTargetsHaveArity checks every token it names has an arm. A
// load error never throws here: the data is then empty, every count check
// fails, and TestRosettaSharedDataLoads names it.
public partial class Rosetta
{
    internal const string RosettaPort = "csharp-bid";

    internal static readonly string[] RosettaMappedSources = { "dectest", "fptest", "intel", "cairo" };

    // Canonical op name -> this harness's dispatch token.
    internal static readonly Dictionary<string, string> rosettaCanonical = new()
    {
        ["d128_abs"] = "d128_abs",
        ["d128_add_ctx"] = "add",
        ["d128_apply_ctx"] = "apply",
        ["d128_compareSignaling_ctx"] = "comparesig",
        ["d128_compareTotal"] = "comparetotal",
        ["d128_compareTotalMag"] = "comparetotmag",
        ["d128_compare_ctx"] = "compare",
        ["d128_copy"] = "d128_copy",
        ["d128_copySign"] = "copysign",
        ["d128_divideInteger_ctx"] = "divideint",
        ["d128_divide_ctx"] = "divide",
        ["d128_exp10_ctx"] = "d128_exp10_ctx",
        ["d128_exp2_ctx"] = "d128_exp2_ctx",
        ["d128_exp_ctx"] = "d128_exp_ctx",
        ["d128_expm1_ctx"] = "d128_expm1_ctx",
        ["d128_fma_ctx"] = "fma",
        // Cairo `*-`, the fused a*b - c. Test-only: not a core or wrapper entry
        // point; the arms compose it from fma (CairoVectorsWorkOrder.md C-4, D-1).
        ["d128_fms_ctx"] = "fms",
        ["d128_fromInt64"] = "from_int64",
        ["d128_fromUInt64"] = "from_uint64",
        ["d128_hypot_ctx"] = "d128_hypot_ctx",
        ["d128_ieeeClass"] = "class",
        ["d128_isEqual_ctx"] = "d128_isEqual_ctx",
        ["d128_isFinite"] = "d128_isFinite",
        ["d128_isGreaterEqualSignaling_ctx"] = "d128_isGreaterEqualSignaling_ctx",
        ["d128_isGreaterEqual_ctx"] = "d128_isGreaterEqual_ctx",
        ["d128_isGreaterSignaling_ctx"] = "d128_isGreaterSignaling_ctx",
        ["d128_isGreaterUnorderedSignaling_ctx"] = "d128_isGreaterUnorderedSignaling_ctx",
        ["d128_isGreaterUnordered_ctx"] = "d128_isGreaterUnordered_ctx",
        ["d128_isGreater_ctx"] = "d128_isGreater_ctx",
        ["d128_isInf"] = "d128_isInf",
        ["d128_isLessEqualSignaling_ctx"] = "d128_isLessEqualSignaling_ctx",
        ["d128_isLessEqual_ctx"] = "d128_isLessEqual_ctx",
        ["d128_isLessSignaling_ctx"] = "d128_isLessSignaling_ctx",
        ["d128_isLessUnorderedSignaling_ctx"] = "d128_isLessUnorderedSignaling_ctx",
        ["d128_isLessUnordered_ctx"] = "d128_isLessUnordered_ctx",
        ["d128_isLess_ctx"] = "d128_isLess_ctx",
        ["d128_isNaN"] = "d128_isNaN",
        ["d128_isNormal"] = "d128_isNormal",
        ["d128_isNotEqual_ctx"] = "d128_isNotEqual_ctx",
        ["d128_isNotGreaterSignaling_ctx"] = "d128_isNotGreaterSignaling_ctx",
        ["d128_isNotGreater_ctx"] = "d128_isNotGreater_ctx",
        ["d128_isNotLessSignaling_ctx"] = "d128_isNotLessSignaling_ctx",
        ["d128_isNotLess_ctx"] = "d128_isNotLess_ctx",
        ["d128_isOrdered_ctx"] = "d128_isOrdered_ctx",
        ["d128_isSignaling"] = "d128_isSignaling",
        ["d128_isSigned"] = "d128_isSigned",
        ["d128_isSubnormal"] = "d128_isSubnormal",
        ["d128_isUnordered_ctx"] = "d128_isUnordered_ctx",
        ["d128_isZero"] = "d128_isZero",
        ["d128_log_ctx"] = "d128_log_ctx",
        ["d128_logp1_ctx"] = "d128_logp1_ctx",
        ["d128_log10_ctx"] = "d128_log10_ctx",
        ["d128_log2_ctx"] = "d128_log2_ctx",
        ["d128_logB_ctxnull"] = "logb",
        ["d128_maximumMagnitudeNumber_ctx"] = "d128_maximumMagnitudeNumber_ctx",
        ["d128_maximumNumber_ctx"] = "d128_maximumNumber_ctx",
        ["d128_minimumMagnitudeNumber_ctx"] = "d128_minimumMagnitudeNumber_ctx",
        ["d128_minimumNumber_ctx"] = "d128_minimumNumber_ctx",
        ["d128_multiply_ctx"] = "multiply",
        ["d128_negate"] = "d128_negate",
        ["d128_nextDown_ctxnull"] = "nextminus",
        ["d128_nextUp_ctxnull"] = "nextplus",
        ["d128_parse_ctx"] = "parse_ctx",
        ["d128_pow_ctx"] = "d128_pow_ctx",
        ["d128_quantexp"] = "d128_quantexp",
        ["d128_quantize_ctx"] = "quantize",
        ["d128_remainderNear_ctx"] = "remaindernear",
        ["d128_remainderTrunc_ctx"] = "remainder",
        ["d128_roundToIntegralSignalInexact"] = "tointegralx",
        ["d128_roundToIntegral_ctx"] = "round_integral_mode",
        ["d128_round_integral_nearest_away"] = "d128_round_integral_nearest_away",
        ["d128_round_integral_nearest_even"] = "d128_round_integral_nearest_even",
        ["d128_round_integral_negative"] = "d128_round_integral_negative",
        ["d128_round_integral_positive"] = "d128_round_integral_positive",
        ["d128_round_integral_zero"] = "d128_round_integral_zero",
        ["d128_sameQuantum"] = "samequantum",
        ["d128_scaleB_ctxnull"] = "scaleb",
        ["d128_sqrt_ctx"] = "squareroot",
        ["d128_stripTrailingZeros"] = "reduce",
        ["d128_subtract_ctx"] = "subtract",
        ["d128_toEngString"] = "toeng",
        ["d128_toInt64SignalInexact_ctx"] = "to_int64_xmode",
        ["d128_toString"] = "tosci",
        ["d128_to_int64_ceil"] = "d128_to_int64_ceil",
        ["d128_to_int64_floor"] = "d128_to_int64_floor",
        ["d128_to_int64_int"] = "d128_to_int64_int",
        ["d128_to_int64_rnint"] = "d128_to_int64_rnint",
        ["d128_to_int64_rninta"] = "d128_to_int64_rninta",
        ["d128_to_int64_xceil"] = "d128_to_int64_xceil",
        ["d128_to_int64_xfloor"] = "d128_to_int64_xfloor",
        ["d128_to_int64_xint"] = "d128_to_int64_xint",
        ["d128_to_int64_xrnint"] = "d128_to_int64_xrnint",
        ["d128_to_int64_xrninta"] = "d128_to_int64_xrninta",
        ["d128_to_uint64_ceil"] = "d128_to_uint64_ceil",
        ["d128_to_uint64_floor"] = "d128_to_uint64_floor",
        ["d128_to_uint64_int"] = "d128_to_uint64_int",
        ["d128_to_uint64_rnint"] = "d128_to_uint64_rnint",
        ["d128_to_uint64_rninta"] = "d128_to_uint64_rninta",
        ["d128_to_uint64_xceil"] = "d128_to_uint64_xceil",
        ["d128_to_uint64_xfloor"] = "d128_to_uint64_xfloor",
        ["d128_to_uint64_xint"] = "d128_to_uint64_xint",
        ["d128_to_uint64_xrnint"] = "d128_to_uint64_xrnint",
        ["d128_to_uint64_xrninta"] = "d128_to_uint64_xrninta",
        ["d128_totalOrder"] = "d128_totalOrder",
        ["d128_totalOrderMag"] = "d128_totalOrderMag",
    };

    // rosettaCanonical overrides for one source.
    internal static readonly Dictionary<string, Dictionary<string, string>> rosettaCanonicalBySource = new()
    {
        ["dectest"] = new()
        {
            ["d128_abs"] = "abs",
            ["d128_negate"] = "minus",
        },
    };

    internal static bool tokenForCanonical(string source, string canonical, out string token)
    {
        if (rosettaCanonicalBySource.TryGetValue(source, out var over) && over.TryGetValue(canonical, out token!))
        {
            return true;
        }
        return rosettaCanonical.TryGetValue(canonical, out token!);
    }

    internal sealed class SharedMap
    {
        internal readonly Dictionary<string, string> Scope = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, string> Include = new(StringComparer.Ordinal); // corpus token -> canonical op
        internal readonly Dictionary<string, string> Exclude = new(StringComparer.Ordinal);
    }

    internal sealed class SharedSkips
    {
        internal readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal); // exact trimmed line -> tag
        internal readonly List<(string Tag, HashSet<string> Ops, string Attribute)> Attrs = new();
    }

    internal sealed class SharedData
    {
        internal readonly Dictionary<string, List<string>> Files = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, SharedMap> Maps = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, SharedSkips> Skips = new(StringComparer.Ordinal);
        internal readonly List<(string Port, string Runner, string Source, string Token)> Exclusions = new();
        internal readonly Dictionary<string, (int Cases, int Skipped)> Expected = new(StringComparer.Ordinal); // "runner\tsource\tfile"
        internal readonly List<string> ExpectedKeys = new();
        internal readonly List<string> Errors = new();
    }

    private static readonly Lazy<SharedData> sharedData = new(loadSharedData);

    internal static SharedData Shared => sharedData.Value;

    // The dispatch token for an included corpus token of source, or null when the
    // token is excluded, out of scope or undecided.
    internal static string? sharedOpFor(string source, string token)
    {
        if (!Shared.Maps.TryGetValue(source, out var m) || !m.Include.TryGetValue(token, out string? canonical))
        {
            return null;
        }
        return tokenForCanonical(source, canonical, out string t) ? t : null;
    }

    internal static string sharedScope(string source, string rule) =>
        Shared.Maps.TryGetValue(source, out var m) && m.Scope.TryGetValue(rule, out string? v) ? v : "";

    internal static IReadOnlyList<string> sharedFiles(string source) =>
        Shared.Files.TryGetValue(source, out var f) ? f : new List<string>();

    // True iff this port's runner does not run token of source (native: a canonical
    // op name).
    internal static bool sharedExcludes(string runner, string source, string token) =>
        Shared.Exclusions.Any(e => e.Port == RosettaPort && e.Source == source && e.Token == token
                                   && (e.Runner.Length == 0 || e.Runner == runner));

    // The reason tag of the per-line skip that drops c, or null.
    internal static string? sharedSkipTag(RosettaCase c)
    {
        string src = c.Src switch
        {
            Source.Dectest => "dectest",
            Source.Fptest => "fptest",
            Source.Intel => "intel",
            Source.Cairo => "cairo",
            _ => "",
        };
        if (!Shared.Skips.TryGetValue(src, out var sk)) return null;
        string t = c.Text.Trim();
        if (sk.Attrs.Count > 0)
        {
            string[] tokens = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var a in sk.Attrs)
            {
                if (tokens.Length > 0 && a.Ops.Contains(tokens[0]) && tokens.Contains(a.Attribute)) return a.Tag;
            }
        }
        return sk.Lines.TryGetValue(t, out string? tag) ? tag : null;
    }

    // Per-line skips are the shared data's (also used by the net11 program).
    internal static bool shouldSkip(RosettaCase c) => sharedSkipTag(c) != null;

    // MARK: - Load

    private static IEnumerable<(int N, string Text)> dataLines(string text)
    {
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.Length > 0 && !t.StartsWith('#')) yield return (i + 1, lines[i]);
        }
    }

    // Split on tabs into exactly count fields (the last keeps any further tabs), or
    // null when there are fewer or one is blank.
    private static string[]? tabFields(string line, int count)
    {
        string[] parts = line.Split('\t', count);
        if (parts.Length != count) return null;
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i].Trim();
            if (parts[i].Length == 0) return null;
        }
        return parts;
    }

    private static SharedData loadSharedData()
    {
        var d = new SharedData();
        string? read(string name, bool optional)
        {
            string path = Path.Combine(ResourcesPath, name);
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (!optional) d.Errors.Add($"{name}: {e.Message}");
                return null;
            }
        }
        string? files = read("files.index", false);
        if (files != null)
        {
            foreach (var (n, line) in dataLines(files))
            {
                var f = tabFields(line, 2);
                if (f == null)
                {
                    d.Errors.Add($"files.index:{n}: expected <source>\\t<file>");
                    continue;
                }
                if (!d.Files.TryGetValue(f[0], out var list)) d.Files[f[0]] = list = new List<string>();
                list.Add(f[1]);
            }
        }
        foreach (string src in RosettaMappedSources)
        {
            var m = new SharedMap();
            d.Maps[src] = m;
            string? map = read(src + ".map", false);
            if (map != null)
            {
                foreach (var (n, line) in dataLines(map))
                {
                    string at = $"{src}.map:{n}";
                    var f = tabFields(line, 3);
                    if (f == null)
                    {
                        d.Errors.Add(at + ": expected 3 tab-separated fields");
                        continue;
                    }
                    switch (f[0])
                    {
                        case "scope":
                            m.Scope[f[1]] = f[2];
                            break;
                        case "include":
                            if (!tokenForCanonical(src, f[2], out _))
                            {
                                d.Errors.Add($"{at}: {f[1]} includes {f[2]}, which has no entry in rosettaCanonical");
                                break;
                            }
                            m.Include[f[1]] = f[2];
                            break;
                        case "exclude":
                            m.Exclude[f[1]] = f[2];
                            break;
                        default:
                            d.Errors.Add($"{at}: unknown entry kind '{f[0]}'");
                            break;
                    }
                }
            }
            var sk = new SharedSkips();
            d.Skips[src] = sk;
            string? skip = read(src + ".skip", true); // fptest has no skip file
            if (skip != null)
            {
                foreach (var (n, line) in dataLines(skip))
                {
                    string at = $"{src}.skip:{n}";
                    if (line.StartsWith('=')) continue; // a reason definition; the tag is what we report
                    if (line.StartsWith("line\t", StringComparison.Ordinal))
                    {
                        var f = tabFields(line, 3);
                        if (f == null) d.Errors.Add(at + ": expected line\\t<tag>\\t<line>");
                        else sk.Lines[f[2]] = f[1];
                    }
                    else if (line.StartsWith("attr\t", StringComparison.Ordinal))
                    {
                        var f = tabFields(line, 4);
                        if (f == null) d.Errors.Add(at + ": expected attr\\t<tag>\\t<ops>\\t<attribute>");
                        else sk.Attrs.Add((f[1], new HashSet<string>(f[2].Split(','), StringComparer.Ordinal), f[3]));
                    }
                    else
                    {
                        d.Errors.Add(at + ": unknown entry");
                    }
                }
            }
        }
        string? excl = read("runner.exclude", false);
        if (excl != null)
        {
            foreach (var (n, line) in dataLines(excl))
            {
                var f = tabFields(line, 4);
                if (f == null)
                {
                    d.Errors.Add($"runner.exclude:{n}: expected 4 tab-separated fields");
                    continue;
                }
                int colon = f[0].IndexOf(':');
                d.Exclusions.Add(colon < 0 ? (f[0], "", f[1], f[2]) : (f[0].Substring(0, colon), f[0].Substring(colon + 1), f[1], f[2]));
            }
        }
        string? expected = read("expected.tsv", false);
        if (expected != null)
        {
            foreach (var (n, line) in dataLines(expected))
            {
                var f = tabFields(line, 6);
                if (f == null)
                {
                    d.Errors.Add($"expected.tsv:{n}: expected 6 tab-separated fields");
                    continue;
                }
                if (f[0] != RosettaPort) continue;
                if (!int.TryParse(f[4], out int cases) || !int.TryParse(f[5], out int skipped))
                {
                    d.Errors.Add($"expected.tsv:{n}: counts are not integers");
                    continue;
                }
                string key = f[1] + "\t" + f[2] + "\t" + f[3];
                d.Expected[key] = (cases, skipped);
                d.ExpectedKeys.Add(key);
            }
            if (d.Expected.Count == 0) d.Errors.Add("expected.tsv: no rows for port " + RosettaPort);
        }
        return d;
    }
}

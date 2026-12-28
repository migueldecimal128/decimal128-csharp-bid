// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Decimal128.Tests;   // shared front-end: Rosetta as FrontEnd (loaders, codec), RosettaCase
using FrontEnd = Decimal128.Tests.Rosetta;

namespace Decimal128.Net11.Rosetta;

// Rosetta conformance DIFF against .NET 11 System.Numerics.Decimal128 — Pass 1.
//
// Drives the same five corpora Rosetta runs against the port, through MsDispatch
// (value-only, ties-to-even-only). Reports pass / fail / undecided and skips
// broken down by reason. GREEN for Pass 1 == 0 undecided AND 0 fail; the large
// skip buckets (non-TTE, NaN-result, no-MS-API) are expected and counted.
internal static class Program
{
    private static int Main()
    {
        string res = FrontEnd.ResourcesPath;
        Console.WriteLine($"resources: {res}\n");

        var grand = new Tally();
        grand.Merge(runCorpus("native", loadNative(res)));
        grand.Merge(runCorpus("dectest", loadDectest(res)));
        grand.Merge(runCorpus("fptest", loadFptest(res)));
        grand.Merge(runCorpus("intel", loadIntel(res)));
        grand.Merge(runCorpus("cairo", loadCairo(res)));

        Console.WriteLine("\n================ GRAND TOTAL ================");
        grand.Print("all corpora");

        if (grand.CohortDiv > 0)
            Console.WriteLine($"\nFINDING 1 — MS min/max cohort divergence: {grand.CohortDiv} cases where MS " +
                              "returns the CORRECT VALUE but a different cohort member (quantum) than GDAS for " +
                              "equal operands (min: +→smaller exp/−→larger; max mirror). 0 wrong-value cases. " +
                              "PERMITTED: IEEE 754-2019 §9.6 NOTE leaves decimal min/max quantum implementation-defined.");

        int totalOrderGap = grand.ExcludeReasonCount("totalOrder");
        if (totalOrderGap > 0)
            Console.WriteLine($"\nFINDING 2 — no IEEE §5.10 totalOrder: {totalOrderGap} total-order vectors " +
                              "(comparetotal/…mag, d128_totalOrder/…Mag) excluded because MS Decimal128.CompareTo " +
                              "is a value order (IComparable, consistent with ==), NOT totalOrder — it collapses " +
                              "cohort members (1 vs 1.0) and ±0 to equal and orders NaNs differently. §5.10 IS " +
                              "fully specified, so this is a genuine capability gap.");

        int nanSign = grand.ExcludeReasonCount("canonical -NaN");
        if (nanSign > 0)
            Console.WriteLine($"\nFINDING 3 — negative canonical NaN: MS.Parse of unsigned \"NaN\" yields a " +
                              $"NEGATIVE qNaN ({nanSign} cases), and Decimal128.NaN itself is -NaN (0xFC00…), " +
                              "where GDAS/the port use +NaN. IEEE leaves an unsigned-NaN's sign implementation-" +
                              "defined, so permitted — but a bit-level divergence worth noting.");

        int rec92Value = grand.ExcludeReasonCount("recommended-op value divergence");
        if (rec92Value > 0)
            Console.WriteLine($"\nFINDING 4 — §9.2 recommended-op value divergences: {rec92Value} vectors where the MS " +
                              "exp/ln/log10/pow/rootn/lnp1/log2p1/log10p1/expm1/exp10m1 value differs from the corpus " +
                              "expectation (IEEE 754-2019 §9.2 " +
                              "recommends but does not require correct rounding). Against MS: Log/Log10 lose ~27 of 34 " +
                              "digits near 1 (no log1p-style path: Log10(1+1e-32) is off from the 7th digit), and " +
                              "Pow(sNaN, 0) returns 1 without signaling. MS RootN is not always correctly rounded: " +
                              "rootn(9.514E-2804, 6) and rootn(-3E-3300, -13) are 1 ulp off (results just past a " +
                              "midpoint; corpus values checked at 400 digits). The former port-side rootn divergences " +
                              "are gone: rootn(27,-3) and rootn(2,-2^31) are corrected in the corpus " +
                              "(RootnGeneralNWorkOrder.md). The near-1 family (LogP1ExpM1WorkOrder.md §5.2): " +
                              "LogP1/Log2P1/Log10P1 are right away from x = -1 but lose up to ~27 of 34 digits as x " +
                              "approaches -1 (LogP1(-1+1E-34) is off from the 6th digit; Log10P1(-0.999999) misses " +
                              "the exact -6), plus 1-ulp LogP1 misses at tiny x; ExpM1/Exp10M1 misses are all 1 ulp.");

        int rec92Quant = grand.ExcludeReasonCount("recommended-op quantum divergence");
        if (rec92Quant > 0)
            Console.WriteLine($"\nFINDING 5 — §9.2 recommended-op quantum divergence: {rec92Quant} vectors where MS " +
                              "returns the CORRECT VALUE as the full-precision cohort member (34 digits, e.g. pown(3,2) = " +
                              "9.000000000000000000000000000000000) where GDAS/the port use the ideal exponent (9). " +
                              "Value-correct; quantum-choice divergence on exact results.");

        // Green criterion: no undecided ops, no value mismatches on included ops.
        // (Pass 2: binary-arith NaN oracle is live; unary/copysign NaN still deferred.)
        SerdeXchk.report();
        bool green = (grand.Fail == 0) && (grand.Undecided == 0);
        Console.WriteLine(green
            ? "\nGREEN — 0 undecided, 0 value mismatches on included ops."
            : $"\nNOT GREEN — {grand.Undecided} undecided, {grand.Fail} value mismatch(es).");
        return green ? 0 : 1;
    }

    private static Tally runCorpus(string name, List<RosettaCase> cases)
    {
        var t = new Tally();
        foreach (RosettaCase c in cases)
        {
            var (v, detail) = MsDispatch.Run(c);
            t.Add(v, detail, c);
        }
        t.Print(name + " corpus (" + cases.Count + " cases)");
        return t;
    }

    // ---- corpus loading (mirrors the five [Fact] loaders, via the shared front-end) ----

    private static List<RosettaCase> loadNative(string res)
    {
        var all = new List<RosettaCase>();
        // native.index minus this port's net11 exclusions (NativeCorpus.cs).
        foreach (string f in NativeCorpus.Files(res, "net11", Console.WriteLine))
            all.AddRange(FrontEnd.loadNativeFile(f));
        return all;
    }

    private static List<RosettaCase> loadDectest(string res)
    {
        var all = new List<RosettaCase>();
        // The shared file list (resources/rosetta/files.index).
        foreach (string f in FrontEnd.sharedFiles("dectest"))
            all.AddRange(FrontEnd.loadDectestFile(Path.Combine(res, "dectest", f)));
        return all;
    }

    private static List<RosettaCase> loadFptest(string res)
    {
        var all = new List<RosettaCase>();
        foreach (string f in FrontEnd.sharedFiles("fptest"))
            foreach (string line in File.ReadLines(Path.Combine(res, "fptest", f)))
            {
                RosettaCase? c = FrontEnd.parseFptestLine(line);
                if (c != null) all.Add(c);
            }
        return all;
    }

    private static List<RosettaCase> loadCairo(string res)
    {
        var all = new List<RosettaCase>();
        foreach (string f in FrontEnd.sharedFiles("cairo"))
            foreach (string line in File.ReadLines(Path.Combine(res, "cairo", f)))
            {
                RosettaCase? c = FrontEnd.parseCairoLine(line);
                if (c != null) all.Add(c);
            }
        return all;
    }

    private static List<RosettaCase> loadIntel(string res)
    {
        var all = new List<RosettaCase>();
        foreach (string line in File.ReadLines(Path.Combine(res, "intel", "readtest.in")))
        {
            RosettaCase? c = FrontEnd.parseIntelLine(line);
            if (c != null) all.Add(c);
        }
        return all;
    }
}

internal sealed class Tally
{
    internal int Pass, Fail, FailCohort, FailValue, Undecided, NonTte, NaNResult, TrapWrap, CohortDiv, Excluded, Unsupported;
    private readonly Dictionary<string, int> excludeByReason = new();
    private readonly Dictionary<string, int> undecidedByOp = new();
    private readonly Dictionary<string, int> failByOp = new();
    private readonly Dictionary<string, int> unsupportedByReason = new();
    private readonly List<string> failSamples = new();

    internal void Add(Verdict v, string detail, RosettaCase c)
    {
        switch (v)
        {
            case Verdict.Pass: Pass++; break;
            case Verdict.Fail:
                Fail++;
                if (detail.StartsWith("[COHORT]")) FailCohort++;
                else if (detail.StartsWith("[VALUE]")) FailValue++;
                string tag = detail.StartsWith("[COHORT]") ? "[COHORT] " : detail.StartsWith("[VALUE]") ? "[VALUE] " : "";
                failByOp[tag + c.Operation] = failByOp.GetValueOrDefault(tag + c.Operation) + 1;
                // COHORT fails are a bulk pattern (see fails-by-op); keep the sample slots for
                // the individually-interesting VALUE/untagged mismatches.
                if (!detail.StartsWith("[COHORT]") && failSamples.Count < 60)
                    failSamples.Add($"[{c.Src}] {c.Operation}: {c.Text.Trim()} :: {detail}");
                break;
            case Verdict.Undecided:
                Undecided++;
                undecidedByOp[c.Operation] = undecidedByOp.GetValueOrDefault(c.Operation) + 1;
                break;
            case Verdict.SkipNonTte: NonTte++; break;
            case Verdict.SkipNaNResult: NaNResult++; break;
            case Verdict.SkipTrapWrap: TrapWrap++; break;
            case Verdict.SkipCohortDiv: CohortDiv++; break;
            case Verdict.SkipUnsupported:
                Unsupported++;
                unsupportedByReason[detail + " (" + c.Operation + ")"] = unsupportedByReason.GetValueOrDefault(detail + " (" + c.Operation + ")") + 1;
                break;
            case Verdict.SkipExcluded:
                Excluded++;
                excludeByReason[detail] = excludeByReason.GetValueOrDefault(detail) + 1;
                break;
        }
    }

    internal void Merge(Tally o)
    {
        Pass += o.Pass; Fail += o.Fail; FailCohort += o.FailCohort; FailValue += o.FailValue; Undecided += o.Undecided;
        NonTte += o.NonTte; NaNResult += o.NaNResult; TrapWrap += o.TrapWrap; CohortDiv += o.CohortDiv; Excluded += o.Excluded; Unsupported += o.Unsupported;
        foreach (var kv in o.excludeByReason) excludeByReason[kv.Key] = excludeByReason.GetValueOrDefault(kv.Key) + kv.Value;
        foreach (var kv in o.undecidedByOp) undecidedByOp[kv.Key] = undecidedByOp.GetValueOrDefault(kv.Key) + kv.Value;
        foreach (var kv in o.failByOp) failByOp[kv.Key] = failByOp.GetValueOrDefault(kv.Key) + kv.Value;
        foreach (var kv in o.unsupportedByReason) unsupportedByReason[kv.Key] = unsupportedByReason.GetValueOrDefault(kv.Key) + kv.Value;
        foreach (string s in o.failSamples) if (failSamples.Count < 60) failSamples.Add(s);
    }

    internal void Print(string label)
    {
        int run = Pass + Fail;
        int skip = NonTte + NaNResult + TrapWrap + CohortDiv + Excluded + Unsupported;
        string failBreak = Fail > 0 ? $" (cohort {FailCohort}, VALUE {FailValue})" : "";
        Console.WriteLine($"-- {label}: run {run} (pass {Pass}, FAIL {Fail}{failBreak}), undecided {Undecided}, skip {skip} " +
                          $"[nonTTE {NonTte}, NaN-result {NaNResult}, trapWrap {TrapWrap}, minmax-cohort {CohortDiv}, excluded {Excluded}, badArity {Unsupported}]");
        if (undecidedByOp.Count > 0)
        {
            Console.WriteLine("   UNDECIDED ops (must be added to include/exclude):");
            foreach (var kv in sortDesc(undecidedByOp)) Console.WriteLine($"     {kv.Value,7}  {kv.Key}");
        }
        if (excludeByReason.Count > 0 && label.StartsWith("all"))
        {
            Console.WriteLine("   excluded-by-reason:");
            foreach (var kv in sortDesc(excludeByReason)) Console.WriteLine($"     {kv.Value,7}  {kv.Key}");
        }
        if (failByOp.Count > 0 && label.StartsWith("all"))
        {
            Console.WriteLine("   fails-by-op:");
            foreach (var kv in sortDesc(failByOp)) Console.WriteLine($"     {kv.Value,7}  {kv.Key}");
        }
        if (unsupportedByReason.Count > 0 && label.StartsWith("all"))
        {
            Console.WriteLine("   badArity/unsupported-by-reason:");
            foreach (var kv in sortDesc(unsupportedByReason)) Console.WriteLine($"     {kv.Value,7}  {kv.Key}");
        }
        if (failSamples.Count > 0)
        {
            Console.WriteLine("   FAIL samples:");
            foreach (string s in failSamples) Console.WriteLine("     " + s);
        }
    }

    internal int ExcludeReasonCount(string sub)
    {
        int n = 0;
        foreach (var kv in excludeByReason) if (kv.Key.Contains(sub)) n += kv.Value;
        return n;
    }

    private static IEnumerable<KeyValuePair<string, int>> sortDesc(Dictionary<string, int> d)
    {
        var list = new List<KeyValuePair<string, int>>(d);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        return list;
    }
}

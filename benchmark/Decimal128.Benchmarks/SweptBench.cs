// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Cross-port SWEPT microbenchmark: the native decimal128 C# port averaged over a
// 4096-input operand distribution per op/band (bare `thru`), the headline
// methodology (www swept cross-port work order). Complements the fixed-operand
// best-case rows in D128VsSystemDecimal.
//
// Operands come from the shared string corpus decimal128-resources/swept/<profile>/
// (mounted at resources/, resolved from [CallerFilePath]), parsed ONCE in
// [GlobalSetup] with Decimal128.Parse — the SAME strings every port sweeps, so the
// numbers run over byte-identical operands (and identical to what the C bench
// sweeps). A band is a relation between the two operands: SQ/NQ/OQ/FQ (and P-fin's
// MIX) feed add AND sub, CP/WP/XP feed mul, CD/WD/XD/ET/PT feed div. Ops call the
// flag-free `_tte` rung (Add/Sub/Mul/Quo) — the same surface the fixed bench times.
//
// Each corpus band is exactly 4096 pairs (a power of two), so a loop-carried
// counter masked by 0xFFF selects the operand slot: this sweeps the whole
// distribution across BenchmarkDotNet's invocations AND defeats LICM/DCE (the JIT
// cannot hoist the pure struct op, and each method returns its result). BDN
// reports ns per single op directly — no divide-by-count needed.
//
// The magnitude profile (BenchmarkMatrix.md §2.1) is chosen by the SWEPT_PROFILE
// env var — P-gen (default, all 12 bands), P-fin (financial 64-bit: MIX + CP/WP +
// CD/WD/ET/PT), or P-max (wide-path stress: SQ/OQ/FQ + XP + XD). Each per-band
// method carries the profiles it belongs to as [BenchmarkCategory]; Program.cs
// filters the run to the active profile (AnyCategoriesFilter) and [GlobalSetup]
// loads only that profile's bands (from the same env var, inherited by BDN's
// benchmark child process). Bands whose names collide across profiles (SQ/OQ/FQ/
// XP/XD in both P-gen and P-max) reuse one method — only one profile runs per
// launch, so the fields hold the active profile's operands.
//
// Build & run:  dotnet run -c Release -- swept          (P-gen)
//               SWEPT_PROFILE=P-fin dotnet run -c Release -- swept

using System.IO;
using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Engines;
using D = Decimal128.Decimal128;
#if NET11_0_OR_GREATER
using Sys = System.Numerics.Decimal128;   // .NET 11 conformant IEEE 754-2019 decimal128 peer
#endif

// 15 measurement iterations so the reported statistic is a 15-sample MEDIAN (read by
// emit_csharp.py), matching the manual harnesses' odd 15-rep median — the cross-port
// estimator (robust to the one-sided right tail; a true single order statistic).
#if NET11_0_OR_GREATER
// Under net11 the run config (job + InProcess toolchain) is supplied by the net11
// runner's `swept` branch: BenchmarkDotNet 0.15.8 does not recognize the net11.0
// runtime moniker, so its default out-of-process CsProj toolchain throws — see the
// net11 Program. The 15-iteration median settings are applied there.
public class SweptBench
#else
[SimpleJob(RunStrategy.Throughput, warmupCount: 4, iterationCount: 15, launchCount: 1)]
public class SweptBench
#endif
{
    const int MASK = 0xFFF; // 4096 pairs per band ⇒ mask cycles 0..4095
    int tick;

    // Per-op optimization barrier — matches rust `black_box` / swift `opaque()`: route one
    // operand through a non-inlined identity so the JIT can't fold/LICM and consecutive
    // independent ops can't free-pipeline (which made the branch-free CP fast path and the
    // ET exact-early-out read below the add). Small fixed per-op tax like swift's opaque(),
    // negligible on the heavy bands; the point is cross-port comparability.
    [MethodImpl(MethodImplOptions.NoInlining)] static D Opaque(D x) => x;
    [MethodImpl(MethodImplOptions.NoInlining)] static decimal Opaque(decimal x) => x;
#if NET11_0_OR_GREATER
    [MethodImpl(MethodImplOptions.NoInlining)] static Sys Opaque(Sys x) => x;
#endif

    // Active magnitude profile — read from SWEPT_PROFILE in the benchmark process
    // (BDN's child inherits the parent environment), default P-gen.
    internal static string Profile =>
        System.Environment.GetEnvironmentVariable("SWEPT_PROFILE") is { Length: > 0 } p ? p : "P-gen";

    // The band set feasible under each magnitude profile (BenchmarkMatrix.md §2.1;
    // see decimal128-resources/swept/README.md). P-fin folds add/sub into the single
    // realistic MIX stream and drops the >19-digit XP/XD; P-max keeps only the
    // wide-path bands. Add/sub alignment bands are sign-split dataset pairs
    // (AddSubSignSplitWorkOrder): <band>_ss (same-sign) / <band>_os (opposite-sign),
    // identical magnitudes; each runs on BOTH add and sub so every cell is one path.
    // MIX stays blended by design (workload realism).
    internal static string[] ProfileBands(string profile) => profile switch
    {
        "P-gen" => new[] { "SQ_ss", "SQ_os", "NQ_ss", "NQ_os", "MQ_ss", "MQ_os", "OQ_ss", "OQ_os",
                           "FQ_ss", "FQ_os", "CP", "WP", "XP", "CD", "WD", "XD", "ET", "PT" },
        "P-fin" => new[] { "MIX", "CP", "WP", "CD", "WD", "ET", "PT" },
        "P-max" => new[] { "SQ_ss", "SQ_os", "OQ_ss", "OQ_os", "FQ_ss", "FQ_os", "XP", "XD" },
        // FMA is regime-based (3-operand self+lhs*rhs): FN (near ⇒ Barrett), FF (far ⇒ fits-128).
        "FMA" => new[] { "FN", "FF" },
        _ => throw new System.ArgumentException($"unknown SWEPT_PROFILE '{profile}' (expect P-gen|P-fin|P-max|FMA)"),
    };

    D[] sqSsX = default!, sqSsY = default!, sqOsX = default!, sqOsY = default!;
    D[] nqSsX = default!, nqSsY = default!, nqOsX = default!, nqOsY = default!;
    D[] mqSsX = default!, mqSsY = default!, mqOsX = default!, mqOsY = default!;
    D[] oqSsX = default!, oqSsY = default!, oqOsX = default!, oqOsY = default!;
    D[] fqSsX = default!, fqSsY = default!, fqOsX = default!, fqOsY = default!;
    D[] mixX = default!, mixY = default!;
    D[] cpX = default!, cpY = default!, wpX = default!, wpY = default!, xpX = default!, xpY = default!;
    D[] cdX = default!, cdY = default!, wdX = default!, wdY = default!, xdX = default!, xdY = default!;
    D[] etX = default!, etY = default!, ptX = default!, ptY = default!;
    D[] fnS = default!, fnL = default!, fnR = default!, ffS = default!, ffL = default!, ffR = default!;

    // System.Decimal peer (csharp's idiom baseline; 96-bit/28-digit, ~7.9e28 ceiling ⇒
    // representable only on the P-fin compact bands; wide products/magnitudes throw).
    decimal[] sdMixX = default!, sdMixY = default!;
    decimal[] sdCdX = default!, sdCdY = default!, sdWdX = default!, sdWdY = default!;
    decimal[] sdEtX = default!, sdEtY = default!, sdPtX = default!, sdPtY = default!;
    // P-gen compact add/sub bands (SQ/NQ/MQ, ss/os) — fit the 28-digit ceiling (the compact regime).
    decimal[] sdSqSsX = default!, sdSqSsY = default!, sdSqOsX = default!, sdSqOsY = default!;
    decimal[] sdNqSsX = default!, sdNqSsY = default!, sdNqOsX = default!, sdNqOsY = default!;
    decimal[] sdMqSsX = default!, sdMqSsY = default!, sdMqOsX = default!, sdMqOsY = default!;

#if NET11_0_OR_GREATER
    // System.Numerics.Decimal128 peer (.NET 11) — CONFORMANT 34-digit, so it parallels the
    // d128 arm across EVERY band (no representability gaps like System.Decimal). Same corpus,
    // parsed with Sys.Parse; timed with the built-in + - * / operators.
    Sys[] sySqSsX = default!, sySqSsY = default!, sySqOsX = default!, sySqOsY = default!;
    Sys[] syNqSsX = default!, syNqSsY = default!, syNqOsX = default!, syNqOsY = default!;
    Sys[] syMqSsX = default!, syMqSsY = default!, syMqOsX = default!, syMqOsY = default!;
    Sys[] syOqSsX = default!, syOqSsY = default!, syOqOsX = default!, syOqOsY = default!;
    Sys[] syFqSsX = default!, syFqSsY = default!, syFqOsX = default!, syFqOsY = default!;
    Sys[] syMixX = default!, syMixY = default!;
    Sys[] syCpX = default!, syCpY = default!, syWpX = default!, syWpY = default!, syXpX = default!, syXpY = default!;
    Sys[] syCdX = default!, syCdY = default!, syWdX = default!, syWdY = default!, syXdX = default!, syXdY = default!;
    Sys[] syEtX = default!, syEtY = default!, syPtX = default!, syPtY = default!;
    Sys[] syFnS = default!, syFnL = default!, syFnR = default!;
    Sys[] syFfS = default!, syFfL = default!, syFfR = default!;
#endif

    static string ResourcesDir([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "resources"));

    // Load one band into parallel operand arrays (outside the timed method). Comment
    // (`#`) and blank lines are skipped; each data line is two space-separated
    // canonical decimal strings. Asserts exactly 4096 pairs so the 0xFFF mask holds.
    static (D[] x, D[] y) LoadBand(string profile, string band)
    {
        string path = Path.Combine(ResourcesDir(), "swept", profile, band + ".txt");
        var xs = new System.Collections.Generic.List<D>(4096);
        var ys = new System.Collections.Generic.List<D>(4096);
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int sp = line.IndexOf(' ');
            xs.Add(D.Parse(line.Substring(0, sp)));
            ys.Add(D.Parse(line.Substring(sp + 1)));
        }
        if (xs.Count != MASK + 1)
            throw new System.InvalidOperationException($"{band}: expected {MASK + 1} pairs, got {xs.Count}");
        return (xs.ToArray(), ys.ToArray());
    }

    // Load one FMA band file (3 space-separated canonical strings per line: self
    // lhs rhs) into three parallel arrays for self + lhs*rhs.
    static (D[] s, D[] l, D[] r) LoadBand3(string profile, string band)
    {
        string path = Path.Combine(ResourcesDir(), "swept", profile, band + ".txt");
        var ss = new System.Collections.Generic.List<D>(4096);
        var ls = new System.Collections.Generic.List<D>(4096);
        var rs = new System.Collections.Generic.List<D>(4096);
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split(' ');
            ss.Add(D.Parse(f[0])); ls.Add(D.Parse(f[1])); rs.Add(D.Parse(f[2]));
        }
        if (ss.Count != MASK + 1)
            throw new System.InvalidOperationException($"{band}: expected {MASK + 1} triples, got {ss.Count}");
        return (ss.ToArray(), ls.ToArray(), rs.ToArray());
    }

    // Load one band into System.Decimal arrays (P-fin only; operands use E-notation
    // ⇒ NumberStyles.Float). Every P-fin band's operands and results fit the 28-digit
    // ceiling except mul WP (product overflows), which has no System.Decimal method.
    static (decimal[] x, decimal[] y) LoadBandDec(string profile, string band)
    {
        string path = Path.Combine(ResourcesDir(), "swept", profile, band + ".txt");
        var xs = new System.Collections.Generic.List<decimal>(4096);
        var ys = new System.Collections.Generic.List<decimal>(4096);
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int sp = line.IndexOf(' ');
            xs.Add(decimal.Parse(line.Substring(0, sp), NumberStyles.Float, CultureInfo.InvariantCulture));
            ys.Add(decimal.Parse(line.Substring(sp + 1), NumberStyles.Float, CultureInfo.InvariantCulture));
        }
        return (xs.ToArray(), ys.ToArray());
    }

#if NET11_0_OR_GREATER
    // Load one band into System.Numerics.Decimal128 arrays. Conformant 34-digit ⇒ every
    // band's operands are representable; parse the SAME corpus strings (E-notation ⇒ the
    // IParsable Parse accepts it) so the peer sweeps byte-identical operands to d128.
    static (Sys[] x, Sys[] y) LoadBandSys(string profile, string band)
    {
        string path = Path.Combine(ResourcesDir(), "swept", profile, band + ".txt");
        var xs = new System.Collections.Generic.List<Sys>(4096);
        var ys = new System.Collections.Generic.List<Sys>(4096);
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int sp = line.IndexOf(' ');
            xs.Add(Sys.Parse(line.Substring(0, sp), CultureInfo.InvariantCulture));
            ys.Add(Sys.Parse(line.Substring(sp + 1), CultureInfo.InvariantCulture));
        }
        if (xs.Count != MASK + 1)
            throw new System.InvalidOperationException($"{band}: expected {MASK + 1} pairs, got {xs.Count}");
        return (xs.ToArray(), ys.ToArray());
    }

    // FMA band file (self lhs rhs per line) into Sys triples — Decimal128 gained a true
    // FusedMultiplyAdd in SDK 26376.106, so the peer now runs the FMA regimes too.
    static (Sys[] s, Sys[] l, Sys[] r) LoadBandSys3(string profile, string band)
    {
        string path = Path.Combine(ResourcesDir(), "swept", profile, band + ".txt");
        var ss = new System.Collections.Generic.List<Sys>(4096);
        var ls = new System.Collections.Generic.List<Sys>(4096);
        var rs = new System.Collections.Generic.List<Sys>(4096);
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split(' ');
            ss.Add(Sys.Parse(f[0], CultureInfo.InvariantCulture));
            ls.Add(Sys.Parse(f[1], CultureInfo.InvariantCulture));
            rs.Add(Sys.Parse(f[2], CultureInfo.InvariantCulture));
        }
        if (ss.Count != MASK + 1)
            throw new System.InvalidOperationException($"{band}: expected {MASK + 1} triples, got {ss.Count}");
        return (ss.ToArray(), ls.ToArray(), rs.ToArray());
    }
#endif

    // Load only the active profile's bands; band-name → field. A band absent from
    // the profile keeps its default-null arrays — its method is category-filtered
    // out, so it never runs.
    [GlobalSetup]
    public void Setup()
    {
        string profile = Profile;
        foreach (var band in ProfileBands(profile))
        {
            if (band == "FN") { (fnS, fnL, fnR) = LoadBand3(profile, band); continue; }
            if (band == "FF") { (ffS, ffL, ffR) = LoadBand3(profile, band); continue; }
            var (x, y) = LoadBand(profile, band);
            switch (band)
            {
                case "SQ_ss": (sqSsX, sqSsY) = (x, y); break;
                case "SQ_os": (sqOsX, sqOsY) = (x, y); break;
                case "NQ_ss": (nqSsX, nqSsY) = (x, y); break;
                case "NQ_os": (nqOsX, nqOsY) = (x, y); break;
                case "MQ_ss": (mqSsX, mqSsY) = (x, y); break;
                case "MQ_os": (mqOsX, mqOsY) = (x, y); break;
                case "OQ_ss": (oqSsX, oqSsY) = (x, y); break;
                case "OQ_os": (oqOsX, oqOsY) = (x, y); break;
                case "FQ_ss": (fqSsX, fqSsY) = (x, y); break;
                case "FQ_os": (fqOsX, fqOsY) = (x, y); break;
                case "MIX": (mixX, mixY) = (x, y); break;
                case "CP": (cpX, cpY) = (x, y); break;
                case "WP": (wpX, wpY) = (x, y); break;
                case "XP": (xpX, xpY) = (x, y); break;
                case "CD": (cdX, cdY) = (x, y); break;
                case "WD": (wdX, wdY) = (x, y); break;
                case "XD": (xdX, xdY) = (x, y); break;
                case "ET": (etX, etY) = (x, y); break;
                case "PT": (ptX, ptY) = (x, y); break;
            }
        }
        if (profile == "P-fin")   // System.Decimal peer runs only where representable
        {
            (sdMixX, sdMixY) = LoadBandDec(profile, "MIX");
            (sdCdX, sdCdY) = LoadBandDec(profile, "CD");
            (sdWdX, sdWdY) = LoadBandDec(profile, "WD");
            (sdEtX, sdEtY) = LoadBandDec(profile, "ET");
            (sdPtX, sdPtY) = LoadBandDec(profile, "PT");
        }
        else if (profile == "P-gen")   // System.Decimal peer on the compact SQ/NQ/MQ bands
        {
            (sdSqSsX, sdSqSsY) = LoadBandDec(profile, "SQ_ss");
            (sdSqOsX, sdSqOsY) = LoadBandDec(profile, "SQ_os");
            (sdNqSsX, sdNqSsY) = LoadBandDec(profile, "NQ_ss");
            (sdNqOsX, sdNqOsY) = LoadBandDec(profile, "NQ_os");
            (sdMqSsX, sdMqSsY) = LoadBandDec(profile, "MQ_ss");
            (sdMqOsX, sdMqOsY) = LoadBandDec(profile, "MQ_os");
        }
#if NET11_0_OR_GREATER
        // System.Numerics.Decimal128 (conformant) parallels d128 on EVERY non-FMA band of
        // the active profile — no representability gaps, so no per-profile subsetting.
        foreach (var band in ProfileBands(profile))
        {
            if (band == "FN") { (syFnS, syFnL, syFnR) = LoadBandSys3(profile, band); continue; }
            if (band == "FF") { (syFfS, syFfL, syFfR) = LoadBandSys3(profile, band); continue; }
            var (sx, sy) = LoadBandSys(profile, band);
            switch (band)
            {
                case "SQ_ss": (sySqSsX, sySqSsY) = (sx, sy); break;
                case "SQ_os": (sySqOsX, sySqOsY) = (sx, sy); break;
                case "NQ_ss": (syNqSsX, syNqSsY) = (sx, sy); break;
                case "NQ_os": (syNqOsX, syNqOsY) = (sx, sy); break;
                case "MQ_ss": (syMqSsX, syMqSsY) = (sx, sy); break;
                case "MQ_os": (syMqOsX, syMqOsY) = (sx, sy); break;
                case "OQ_ss": (syOqSsX, syOqSsY) = (sx, sy); break;
                case "OQ_os": (syOqOsX, syOqOsY) = (sx, sy); break;
                case "FQ_ss": (syFqSsX, syFqSsY) = (sx, sy); break;
                case "FQ_os": (syFqOsX, syFqOsY) = (sx, sy); break;
                case "MIX": (syMixX, syMixY) = (sx, sy); break;
                case "CP": (syCpX, syCpY) = (sx, sy); break;
                case "WP": (syWpX, syWpY) = (sx, sy); break;
                case "XP": (syXpX, syXpY) = (sx, sy); break;
                case "CD": (syCdX, syCdY) = (sx, sy); break;
                case "WD": (syWdX, syWdY) = (sx, sy); break;
                case "XD": (syXdX, syXdY) = (sx, sy); break;
                case "ET": (syEtX, syEtY) = (sx, sy); break;
                case "PT": (syPtX, syPtY) = (sx, sy); break;
            }
        }
#endif
    }

    // ===== Add / Sub — SQ/NQ/OQ/FQ (P-gen), SQ/OQ/FQ (P-max), MIX (P-fin) =====
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_SQ_ss() { int i = tick++ & MASK; return Opaque(sqSsX[i]).Add(sqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_SQ_os() { int i = tick++ & MASK; return Opaque(sqOsX[i]).Add(sqOsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Add_NQ_ss() { int i = tick++ & MASK; return Opaque(nqSsX[i]).Add(nqSsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Add_NQ_os() { int i = tick++ & MASK; return Opaque(nqOsX[i]).Add(nqOsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Add_MQ_ss() { int i = tick++ & MASK; return Opaque(mqSsX[i]).Add(mqSsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Add_MQ_os() { int i = tick++ & MASK; return Opaque(mqOsX[i]).Add(mqOsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_OQ_ss() { int i = tick++ & MASK; return Opaque(oqSsX[i]).Add(oqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_OQ_os() { int i = tick++ & MASK; return Opaque(oqOsX[i]).Add(oqOsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_FQ_ss() { int i = tick++ & MASK; return Opaque(fqSsX[i]).Add(fqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Add_FQ_os() { int i = tick++ & MASK; return Opaque(fqOsX[i]).Add(fqOsY[i]); }
    [BenchmarkCategory("P-fin")]          [Benchmark] public D Add_MIX() { int i = tick++ & MASK; return Opaque(mixX[i]).Add(mixY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_SQ_ss() { int i = tick++ & MASK; return Opaque(sqSsX[i]).Subtract(sqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_SQ_os() { int i = tick++ & MASK; return Opaque(sqOsX[i]).Subtract(sqOsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Sub_NQ_ss() { int i = tick++ & MASK; return Opaque(nqSsX[i]).Subtract(nqSsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Sub_NQ_os() { int i = tick++ & MASK; return Opaque(nqOsX[i]).Subtract(nqOsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Sub_MQ_ss() { int i = tick++ & MASK; return Opaque(mqSsX[i]).Subtract(mqSsY[i]); }
    [BenchmarkCategory("P-gen")] [Benchmark] public D Sub_MQ_os() { int i = tick++ & MASK; return Opaque(mqOsX[i]).Subtract(mqOsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_OQ_ss() { int i = tick++ & MASK; return Opaque(oqSsX[i]).Subtract(oqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_OQ_os() { int i = tick++ & MASK; return Opaque(oqOsX[i]).Subtract(oqOsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_FQ_ss() { int i = tick++ & MASK; return Opaque(fqSsX[i]).Subtract(fqSsY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Sub_FQ_os() { int i = tick++ & MASK; return Opaque(fqOsX[i]).Subtract(fqOsY[i]); }
    [BenchmarkCategory("P-fin")]          [Benchmark] public D Sub_MIX() { int i = tick++ & MASK; return Opaque(mixX[i]).Subtract(mixY[i]); }

    // ===== Multiply — CP/WP/XP (P-gen), CP/WP (P-fin), XP (P-max) =====
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Mul_CP() { int i = tick++ & MASK; return Opaque(cpX[i]).Multiply(cpY[i]); }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Mul_WP() { int i = tick++ & MASK; return Opaque(wpX[i]).Multiply(wpY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Mul_XP() { int i = tick++ & MASK; return Opaque(xpX[i]).Multiply(xpY[i]); }

    // ===== Divide — CD/WD/XD/ET/PT (P-gen), CD/WD/ET/PT (P-fin), XD (P-max) =====
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Div_CD() { int i = tick++ & MASK; return Opaque(cdX[i]).Divide(cdY[i]); }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Div_WD() { int i = tick++ & MASK; return Opaque(wdX[i]).Divide(wdY[i]); }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public D Div_XD() { int i = tick++ & MASK; return Opaque(xdX[i]).Divide(xdY[i]); }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Div_ET() { int i = tick++ & MASK; return Opaque(etX[i]).Divide(etY[i]); }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public D Div_PT() { int i = tick++ & MASK; return Opaque(ptX[i]).Divide(ptY[i]); }

    // ===== FMA (self.FusedMultiplyAdd(lhs, rhs) = self + lhs*rhs) — FN (Barrett) / FF (fits-128) =====
    [BenchmarkCategory("FMA")] [Benchmark] public D Fma_FN() { int i = tick++ & MASK; return Opaque(fnS[i]).FusedMultiplyAdd(fnL[i], fnR[i]); }
    [BenchmarkCategory("FMA")] [Benchmark] public D Fma_FF() { int i = tick++ & MASK; return Opaque(ffS[i]).FusedMultiplyAdd(ffL[i], ffR[i]); }

    // ===== System.Decimal peer (P-fin only; the idiom baseline vs the d128 methods
    // above on identical operands). Mul WP omitted — its 35-38-digit product overflows
    // System.Decimal's ~7.9e28 ceiling; every other P-fin band fits. =====
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Add_MIX() { int i = tick++ & MASK; return Opaque(sdMixX[i]) + sdMixY[i]; }
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Sub_MIX() { int i = tick++ & MASK; return Opaque(sdMixX[i]) - sdMixY[i]; }
    // (Mul CP omitted: the swept CP band's product overflows System.Decimal, like rust_decimal.)
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Div_CD()  { int i = tick++ & MASK; return Opaque(sdCdX[i]) / sdCdY[i]; }
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Div_WD()  { int i = tick++ & MASK; return Opaque(sdWdX[i]) / sdWdY[i]; }
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Div_ET()  { int i = tick++ & MASK; return Opaque(sdEtX[i]) / sdEtY[i]; }
    [BenchmarkCategory("P-fin")] [Benchmark] public decimal SysDec_Div_PT()  { int i = tick++ & MASK; return Opaque(sdPtX[i]) / sdPtY[i]; }

    // System.Decimal on the P-gen compact add/sub bands (SQ/NQ/MQ fit the 28-digit
    // ceiling; OQ/FQ are full 34-digit width and overflow). Mirrors rust_decimal's
    // P-gen coverage so table 4.1 pairs csharp with its idiom peer, not libbid.
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_SQ_ss() { int i = tick++ & MASK; return Opaque(sdSqSsX[i]) + sdSqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_SQ_os() { int i = tick++ & MASK; return Opaque(sdSqOsX[i]) + sdSqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_NQ_ss() { int i = tick++ & MASK; return Opaque(sdNqSsX[i]) + sdNqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_NQ_os() { int i = tick++ & MASK; return Opaque(sdNqOsX[i]) + sdNqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_MQ_ss() { int i = tick++ & MASK; return Opaque(sdMqSsX[i]) + sdMqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Add_MQ_os() { int i = tick++ & MASK; return Opaque(sdMqOsX[i]) + sdMqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_SQ_ss() { int i = tick++ & MASK; return Opaque(sdSqSsX[i]) - sdSqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_SQ_os() { int i = tick++ & MASK; return Opaque(sdSqOsX[i]) - sdSqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_NQ_ss() { int i = tick++ & MASK; return Opaque(sdNqSsX[i]) - sdNqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_NQ_os() { int i = tick++ & MASK; return Opaque(sdNqOsX[i]) - sdNqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_MQ_ss() { int i = tick++ & MASK; return Opaque(sdMqSsX[i]) - sdMqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public decimal SysDec_Sub_MQ_os() { int i = tick++ & MASK; return Opaque(sdMqOsX[i]) - sdMqOsY[i]; }

#if NET11_0_OR_GREATER
    // ===== System.Numerics.Decimal128 peer (.NET 11) — the CONFORMANT idiom peer, swept on
    // the SAME operands as the d128 methods above via the built-in + - * / operators. Parallels
    // d128 across EVERY band and profile, including FMA as of SDK 26376.106. The
    // emitter tags these `System.Numerics.Decimal128` by the SysD128_ prefix. =====
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_SQ_ss() { int i = tick++ & MASK; return Opaque(sySqSsX[i]) + sySqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_SQ_os() { int i = tick++ & MASK; return Opaque(sySqOsX[i]) + sySqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Add_NQ_ss() { int i = tick++ & MASK; return Opaque(syNqSsX[i]) + syNqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Add_NQ_os() { int i = tick++ & MASK; return Opaque(syNqOsX[i]) + syNqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Add_MQ_ss() { int i = tick++ & MASK; return Opaque(syMqSsX[i]) + syMqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Add_MQ_os() { int i = tick++ & MASK; return Opaque(syMqOsX[i]) + syMqOsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_OQ_ss() { int i = tick++ & MASK; return Opaque(syOqSsX[i]) + syOqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_OQ_os() { int i = tick++ & MASK; return Opaque(syOqOsX[i]) + syOqOsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_FQ_ss() { int i = tick++ & MASK; return Opaque(syFqSsX[i]) + syFqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Add_FQ_os() { int i = tick++ & MASK; return Opaque(syFqOsX[i]) + syFqOsY[i]; }
    [BenchmarkCategory("P-fin")]          [Benchmark] public Sys SysD128_Add_MIX() { int i = tick++ & MASK; return Opaque(syMixX[i]) + syMixY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_SQ_ss() { int i = tick++ & MASK; return Opaque(sySqSsX[i]) - sySqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_SQ_os() { int i = tick++ & MASK; return Opaque(sySqOsX[i]) - sySqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Sub_NQ_ss() { int i = tick++ & MASK; return Opaque(syNqSsX[i]) - syNqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Sub_NQ_os() { int i = tick++ & MASK; return Opaque(syNqOsX[i]) - syNqOsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Sub_MQ_ss() { int i = tick++ & MASK; return Opaque(syMqSsX[i]) - syMqSsY[i]; }
    [BenchmarkCategory("P-gen")] [Benchmark] public Sys SysD128_Sub_MQ_os() { int i = tick++ & MASK; return Opaque(syMqOsX[i]) - syMqOsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_OQ_ss() { int i = tick++ & MASK; return Opaque(syOqSsX[i]) - syOqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_OQ_os() { int i = tick++ & MASK; return Opaque(syOqOsX[i]) - syOqOsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_FQ_ss() { int i = tick++ & MASK; return Opaque(syFqSsX[i]) - syFqSsY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Sub_FQ_os() { int i = tick++ & MASK; return Opaque(syFqOsX[i]) - syFqOsY[i]; }
    [BenchmarkCategory("P-fin")]          [Benchmark] public Sys SysD128_Sub_MIX() { int i = tick++ & MASK; return Opaque(syMixX[i]) - syMixY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Mul_CP()  { int i = tick++ & MASK; return Opaque(syCpX[i])  * syCpY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Mul_WP()  { int i = tick++ & MASK; return Opaque(syWpX[i])  * syWpY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Mul_XP()  { int i = tick++ & MASK; return Opaque(syXpX[i])  * syXpY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Div_CD()  { int i = tick++ & MASK; return Opaque(syCdX[i])  / syCdY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Div_WD()  { int i = tick++ & MASK; return Opaque(syWdX[i])  / syWdY[i]; }
    [BenchmarkCategory("P-gen", "P-max")] [Benchmark] public Sys SysD128_Div_XD()  { int i = tick++ & MASK; return Opaque(syXdX[i])  / syXdY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Div_ET()  { int i = tick++ & MASK; return Opaque(syEtX[i])  / syEtY[i]; }
    [BenchmarkCategory("P-gen", "P-fin")] [Benchmark] public Sys SysD128_Div_PT()  { int i = tick++ & MASK; return Opaque(syPtX[i])  / syPtY[i]; }
    [BenchmarkCategory("FMA")] [Benchmark] public Sys SysD128_Fma_FN() { int i = tick++ & MASK; return Sys.FusedMultiplyAdd(syFnL[i], syFnR[i], Opaque(syFnS[i])); }
    [BenchmarkCategory("FMA")] [Benchmark] public Sys SysD128_Fma_FF() { int i = tick++ & MASK; return Sys.FusedMultiplyAdd(syFfL[i], syFfR[i], Opaque(syFfS[i])); }
#endif
}

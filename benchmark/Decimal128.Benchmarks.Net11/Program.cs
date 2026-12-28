// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// In-process head-to-head: the native decimal128 C# port vs .NET 11's built-in
// System.Numerics.Decimal128 (BenchmarkMatrix.md §3 taxonomy).
//
// Unlike System.Decimal (96-bit mantissa, ~28-29 digits, no Inf/NaN — see the
// sibling Decimal128.Benchmarks project), System.Numerics.Decimal128 is the REAL
// IEEE 754-2019 decimal128: 34 significant digits, full exponent range, Inf/NaN.
// It is therefore a TRUE apples-to-apples peer, so EVERY band gets a baseline —
// including the bands that were d128-only against System.Decimal (FQtrue / WP / XP
// / WD / XD / ET). Operands are IDENTICAL across both arms ⇒ a clean ratio.
//
// The Ratio column is "port relative to Microsoft's Decimal128" (baseline = _sys).
//
// CAPABILITY GAP: System.Numerics.Decimal128 does NOT implement IFloatingPointIeee754,
// so it has NO correctly-rounded FusedMultiplyAdd (only MultiplyAddEstimate, which is
// explicitly allowed to be unfused/imprecise). The FMA bands therefore stay PORT-ONLY,
// with no baseline — mirroring how they were port-only against System.Decimal.
//
// BenchmarkDotNet defeats DCE (methods return their result) and constant-folding
// (operands parsed in [GlobalSetup], never literals) and times at steady state.
//
// Build & run (needs the .NET 11 preview SDK — SDK 10 cannot target net11.0):
//     DOTNET_ROOT="$HOME/dotnet/current" ~/dotnet/current/dotnet run -c Release
//   `-- validate`  parse every operand with both types & print (no timing)
//   `-- filter <glob>`  pass a BenchmarkDotNet filter (e.g. '*Mul*')

using System.Globalization;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using Port = Decimal128.Decimal128;         // the native C# port
using Sys  = System.Numerics.Decimal128;    // .NET 11 built-in IEEE 754-2019 decimal128

// NB: the InProcess toolchain (configured in Main) is REQUIRED here — BenchmarkDotNet
// 0.15.8 does not yet recognize the net11.0 runtime moniker, so its default
// out-of-process CsProj toolchain throws "GetRuntimeVersion not implemented for
// NotRecognized". InProcess runs the benchmarks in this same net11.0 host, which is
// also exactly the in-process head-to-head this measures. Revisit once a BDN release
// with net11.0 support ships.
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class PortVsNumericsDecimal128
{
    // Loop-carried counter selects operand slot (tick & 1) from 2-element arrays
    // whose two slots hold the SAME in-band value. The JIT cannot prove the array
    // contents equal ⇒ it cannot hoist the pure struct op out of the timed loop
    // (LICM/DCE), which otherwise collapses the cheapest ops to ~0 ns.
    int tick;

    // ---- port operands (duplicated across 2 slots) ----
    readonly Port[] pSqA = new Port[2],  pSqB = new Port[2],  pNqA = new Port[2],  pNqB = new Port[2];
    readonly Port[] pOqA = new Port[2],  pOqB = new Port[2],  pFqA = new Port[2],  pFqB = new Port[2];
    readonly Port[] pFqtA = new Port[2], pFqtB = new Port[2];
    readonly Port[] pCpA = new Port[2],  pCpB = new Port[2],  pWpA = new Port[2],  pWpB = new Port[2];
    readonly Port[] pXpA = new Port[2],  pXpB = new Port[2];
    readonly Port[] pCdA = new Port[2],  pCdB = new Port[2],  pWdA = new Port[2],  pWdB = new Port[2];
    readonly Port[] pXdA = new Port[2],  pXdB = new Port[2],  pPtA = new Port[2],  pPtB = new Port[2];
    readonly Port[] pPt1A = new Port[2], pPt1B = new Port[2], pEtA = new Port[2],  pEtB = new Port[2];
    // FMA (self.FusedMultiplyAdd(lhs, rhs) = self + lhs*rhs) — port-only
    readonly Port[] pFmaSelfGen = new Port[2], pFmaSelfWide = new Port[2];
    readonly Port[] pFmaNearLhs = new Port[2], pFmaNearRhs = new Port[2];

    // ---- System.Numerics.Decimal128 operands (identical values, all bands) ----
    readonly Sys[] sSqA = new Sys[2],  sSqB = new Sys[2],  sNqA = new Sys[2],  sNqB = new Sys[2];
    readonly Sys[] sOqA = new Sys[2],  sOqB = new Sys[2],  sFqA = new Sys[2],  sFqB = new Sys[2];
    readonly Sys[] sFqtA = new Sys[2], sFqtB = new Sys[2];
    readonly Sys[] sCpA = new Sys[2],  sCpB = new Sys[2],  sWpA = new Sys[2],  sWpB = new Sys[2];
    readonly Sys[] sXpA = new Sys[2],  sXpB = new Sys[2];
    readonly Sys[] sCdA = new Sys[2],  sCdB = new Sys[2],  sWdA = new Sys[2],  sWdB = new Sys[2];
    readonly Sys[] sXdA = new Sys[2],  sXdB = new Sys[2],  sPtA = new Sys[2],  sPtB = new Sys[2];
    readonly Sys[] sPt1A = new Sys[2], sPt1B = new Sys[2], sEtA = new Sys[2],  sEtB = new Sys[2];

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static void FillP(Port[] a, string s) { a[0] = Port.Parse(s);      a[1] = Port.Parse(s); }
    static void FillS(Sys[]  a, string s) { a[0] = Sys.Parse(s, Inv);  a[1] = Sys.Parse(s, Inv); }
    // Fill both arms of a band from one operand string (guarantees identical values).
    static void Both(Port[] p, Sys[] s, string v) { FillP(p, v); FillS(s, v); }

    [GlobalSetup]
    public void Setup()
    {
        // Add/Sub bands (§3.1): SQ same-exp, NQ near, OQ align+round, FQ/FQtrue swamped.
        Both(pSqA, sSqA, "123456.789");                   Both(pSqB, sSqB, "987654.321");
        Both(pNqA, sNqA, "12345.678");                    Both(pNqB, sNqB, "9876.54321");
        Both(pOqA, sOqA, "9876543210987654321098765.432");Both(pOqB, sOqB, "1.2345");
        Both(pFqA, sFqA, "123456789000000000000");        Both(pFqB, sFqB, "0.0000000987654321");
        Both(pFqtA, sFqtA, "1.23456789E+30");             Both(pFqtB, sFqtB, "9.87654321E-30"); // true-FQ, gap 60 (swamped)

        // Multiply bands (§3.2): CP compact, WP wide (~36 digits), XP 34x34.
        Both(pCpA, sCpA, "12345.678");                    Both(pCpB, sCpB, "9876.54321");
        Both(pWpA, sWpA, "123456789.012345678");          Both(pWpB, sWpB, "987654321.098765432");
        Both(pXpA, sXpA, "12345.67890123456789012345678901234");
        Both(pXpB, sXpB, "98765.43210987654321098765432109876");

        // Divide bands (§3.3): CD 4-digit divisor, PT/PT1 power-of-ten, WD/XD wide, ET exact.
        Both(pCdA, sCdA, "1234567890123456789012.3456");  Both(pCdB, sCdB, "98.76");
        Both(pPtA, sPtA, "1234567890123456789012.3456");  Both(pPtB, sPtB, "1000");     // coeff-1000 strip form
        Both(pPt1A, sPt1A, "1234567890123456789012.3456");Both(pPt1B, sPt1B, "1E3");    // coeff-1 trivial form
        Both(pWdA, sWdA, "12345.67890123456789012345678901234"); Both(pWdB, sWdB, "12345.678");
        Both(pXdA, sXdA, "12345.67890123456789012345678901234");
        Both(pXdB, sXdB, "98765.43210987654321098765432109876");
        Both(pEtA, sEtA, "155.25");                       Both(pEtB, sEtB, "1.5");      // exact terminating (103.5)

        // FMA operands — port-only (no Decimal128 baseline). lhs=A34 (pXpA), rhs=B34 (pXpB).
        FillP(pFmaSelfGen, "2.5"); FillP(pFmaSelfWide, "1E20");
        FillP(pFmaNearLhs, "12345.678"); FillP(pFmaNearRhs, "9876.54321");
    }

    // ===== Add =====
    [BenchmarkCategory("add_SQ")] [Benchmark] public Port Add_SQ_port() { int i = tick++ & 1; return pSqA[i].Add(pSqB[i]); }
    [BenchmarkCategory("add_SQ")] [Benchmark(Baseline = true)] public Sys Add_SQ_sys() { int i = tick++ & 1; return sSqA[i] + sSqB[i]; }
    [BenchmarkCategory("add_NQ")] [Benchmark] public Port Add_NQ_port() { int i = tick++ & 1; return pNqA[i].Add(pNqB[i]); }
    [BenchmarkCategory("add_NQ")] [Benchmark(Baseline = true)] public Sys Add_NQ_sys() { int i = tick++ & 1; return sNqA[i] + sNqB[i]; }
    [BenchmarkCategory("add_OQ")] [Benchmark] public Port Add_OQ_port() { int i = tick++ & 1; return pOqA[i].Add(pOqB[i]); }
    [BenchmarkCategory("add_OQ")] [Benchmark(Baseline = true)] public Sys Add_OQ_sys() { int i = tick++ & 1; return sOqA[i] + sOqB[i]; }
    [BenchmarkCategory("add_FQ")] [Benchmark] public Port Add_FQ_port() { int i = tick++ & 1; return pFqA[i].Add(pFqB[i]); }
    [BenchmarkCategory("add_FQ")] [Benchmark(Baseline = true)] public Sys Add_FQ_sys() { int i = tick++ & 1; return sFqA[i] + sFqB[i]; }
    [BenchmarkCategory("add_FQtrue")] [Benchmark] public Port Add_FQtrue_port() { int i = tick++ & 1; return pFqtA[i].Add(pFqtB[i]); }
    [BenchmarkCategory("add_FQtrue")] [Benchmark(Baseline = true)] public Sys Add_FQtrue_sys() { int i = tick++ & 1; return sFqtA[i] + sFqtB[i]; }

    // ===== Sub =====
    [BenchmarkCategory("sub_SQ")] [Benchmark] public Port Sub_SQ_port() { int i = tick++ & 1; return pSqA[i].Subtract(pSqB[i]); }
    [BenchmarkCategory("sub_SQ")] [Benchmark(Baseline = true)] public Sys Sub_SQ_sys() { int i = tick++ & 1; return sSqA[i] - sSqB[i]; }
    [BenchmarkCategory("sub_NQ")] [Benchmark] public Port Sub_NQ_port() { int i = tick++ & 1; return pNqA[i].Subtract(pNqB[i]); }
    [BenchmarkCategory("sub_NQ")] [Benchmark(Baseline = true)] public Sys Sub_NQ_sys() { int i = tick++ & 1; return sNqA[i] - sNqB[i]; }
    [BenchmarkCategory("sub_OQ")] [Benchmark] public Port Sub_OQ_port() { int i = tick++ & 1; return pOqA[i].Subtract(pOqB[i]); }
    [BenchmarkCategory("sub_OQ")] [Benchmark(Baseline = true)] public Sys Sub_OQ_sys() { int i = tick++ & 1; return sOqA[i] - sOqB[i]; }
    [BenchmarkCategory("sub_FQ")] [Benchmark] public Port Sub_FQ_port() { int i = tick++ & 1; return pFqA[i].Subtract(pFqB[i]); }
    [BenchmarkCategory("sub_FQ")] [Benchmark(Baseline = true)] public Sys Sub_FQ_sys() { int i = tick++ & 1; return sFqA[i] - sFqB[i]; }

    // ===== Multiply =====
    [BenchmarkCategory("mul_CP")] [Benchmark] public Port Mul_CP_port() { int i = tick++ & 1; return pCpA[i].Multiply(pCpB[i]); }
    [BenchmarkCategory("mul_CP")] [Benchmark(Baseline = true)] public Sys Mul_CP_sys() { int i = tick++ & 1; return sCpA[i] * sCpB[i]; }
    [BenchmarkCategory("mul_WP")] [Benchmark] public Port Mul_WP_port() { int i = tick++ & 1; return pWpA[i].Multiply(pWpB[i]); }
    [BenchmarkCategory("mul_WP")] [Benchmark(Baseline = true)] public Sys Mul_WP_sys() { int i = tick++ & 1; return sWpA[i] * sWpB[i]; }
    [BenchmarkCategory("mul_XP")] [Benchmark] public Port Mul_XP_port() { int i = tick++ & 1; return pXpA[i].Multiply(pXpB[i]); }
    [BenchmarkCategory("mul_XP")] [Benchmark(Baseline = true)] public Sys Mul_XP_sys() { int i = tick++ & 1; return sXpA[i] * sXpB[i]; }

    // ===== Divide =====
    [BenchmarkCategory("div_CD")] [Benchmark] public Port Div_CD_port() { int i = tick++ & 1; return pCdA[i].Divide(pCdB[i]); }
    [BenchmarkCategory("div_CD")] [Benchmark(Baseline = true)] public Sys Div_CD_sys() { int i = tick++ & 1; return sCdA[i] / sCdB[i]; }
    [BenchmarkCategory("div_PT")] [Benchmark] public Port Div_PT_port() { int i = tick++ & 1; return pPtA[i].Divide(pPtB[i]); }
    [BenchmarkCategory("div_PT")] [Benchmark(Baseline = true)] public Sys Div_PT_sys() { int i = tick++ & 1; return sPtA[i] / sPtB[i]; }
    [BenchmarkCategory("div_PT1")] [Benchmark] public Port Div_PT1_port() { int i = tick++ & 1; return pPt1A[i].Divide(pPt1B[i]); }
    [BenchmarkCategory("div_PT1")] [Benchmark(Baseline = true)] public Sys Div_PT1_sys() { int i = tick++ & 1; return sPt1A[i] / sPt1B[i]; }
    [BenchmarkCategory("div_WD")] [Benchmark] public Port Div_WD_port() { int i = tick++ & 1; return pWdA[i].Divide(pWdB[i]); }
    [BenchmarkCategory("div_WD")] [Benchmark(Baseline = true)] public Sys Div_WD_sys() { int i = tick++ & 1; return sWdA[i] / sWdB[i]; }
    [BenchmarkCategory("div_XD")] [Benchmark] public Port Div_XD_port() { int i = tick++ & 1; return pXdA[i].Divide(pXdB[i]); }
    [BenchmarkCategory("div_XD")] [Benchmark(Baseline = true)] public Sys Div_XD_sys() { int i = tick++ & 1; return sXdA[i] / sXdB[i]; }
    [BenchmarkCategory("div_ET")] [Benchmark] public Port Div_ET_port() { int i = tick++ & 1; return pEtA[i].Divide(pEtB[i]); }
    [BenchmarkCategory("div_ET")] [Benchmark(Baseline = true)] public Sys Div_ET_sys() { int i = tick++ & 1; return sEtA[i] / sEtB[i]; }

    // ===== FMA (self.FusedMultiplyAdd(lhs, rhs) = self + lhs*rhs) — PORT-ONLY =====
    // System.Numerics.Decimal128 has no correctly-rounded FMA (no IFloatingPointIeee754),
    // so there is deliberately no _sys baseline here.
    [BenchmarkCategory("fma_gen")]  [Benchmark] public Port Fma_gen_port()  { int i = tick++ & 1; return pFmaSelfGen[i].FusedMultiplyAdd(pXpA[i], pXpB[i]); }
    [BenchmarkCategory("fma_wide")] [Benchmark] public Port Fma_wide_port() { int i = tick++ & 1; return pFmaSelfWide[i].FusedMultiplyAdd(pXpA[i], pXpB[i]); }
    [BenchmarkCategory("fma_near")] [Benchmark] public Port Fma_near_port() { int i = tick++ & 1; return pXpA[i].FusedMultiplyAdd(pFmaNearLhs[i], pFmaNearRhs[i]); }
}

public class Program
{
    public static void Main(string[] args)
    {
        // `-- validate` : parse every operand with BOTH types and print, no timing.
        // Confirms representability + parse compatibility before spending run time.
        if (args.Length > 0 && args[0] == "validate")
        {
            Validate();
            return;
        }

        // `-- swept` : the cross-port SWEPT harness (SweptBench.cs, shared source) under
        // .NET 11 — sweeps d128, System.Decimal, AND System.Numerics.Decimal128 over the
        // SWEPT_PROFILE corpus, so emit_csharp.py can pick up all three impls' Medians.
        // 15-iteration median + InProcess toolchain (net11.0 moniker unknown to BDN 0.15.8).
        // `-- swept-list` : print the active SWEPT_PROFILE's benchmark method names,
        // one per line (reflection over SweptBench's [BenchmarkCategory] attributes).
        // emit_csharp.py uses this to launch ONE PROCESS PER CELL: .NET tier-1 code
        // is compiled once per process, shaped by dynamic PGO from whatever ran
        // first, so cells sharing a process inherit whatever training history
        // preceded them (measured: a pure like-sign cell first pessimizes every
        // later unlike-sign cell by ~15 ns/op). Per-cell isolation makes each
        // cell's number "cost in a process trained on this workload" — the same
        // semantics the native (untier'd) ports measure. HotSpot deopts and
        // retrains, so the JVM arms do not need this.
        if (args.Length > 0 && args[0] == "swept-list")
        {
            string profile = System.Environment.GetEnvironmentVariable("SWEPT_PROFILE") is { Length: > 0 } p ? p : "P-gen";
            foreach (var m in typeof(SweptBench).GetMethods())
            {
                var cat = (BenchmarkDotNet.Attributes.BenchmarkCategoryAttribute?)
                    System.Attribute.GetCustomAttribute(m, typeof(BenchmarkDotNet.Attributes.BenchmarkCategoryAttribute));
                var bench = System.Attribute.GetCustomAttribute(m, typeof(BenchmarkDotNet.Attributes.BenchmarkAttribute));
                if (bench != null && cat != null && System.Array.IndexOf(cat.Categories, profile) >= 0)
                    System.Console.WriteLine(m.Name);
            }
            return;
        }

        if (args.Length > 0 && args[0] == "swept")
        {
            string profile = System.Environment.GetEnvironmentVariable("SWEPT_PROFILE") is { Length: > 0 } p ? p : "P-gen";
            var sweptJob = Job.Default
                .WithStrategy(RunStrategy.Throughput)
                .WithWarmupCount(4)
                .WithIterationCount(15)   // 15-sample MEDIAN — the cross-port estimator emit_csharp.py reads
                .WithLaunchCount(1)
                .WithToolchain(InProcessEmitToolchain.Instance);
            var sweptCfg = DefaultConfig.Instance
                .AddJob(sweptJob)
                .AddFilter(new BenchmarkDotNet.Filters.AnyCategoriesFilter(new[] { profile }));
            // SWEPT_FILTER narrows the run to named cells (per-cell process isolation).
            if (System.Environment.GetEnvironmentVariable("SWEPT_FILTER") is { Length: > 0 } g)
                sweptCfg = sweptCfg.AddFilter(new BenchmarkDotNet.Filters.GlobFilter(new[] { g }));
            sweptCfg = sweptCfg
                .AddExporter(BenchmarkDotNet.Exporters.Json.JsonExporter.Full);
            BenchmarkRunner.Run<SweptBench>(sweptCfg);
            return;
        }

        var job = Job.Default
            .WithStrategy(RunStrategy.Throughput)
            .WithWarmupCount(4)
            .WithIterationCount(8)
            .WithLaunchCount(1)
            .WithToolchain(InProcessEmitToolchain.Instance);   // see class-level note: net11.0 preview
        var cfg = DefaultConfig.Instance
            .AddJob(job)
            .AddExporter(BenchmarkDotNet.Exporters.Json.JsonExporter.Full);   // → Artifacts/results/*-report-full.json
        if (args.Length >= 2 && args[0] == "filter")
            cfg = cfg.AddFilter(new BenchmarkDotNet.Filters.GlobFilter(new[] { args[1] }));

        BenchmarkRunner.Run<PortVsNumericsDecimal128>(cfg);
    }

    static void Validate()
    {
        var inv = CultureInfo.InvariantCulture;
        string[] operands =
        {
            "123456.789", "987654.321", "12345.678", "9876.54321",
            "9876543210987654321098765.432", "1.2345",
            "123456789000000000000", "0.0000000987654321",
            "1.23456789E+30", "9.87654321E-30",
            "123456789.012345678", "987654321.098765432",
            "12345.67890123456789012345678901234", "98765.43210987654321098765432109876",
            "1234567890123456789012.3456", "98.76", "1000", "1E3",
            "155.25", "1.5", "2.5", "1E20",
        };
        int ok = 0;
        foreach (var s in operands)
        {
            string p, y;
            try { p = Port.Parse(s).ToString() ?? "<null>"; } catch (Exception e) { p = "PORT-THROW: " + e.GetType().Name; }
            try { y = (System.Numerics.Decimal128.Parse(s, inv)).ToString() ?? "<null>"; } catch (Exception e) { y = "SYS-THROW: " + e.GetType().Name; }
            bool good = !p.StartsWith("PORT-THROW") && !y.StartsWith("SYS-THROW");
            if (good) ok++;
            Console.WriteLine($"  {(good ? "ok " : "FAIL")}  {s,-40}  port={p,-40}  sys={y}");
        }
        Console.WriteLine($"\n{ok}/{operands.Length} operands parsed by BOTH types.");
    }
}

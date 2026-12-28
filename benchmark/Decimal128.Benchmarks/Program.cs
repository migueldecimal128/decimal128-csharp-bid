// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// In-process head-to-head benchmark: the native decimal128 C# port vs .NET's
// built-in System.Decimal (BenchmarkMatrix.md §5/§6).
//
// System.Decimal is a MAJOR NON-COMPLIANT peer — 128-bit but only a 96-bit integer
// mantissa + scale 0..28 + sign ⇒ ~28-29 significant digits, NO Inf/NaN, and it
// throws (OverflowException/DivideByZeroException) past range. It is the same design
// class as rust_decimal, and is the design System.Decimal was modeled on. Because a
// real d128 .NET port now exists (this port), this is a SAME-PROCESS, ratio-clean
// pair (the rust ↔ rust_decimal model), not the standalone order-of-magnitude
// baseline that ~/dotnet/DecimalBench measured before the port existed.
//
// Operands per band mirror the taxonomy (§3.1 add/sub SQ/NQ/OQ/FQ; §3.2 mul
// CP/WP/XP; §3.3 div CD/WD/XD + ET/PT). The compact bands (SQ/NQ/OQ/FQ/CP/CD/PT)
// use System.Decimal-REPRESENTABLE operands identical for both types ⇒ a true ratio.
// The wide bands (WP/XP/WD/XD) and ET exceed the 28-digit mantissa ⇒ d128-only
// (System.Decimal would throw), mirroring how rust_decimal cannot hold them.
//
// BenchmarkDotNet defeats DCE (methods return their result) and constant-folding
// (operands parsed in [GlobalSetup], never literals) and times at steady state.
// Build & run:  dotnet run -c Release

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Filters;
using D = Decimal128.Decimal128;

[SimpleJob(RunStrategy.Throughput, warmupCount: 4, iterationCount: 8, launchCount: 1)]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class D128VsSystemDecimal
{
    // A loop-carried counter, advanced once per invocation, selects operand slot
    // (tick & 1) from 2-element arrays whose two slots hold the SAME in-band value.
    // The JIT cannot prove the array contents equal ⇒ it cannot hoist the pure
    // struct op out of the timed loop (LICM/DCE), which otherwise collapsed the
    // cheapest ops (SQ add, CP mul) to ~0 ns. Band semantics are unchanged.
    int tick;

    // ---- d128 (C# port) operands, duplicated across 2 slots ----
    readonly D[] sqA = new D[2], sqB = new D[2], nqA = new D[2], nqB = new D[2];
    readonly D[] oqA = new D[2], oqB = new D[2], fqA = new D[2], fqB = new D[2];
    readonly D[] fqTrueA = new D[2], fqTrueB = new D[2];  // true-FQ (gap 60) — d128-only, unrepresentable in System.Decimal
    readonly D[] cpA = new D[2], cpB = new D[2], wpA = new D[2], wpB = new D[2];
    readonly D[] xpA = new D[2], xpB = new D[2];
    readonly D[] cdA = new D[2], cdB = new D[2], wdA = new D[2], wdB = new D[2];
    readonly D[] xdA = new D[2], xdB = new D[2], ptA = new D[2], ptB = new D[2];
    readonly D[] pt1A = new D[2], pt1B = new D[2];  // PT1: coeff-1 (1E3) form
    readonly D[] etA = new D[2], etB = new D[2];
    // ---- FMA (self.FusedMultiplyAdd(lhs, rhs) = self + lhs*rhs; self = addend) — d128-only ----
    // gen/wide reuse xpA/xpB as the A34/B34 34-digit lhs/rhs; near reuses xpA as self=A34.
    readonly D[] fmaSelfGen = new D[2], fmaSelfWide = new D[2];  // gen self=2.5, wide self=1E20
    readonly D[] fmaNearLhs = new D[2], fmaNearRhs = new D[2];   // near lhs=12345.678, rhs=9876.54321

    // ---- System.Decimal operands (identical values where representable) ----
    readonly decimal[] n_sqA = new decimal[2], n_sqB = new decimal[2];
    readonly decimal[] n_nqA = new decimal[2], n_nqB = new decimal[2];
    readonly decimal[] n_oqA = new decimal[2], n_oqB = new decimal[2];
    readonly decimal[] n_fqA = new decimal[2], n_fqB = new decimal[2];
    readonly decimal[] n_cpA = new decimal[2], n_cpB = new decimal[2];
    readonly decimal[] n_cdA = new decimal[2], n_cdB = new decimal[2];
    readonly decimal[] n_ptA = new decimal[2], n_ptB = new decimal[2];
    readonly decimal[] n_pt1A = new decimal[2], n_pt1B = new decimal[2];

    static void Fill(D[] a, string s) { a[0] = D.Parse(s); a[1] = D.Parse(s); }
    static void Fill(decimal[] a, string s) { a[0] = decimal.Parse(s); a[1] = decimal.Parse(s); }

    [GlobalSetup]
    public void Setup()
    {
        // Compact bands — identical operands for both types (true ratio).
        // These match ~/dotnet/DecimalBench so the standalone Rnet numbers line up.
        Fill(sqA, "123456.789"); Fill(sqB, "987654.321");                          // SQ Δexp=0
        Fill(nqA, "12345.678");  Fill(nqB, "9876.54321");                          // NQ near, no round
        Fill(oqA, "9876543210987654321098765.432"); Fill(oqB, "1.2345");           // OQ align + round @28-29
        // NB: this "FQ" pair is NOT fully swamped — constrained to System.Decimal's ±28 range, the
        // gap is too small, so the smaller operand's MSD lands INSIDE d128's kept 34 digits ⇒ the
        // heavy OQ-like align+round path, not the swamped fast path (result …987654, not …000000).
        // A true-FQ (gap-60) pair is unrepresentable in System.Decimal — see add_FQtrue (d128-only).
        Fill(fqA, "123456789000000000000"); Fill(fqB, "0.0000000987654321");       // "FQ" (actually OQ-overlap), in range
        Fill(cpA, "12345.678");  Fill(cpB, "9876.54321");                          // CP compact product
        Fill(cdA, "1234567890123456789012.3456"); Fill(cdB, "98.76");              // CD 4-digit divisor
        Fill(ptA, "1234567890123456789012.3456"); Fill(ptB, "1000");               // PT power-of-ten divisor (coeff-1000 strip form)
        Fill(pt1A, "1234567890123456789012.3456"); Fill(pt1B, "1E3");               // PT1 power-of-ten divisor (coeff-1 trivial form)

        Fill(n_sqA, "123456.789"); Fill(n_sqB, "987654.321");
        Fill(n_nqA, "12345.678");  Fill(n_nqB, "9876.54321");
        Fill(n_oqA, "9876543210987654321098765.432"); Fill(n_oqB, "1.2345");
        Fill(n_fqA, "123456789000000000000"); Fill(n_fqB, "0.0000000987654321");
        Fill(n_cpA, "12345.678");  Fill(n_cpB, "9876.54321");
        Fill(n_cdA, "1234567890123456789012.3456"); Fill(n_cdB, "98.76");
        Fill(n_ptA, "1234567890123456789012.3456"); Fill(n_ptB, "1000");
        // System.Decimal: 1E3 ≡ 1000 (mantissa 1000, scale 0) — and decimal.Parse rejects
        // "1E3" without NumberStyles.Float, so fill the identical value via "1000".
        Fill(n_pt1A, "1234567890123456789012.3456"); Fill(n_pt1B, "1000");

        // Wide bands — d128-only (>28 digits ⇒ System.Decimal would overflow/throw).
        Fill(fqTrueA, "1.23456789E+30"); Fill(fqTrueB, "9.87654321E-30");           // true-FQ gap 60 (swamped) — d128-only
        Fill(wpA, "123456789.012345678"); Fill(wpB, "987654321.098765432");        // WP product ~36 digits
        Fill(xpA, "12345.67890123456789012345678901234"); Fill(xpB, "98765.43210987654321098765432109876"); // XP 34×34
        Fill(wdA, "12345.67890123456789012345678901234"); Fill(wdB, "12345.678");   // WD 34-digit dividend / 8-digit divisor
        Fill(xdA, "12345.67890123456789012345678901234"); Fill(xdB, "98765.43210987654321098765432109876"); // XD 34-digit divisor
        Fill(etA, "155.25"); Fill(etB, "1.5");                                      // ET exact terminating (103.5)

        // FMA (d128-only; System.Decimal has no fused multiply-add and cannot hold 34-digit operands).
        // lhs=A34 (xpA), rhs=B34 (xpB) for gen/wide; self=A34 (xpA) for near.
        Fill(fmaSelfGen, "2.5");                       // gen  self=2.5    ⇒ genuinely-wide q256 add path
        Fill(fmaSelfWide, "1E20");                     // wide self=1E20   ⇒ result fits 128 ⇒ fast path
        Fill(fmaNearLhs, "12345.678"); Fill(fmaNearRhs, "9876.54321");  // near small-align product
    }

    // ===== Add =====
    [BenchmarkCategory("add_SQ")] [Benchmark] public D  Add_SQ_d128() { int i = tick++ & 1; return sqA[i].Add(sqB[i]); }
    [BenchmarkCategory("add_SQ")] [Benchmark(Baseline = true)] public decimal Add_SQ_net() { int i = tick++ & 1; return n_sqA[i] + n_sqB[i]; }
    [BenchmarkCategory("add_NQ")] [Benchmark] public D  Add_NQ_d128() { int i = tick++ & 1; return nqA[i].Add(nqB[i]); }
    [BenchmarkCategory("add_NQ")] [Benchmark(Baseline = true)] public decimal Add_NQ_net() { int i = tick++ & 1; return n_nqA[i] + n_nqB[i]; }
    [BenchmarkCategory("add_OQ")] [Benchmark] public D  Add_OQ_d128() { int i = tick++ & 1; return oqA[i].Add(oqB[i]); }
    [BenchmarkCategory("add_OQ")] [Benchmark(Baseline = true)] public decimal Add_OQ_net() { int i = tick++ & 1; return n_oqA[i] + n_oqB[i]; }
    [BenchmarkCategory("add_FQ")] [Benchmark] public D  Add_FQ_d128() { int i = tick++ & 1; return fqA[i].Add(fqB[i]); }
    [BenchmarkCategory("add_FQ")] [Benchmark(Baseline = true)] public decimal Add_FQ_net() { int i = tick++ & 1; return n_fqA[i] + n_fqB[i]; }
    [BenchmarkCategory("add_FQtrue")] [Benchmark] public D  Add_FQtrue_d128() { int i = tick++ & 1; return fqTrueA[i].Add(fqTrueB[i]); }  // d128-only (gap 60, swamped fast path); System.Decimal cannot hold the operands

    // ===== Sub =====
    [BenchmarkCategory("sub_SQ")] [Benchmark] public D  Sub_SQ_d128() { int i = tick++ & 1; return sqA[i].Subtract(sqB[i]); }
    [BenchmarkCategory("sub_SQ")] [Benchmark(Baseline = true)] public decimal Sub_SQ_net() { int i = tick++ & 1; return n_sqA[i] - n_sqB[i]; }
    [BenchmarkCategory("sub_NQ")] [Benchmark] public D  Sub_NQ_d128() { int i = tick++ & 1; return nqA[i].Subtract(nqB[i]); }
    [BenchmarkCategory("sub_NQ")] [Benchmark(Baseline = true)] public decimal Sub_NQ_net() { int i = tick++ & 1; return n_nqA[i] - n_nqB[i]; }
    [BenchmarkCategory("sub_OQ")] [Benchmark] public D  Sub_OQ_d128() { int i = tick++ & 1; return oqA[i].Subtract(oqB[i]); }
    [BenchmarkCategory("sub_OQ")] [Benchmark(Baseline = true)] public decimal Sub_OQ_net() { int i = tick++ & 1; return n_oqA[i] - n_oqB[i]; }
    [BenchmarkCategory("sub_FQ")] [Benchmark] public D  Sub_FQ_d128() { int i = tick++ & 1; return fqA[i].Subtract(fqB[i]); }
    [BenchmarkCategory("sub_FQ")] [Benchmark(Baseline = true)] public decimal Sub_FQ_net() { int i = tick++ & 1; return n_fqA[i] - n_fqB[i]; }

    // ===== Multiply =====
    [BenchmarkCategory("mul_CP")] [Benchmark] public D  Mul_CP_d128() { int i = tick++ & 1; return cpA[i].Multiply(cpB[i]); }
    [BenchmarkCategory("mul_CP")] [Benchmark(Baseline = true)] public decimal Mul_CP_net() { int i = tick++ & 1; return n_cpA[i] * n_cpB[i]; }
    [BenchmarkCategory("mul_WP")] [Benchmark] public D  Mul_WP_d128() { int i = tick++ & 1; return wpA[i].Multiply(wpB[i]); }   // d128-only
    [BenchmarkCategory("mul_XP")] [Benchmark] public D  Mul_XP_d128() { int i = tick++ & 1; return xpA[i].Multiply(xpB[i]); }   // d128-only

    // ===== Divide =====
    [BenchmarkCategory("div_CD")] [Benchmark] public D  Div_CD_d128() { int i = tick++ & 1; return cdA[i].Divide(cdB[i]); }
    [BenchmarkCategory("div_CD")] [Benchmark(Baseline = true)] public decimal Div_CD_net() { int i = tick++ & 1; return n_cdA[i] / n_cdB[i]; }
    [BenchmarkCategory("div_PT")] [Benchmark] public D  Div_PT_d128() { int i = tick++ & 1; return ptA[i].Divide(ptB[i]); }
    [BenchmarkCategory("div_PT")] [Benchmark(Baseline = true)] public decimal Div_PT_net() { int i = tick++ & 1; return n_ptA[i] / n_ptB[i]; }
    [BenchmarkCategory("div_PT1")] [Benchmark] public D  Div_PT1_d128() { int i = tick++ & 1; return pt1A[i].Divide(pt1B[i]); }
    [BenchmarkCategory("div_PT1")] [Benchmark(Baseline = true)] public decimal Div_PT1_net() { int i = tick++ & 1; return n_pt1A[i] / n_pt1B[i]; }
    [BenchmarkCategory("div_WD")] [Benchmark] public D  Div_WD_d128() { int i = tick++ & 1; return wdA[i].Divide(wdB[i]); }   // d128-only
    [BenchmarkCategory("div_XD")] [Benchmark] public D  Div_XD_d128() { int i = tick++ & 1; return xdA[i].Divide(xdB[i]); }   // d128-only
    [BenchmarkCategory("div_ET")] [Benchmark] public D  Div_ET_d128() { int i = tick++ & 1; return etA[i].Divide(etB[i]); }   // d128-only (exact)

    // ===== FMA (self.FusedMultiplyAdd(lhs, rhs) = self + lhs*rhs) — d128-only, no System.Decimal baseline =====
    [BenchmarkCategory("fma_gen")]  [Benchmark] public D  Fma_gen_d128()  { int i = tick++ & 1; return fmaSelfGen[i].FusedMultiplyAdd(xpA[i], xpB[i]); }        // self=2.5,  lhs=A34, rhs=B34
    [BenchmarkCategory("fma_wide")] [Benchmark] public D  Fma_wide_d128() { int i = tick++ & 1; return fmaSelfWide[i].FusedMultiplyAdd(xpA[i], xpB[i]); }       // self=1E20, lhs=A34, rhs=B34
    [BenchmarkCategory("fma_near")] [Benchmark] public D  Fma_near_d128() { int i = tick++ & 1; return xpA[i].FusedMultiplyAdd(fmaNearLhs[i], fmaNearRhs[i]); } // self=A34,  lhs=12345.678, rhs=9876.54321
}

public class Program
{
    // `dotnet run -c Release`          → the fixed-operand vs System.Decimal matrix.
    // `dotnet run -c Release -- swept` → the cross-port swept sweep (SweptBench),
    //   over the SWEPT_PROFILE magnitude profile (default P-gen). The profile's
    //   feasible bands are selected by category (each swept method is tagged with
    //   the profiles it belongs to); the same env var (inherited by BDN's child
    //   process) drives [GlobalSetup]'s band loading.
    // `dotnet run -c Release -- transc` → the transcendental pools (TranscBench).
    // `dotnet run -c Release -- quantize` → quantize to a coarser quantum, the
    //   public entry against the general body (QuantizeBench).
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "swept")
        {
            string profile = System.Environment.GetEnvironmentVariable("SWEPT_PROFILE") is { Length: > 0 } p ? p : "P-gen";
            var cfg = DefaultConfig.Instance.AddFilter(new AnyCategoriesFilter(new[] { profile }))
                .AddExporter(BenchmarkDotNet.Exporters.Json.JsonExporter.Full);   // → Artifacts/results/*-report-full.json for emit_csharp.py
            BenchmarkRunner.Run<SweptBench>(cfg);
            return;
        }
        if (args.Length > 0 && args[0] == "transc")
        {
            var job = Job.Default.WithStrategy(RunStrategy.Throughput).WithWarmupCount(4)
                .WithIterationCount(15).WithLaunchCount(1)
                .WithToolchain(BenchmarkDotNet.Toolchains.InProcess.Emit.InProcessEmitToolchain.Instance);
            BenchmarkRunner.Run<TranscBench>(DefaultConfig.Instance.AddJob(job));
            return;
        }
        if (args.Length > 0 && args[0] == "quantize")
        {
            var job = Job.Default.WithStrategy(RunStrategy.Throughput).WithWarmupCount(4)
                .WithIterationCount(15).WithLaunchCount(1)
                .WithToolchain(BenchmarkDotNet.Toolchains.InProcess.Emit.InProcessEmitToolchain.Instance);
            BenchmarkRunner.Run<QuantizeBench>(DefaultConfig.Instance.AddJob(job));
            return;
        }
        BenchmarkRunner.Run<D128VsSystemDecimal>();
    }
}

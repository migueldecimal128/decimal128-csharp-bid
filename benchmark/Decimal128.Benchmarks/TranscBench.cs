// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Transcendental microbenchmark (D48CsharpWorkOrder.md CS-12): exp, exp10, log, log10,
// pow, pown and compound (CompoundD48OnePlusXWorkOrder.md) through the public
// ties-to-even methods, each over its 64-input pool from the transcendental benchmark
// pools (resources/d48/bench_pool.txt, named for the D48 work that created them; every
// port's transcendental bench runs the same pools). Outside CI; the functions are
// computed in fixed point where that decides (FixedPointElementary.cs,
// D128PowFixedPoint.cs) and otherwise in multiple precision (MultiPrecisionElementary.cs).
//
// A loop-carried counter masked by 63 cycles one input per call, so the whole pool is
// swept across BenchmarkDotNet's invocations and the JIT cannot hoist the call; each
// method returns its result. [MemoryDiagnoser] reports bytes / op (CS-16).
//
// The job (4 warmup, 15 iterations, one launch) is set in Program.Main with the
// InProcess toolchain: BenchmarkDotNet 0.15.8 can't name the 11.0 runtime that a
// local roll-forward run uses, so it can't build its usual child process.
//
// Build & run:  dotnet run -c Release -- transc

using System.IO;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using D = Decimal128.Decimal128;

[MemoryDiagnoser]
public class TranscBench
{
    const int Pool = 64;            // inputs per op (a power of two, so `& Mask`)
    const int Mask = Pool - 1;

    int tick;

    readonly D[] expX = new D[Pool], exp10X = new D[Pool], logX = new D[Pool], log10X = new D[Pool];
    readonly D[] powX = new D[Pool], powY = new D[Pool];
    readonly D[] pownPosX = new D[Pool], pownNegX = new D[Pool];
    readonly int[] pownPosN = new int[Pool], pownNegN = new int[Pool];
    readonly D[] compoundX = new D[Pool];
    readonly D[] logp1X = new D[Pool], log2p1X = new D[Pool], log10p1X = new D[Pool], expm1X = new D[Pool], exp10m1X = new D[Pool];
    readonly int[] compoundN = new int[Pool];

    static string PoolPath([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "resources", "d48", "bench_pool.txt"));

    static readonly string[] Ops = { "exp", "exp10", "log", "log10", "pow", "pown_pos", "pown_neg", "compound",
                                      "logp1", "log2p1", "log10p1", "expm1", "exp10m1" };

    [GlobalSetup]
    public void Setup()
    {
        var count = new Dictionary<string, int>();
        foreach (string raw in File.ReadLines(PoolPath()))
        {
            string line = raw.Trim();
            if ((line.Length == 0) || line.StartsWith('#'))
            {
                continue;
            }
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string op = f[0];
            // A pool for an op this bench doesn't run is skipped, as in every port: the
            // shared pool file can grow without breaking a port pinned to older resources.
            if (Array.IndexOf(Ops, op) < 0)
            {
                continue;
            }
            int i = count.TryGetValue(op, out int c) ? c : 0;
            if (i >= Pool)
            {
                throw new InvalidDataException($"bench_pool.txt: more than {Pool} {op} lines");
            }
            count[op] = i + 1;
            D x = D.Parse(f[1]);
            switch (op)
            {
                case "exp": expX[i] = x; break;
                case "exp10": exp10X[i] = x; break;
                case "log": logX[i] = x; break;
                case "log10": log10X[i] = x; break;
                case "pow": powX[i] = x; powY[i] = D.Parse(f[2]); break;
                case "pown_pos": pownPosX[i] = x; pownPosN[i] = int.Parse(f[2]); break;
                case "pown_neg": pownNegX[i] = x; pownNegN[i] = int.Parse(f[2]); break;
                case "compound": compoundX[i] = x; compoundN[i] = int.Parse(f[2]); break;
                case "logp1": logp1X[i] = x; break;
                case "log2p1": log2p1X[i] = x; break;
                case "log10p1": log10p1X[i] = x; break;
                case "expm1": expm1X[i] = x; break;
                case "exp10m1": exp10m1X[i] = x; break;
                default: throw new InvalidOperationException($"no pool slot for {op}");
            }
        }
        foreach (string op in Ops)
        {
            if (!count.TryGetValue(op, out int n) || (n != Pool))
            {
                throw new InvalidDataException($"bench_pool.txt: {op} has {(count.TryGetValue(op, out int m) ? m : 0)} lines, want {Pool}");
            }
        }
    }

    [Benchmark] public D Exp() => expX[tick++ & Mask].Exp();
    [Benchmark] public D Exp10() => exp10X[tick++ & Mask].Exp10();
    [Benchmark] public D Log() => logX[tick++ & Mask].Log();
    [Benchmark] public D Log10() => log10X[tick++ & Mask].Log10();
    [Benchmark] public D Pow() { int j = tick++ & Mask; return powX[j].Pow(powY[j]); }
    [Benchmark] public D PownPos() { int j = tick++ & Mask; return pownPosX[j].Pown(pownPosN[j]); }
    [Benchmark] public D PownNeg() { int j = tick++ & Mask; return pownNegX[j].Pown(pownNegN[j]); }
    [Benchmark] public D Compound() { int j = tick++ & Mask; return compoundX[j].Compound(compoundN[j]); }
    [Benchmark] public D Logp1() => logp1X[tick++ & Mask].Logp1();
    [Benchmark] public D Log2p1() => log2p1X[tick++ & Mask].Log2p1();
    [Benchmark] public D Log10p1() => log10p1X[tick++ & Mask].Log10p1();
    [Benchmark] public D Expm1() => expm1X[tick++ & Mask].Expm1();
    [Benchmark] public D Exp10m1() => exp10m1X[tick++ & Mask].Exp10m1();
}

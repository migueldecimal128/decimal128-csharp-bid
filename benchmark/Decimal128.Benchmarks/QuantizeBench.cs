// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Quantize to a coarser quantum: the public entry (Rounding.Quantize, which takes
// the exact-division path) against the general body it falls back on
// (d128_quantize_general_rnd_ctxnull), on the mortgagemath row -- the 34-digit
// product 305123.45 x (6.5/1200) to cents in three directions -- and a one-word
// amount 123456.789012 to cents, ties to even.
//
// A loop-carried counter selects one of two slots holding the same value, so the
// JIT cannot hoist the call. The job is set in Program.Main with the InProcess
// toolchain, as for TranscBench.
//
// Build & run:  dotnet run -c Release -- quantize

using BenchmarkDotNet.Attributes;
using Decimal128;
using Decimal128.Internal;
using D = Decimal128.Decimal128;

public class QuantizeBench
{
    int tick;

    readonly D[] wide = new D[2], word = new D[2], cent = new D[2];

    [GlobalSetup]
    public void Setup()
    {
        D rate = D.Parse("6.5").Divide(D.Parse("1200"));
        D w = D.Parse("305123.45").Multiply(rate);
        D a = D.Parse("123456.789012");
        D c = D.Parse("0.01");
        wide[0] = wide[1] = w;
        word[0] = word[1] = a;
        cent[0] = cent[1] = c;
    }

    static D general(D x, D y, Rounding r)
        => new D(D128LogBScaleB.d128_quantize_general_rnd_ctxnull(x.core, y.core, (Round)r, null));

    [Benchmark] public D Wide_tta_new() { int i = tick++ & 1; return Rounding.TiesToAway.Quantize(wide[i], cent[i]); }
    [Benchmark] public D Wide_tta_old() { int i = tick++ & 1; return general(wide[i], cent[i], Rounding.TiesToAway); }
    [Benchmark] public D Wide_tte_new() { int i = tick++ & 1; return Rounding.TiesToEven.Quantize(wide[i], cent[i]); }
    [Benchmark] public D Wide_tte_old() { int i = tick++ & 1; return general(wide[i], cent[i], Rounding.TiesToEven); }
    [Benchmark] public D Wide_away_new() { int i = tick++ & 1; return Rounding.AwayFromZero.Quantize(wide[i], cent[i]); }
    [Benchmark] public D Wide_away_old() { int i = tick++ & 1; return general(wide[i], cent[i], Rounding.AwayFromZero); }
    [Benchmark] public D Word_tte_new() { int i = tick++ & 1; return Rounding.TiesToEven.Quantize(word[i], cent[i]); }
    [Benchmark] public D Word_tte_old() { int i = tick++ & 1; return general(word[i], cent[i], Rounding.TiesToEven); }
}

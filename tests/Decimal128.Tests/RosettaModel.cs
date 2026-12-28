// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Collections.Generic;

namespace Decimal128.Tests;

public enum Source
{
    Dectest,
    Fptest,
    Intel,
    Native,
    // The Cairo University decimal128 vectors: fptest syntax with `h>`
    // (ties-to-away) and the `*+`/`*-`/`V` operators, cohort-exact, no trap column
    // and no `#` result; reconciled strictly (bitwise value, every flag including
    // `u`). CairoVectorsWorkOrder.md C-3, C-6, D-2.
    Cairo
}

public class RosettaCase
{
    public Source Src { get; set; }
    public string Text { get; set; } = "";
    // The corpus operator token (dectest lower-cased; native: the canonical op
    // name), the key runner.exclude names.
    public string Token { get; set; } = "";
    public string Operation { get; set; } = "";
    public List<string> Operands { get; set; } = new();
    public string Result { get; set; } = "";
    public string ExpectedFlags { get; set; } = ""; // canonical xuozi
    public string Rounding { get; set; } = ""; // canonical rounding token
    public string Traps { get; set; } = ""; // fptest/cairo trap column (a cairo case carrying one fails)
}

public enum Outcome
{
    Pass,
    Fail,
    Unsupported
}

public class RosettaResult
{
    public int Total { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public int Unsupported { get; set; }
    public int Skipped { get; set; } // shared per-line skips; not in Total
    public SortedDictionary<string, int> SkipReasons { get; } = new(System.StringComparer.Ordinal); // skips by reason tag
    public List<string> Failures { get; set; } = new();
    public SortedDictionary<string, int> FailedByOp { get; } = new(System.StringComparer.Ordinal);
    public SortedDictionary<string, int> UnsupportedByOp { get; } = new(System.StringComparer.Ordinal);
    public SortedDictionary<string, int> UnsupportedByReason { get; } = new(System.StringComparer.Ordinal); // wrapper runner: per-reason skip counts
    public List<string> SkippedCases { get; } = new();

    internal static void tally(SortedDictionary<string, int> byOp, string op)
    {
        byOp[op] = byOp.TryGetValue(op, out int n) ? (n + 1) : 1;
    }
}

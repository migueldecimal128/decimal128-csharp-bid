// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Comparison754 is the Core's compare currency (used by the compare cores and the IEEE
// 754 predicate family). Its values ARE the tri-state boundary codes (LT = 0, EQ = 1,
// GT = 2, UNORDERED = 3), so the cores cross the wrapper/core boundary with the raw
// value -- no mapping table, no conversion. The CMP754_* constants are the single point
// that names those codes for callers of the `d128_cmp754Quiet*` Int API, so the two
// can never drift.
//
// In C#: the codes are int constants (CrossPlatformArchitecture.md Section 6.3).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class Comparison754
{
    // Comparison754 tri-state codes (the wrapper/core boundary value).
    internal const int CMP754_LT = 0;
    internal const int CMP754_EQ = 1;
    internal const int CMP754_GT = 2;
    internal const int CMP754_UNORDERED = 3;

    internal static int comparison754FromSignum(int signum)
    {
        verify("", signum >= -1 && signum <= 1);
        return signum + 1;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Range predicates d128_fitsInt64 / d128_fitsUInt64 (rounding-independent,
// finite-and-in-range checks used to guard convertToInt64 / UInt64). These
// mirror the Swift TestFitsInt64 boundary cases. Values are built via the core
// string parser so decimal boundaries (e.g. Int64.max + 1, the conservative
// ".5" cases) are exact.

using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class FitsInt64Tests
{
    private static d128 d(string s) => D128Parse.d128_parseOrNaN(s);

    [Fact]
    public void FitsInt64_InRange()
    {
        Assert.True(D128ToIntegral.d128_fitsInt64(d("0")));
        Assert.True(D128ToIntegral.d128_fitsInt64(d("-0")));
        Assert.True(D128ToIntegral.d128_fitsInt64(d("1")));
        Assert.True(D128ToIntegral.d128_fitsInt64(d("-1")));
        Assert.True(D128ToIntegral.d128_fitsInt64(d("3.7")));                    // range only, not integrality
        Assert.True(D128ToIntegral.d128_fitsInt64(d("-3.7")));
        Assert.True(D128ToIntegral.d128_fitsInt64(d("1E-10")));                  // tiny nonzero
        Assert.True(D128ToIntegral.d128_fitsInt64(d("9223372036854775807")));    // Int64.max exactly
        Assert.True(D128ToIntegral.d128_fitsInt64(d("-9223372036854775808")));   // Int64.min exactly
    }

    [Fact]
    public void FitsInt64_OutOfRange()
    {
        Assert.False(D128ToIntegral.d128_fitsInt64(d("9223372036854775808")));   // Int64.max + 1
        Assert.False(D128ToIntegral.d128_fitsInt64(d("-9223372036854775809")));  // Int64.min - 1
        Assert.False(D128ToIntegral.d128_fitsInt64(d("9223372036854775807.5"))); // conservative: real value > max
        Assert.False(D128ToIntegral.d128_fitsInt64(d("18446744073709551615")));  // UInt64.max (> Int64.max)
        Assert.False(D128ToIntegral.d128_fitsInt64(d("1E100")));
    }

    [Fact]
    public void FitsInt64_NonFinite()
    {
        Assert.False(D128ToIntegral.d128_fitsInt64(d("NaN")));
        Assert.False(D128ToIntegral.d128_fitsInt64(d("Infinity")));
        Assert.False(D128ToIntegral.d128_fitsInt64(d("-Infinity")));
    }

    [Fact]
    public void FitsUInt64_InRange()
    {
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("0")));
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("-0")));                    // negative zero converts to 0
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("1")));
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("3.7")));
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("9223372036854775808")));   // > Int64.max, fits UInt64
        Assert.True(D128ToIntegral.d128_fitsUInt64(d("18446744073709551615")));  // UInt64.max exactly
    }

    [Fact]
    public void FitsUInt64_RejectsNegativeAndOverflow()
    {
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("-1")));
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("-0.3")));                 // negative nonzero, even though trunc -> 0
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("18446744073709551616")));  // UInt64.max + 1
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("18446744073709551615.5"))); // conservative
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("NaN")));
        Assert.False(D128ToIntegral.d128_fitsUInt64(d("Infinity")));
    }
}

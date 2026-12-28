// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Xunit;

namespace Decimal128.Tests;

// Exercises the public quiet comparison predicates on Decimal128 (the named IEEE
// forms complementing == / <).
public class QuietComparisonTests
{
    private static readonly Decimal128 two = Decimal128.Parse("2");
    private static readonly Decimal128 three = Decimal128.Parse("3");
    private static readonly Decimal128 twoPointZero = Decimal128.Parse("2.0");

    [Fact]
    public void namedQuietPredicates()
    {
        Assert.True(two.Equal(twoPointZero));
        Assert.True(two.NotEqual(three));
        Assert.False(two.NotEqual(twoPointZero));

        Assert.True(two.Less(three));
        Assert.True(two.LessOrEqual(twoPointZero));

        Assert.True(three.Greater(two));
        Assert.False(two.Greater(three));
        Assert.False(two.Greater(twoPointZero));

        Assert.True(three.GreaterOrEqual(two));
        Assert.True(two.GreaterOrEqual(twoPointZero));
        Assert.False(two.GreaterOrEqual(three));
    }

    [Fact]
    public void nanIsUnordered()
    {
        Decimal128 nan = Decimal128.NaN;

        // NaN is unordered: not-equal is true; ordering predicates are false.
        Assert.True(two.NotEqual(nan));
        Assert.False(two.Greater(nan));
        Assert.False(two.GreaterOrEqual(nan));
        Assert.False(nan.Greater(two));
        Assert.True(two.IsUnordered(nan));
    }
}

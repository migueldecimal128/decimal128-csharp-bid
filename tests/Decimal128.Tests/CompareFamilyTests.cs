// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Xunit;

namespace Decimal128.Tests;

// Exercises the composite quiet predicates on Decimal128 and the signaling predicate
// family on Context (which raise InvalidOperation on any NaN operand).
public class CompareFamilyTests
{
    private static readonly Decimal128 two = Decimal128.Parse("2");
    private static readonly Decimal128 three = Decimal128.Parse("3");
    private static readonly Decimal128 nan = Decimal128.NaN;

    [Fact]
    public void quietComposites()
    {
        // NotGreater == NOT(self > other): true when <= or unordered.
        Assert.True(two.NotGreater(three));
        Assert.False(three.NotGreater(two));
        Assert.True(two.NotGreater(nan));

        // NotLess == NOT(self < other): mirror.
        Assert.True(three.NotLess(two));
        Assert.False(two.NotLess(three));
        Assert.True(two.NotLess(nan));

        // IsOrdered: true iff neither operand is NaN.
        Assert.True(two.IsOrdered(three));
        Assert.False(two.IsOrdered(nan));

        // GreaterUnordered: self > other OR unordered.
        Assert.True(three.GreaterUnordered(two));
        Assert.False(two.GreaterUnordered(three));
        Assert.True(two.GreaterUnordered(nan));

        // LessUnordered: self < other OR unordered (mirror).
        Assert.True(two.LessUnordered(three));
        Assert.False(three.LessUnordered(two));
        Assert.True(two.LessUnordered(nan));
    }

    [Fact]
    public void signalingPredicates()
    {
        var ctx = new Context(Rounding.TiesToEven);
        Decimal128 twoPointZero = Decimal128.Parse("2.0");

        // Boolean results agree with the ordering; no NaN, so no flag raised.
        Assert.True(ctx.GreaterSignaling(three, two));
        Assert.False(ctx.GreaterSignaling(two, three));
        Assert.True(ctx.LessSignaling(two, three));
        Assert.True(ctx.EqualSignaling(two, twoPointZero));
        Assert.True(ctx.NotEqualSignaling(two, three));
        Assert.True(ctx.LessOrEqualSignaling(two, twoPointZero));
        Assert.True(ctx.GreaterOrEqualSignaling(three, two));
        Assert.True(ctx.NotGreaterSignaling(two, three));
        Assert.True(ctx.NotLessSignaling(three, two));
        Assert.True(ctx.IsOrderedSignaling(two, three));
        Assert.False(ctx.IsUnorderedSignaling(two, three));
        Assert.False(ctx.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }

    [Fact]
    public void signalingRaisesOnNaN()
    {
        var ctx = new Context(Rounding.TiesToEven);
        Assert.False(ctx.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));

        // Any NaN operand raises InvalidOperation into the context.
        _ = ctx.GreaterSignaling(two, nan);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));

        // A fresh context: unordered-signaling also signals on NaN.
        var ctx2 = new Context(Rounding.TiesToEven);
        _ = ctx2.IsUnorderedSignaling(two, nan);
        Assert.True(ctx2.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }
}

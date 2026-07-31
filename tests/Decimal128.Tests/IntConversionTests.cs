// Wrapper-level integer conversion (WrapperLayer.md §4.8), mirroring the Swift
// WrapperTests.toInt64Conversions cases. Three separable concerns with no silent
// conversion: (a) range guard FitsInt64/FitsUInt64, (b) fallible-exact throwing
// ToInt64Exact/ToUInt64Exact, (c) directed Context.ToInt64 forms (unchanged).

using System;
using Xunit;

namespace Decimal128.Tests;

public class IntConversionTests
{
    [Fact]
    public void RangeGuard_FitsInt64_And_FitsUInt64()
    {
        Decimal128 threeSeven = Decimal128.Parse("3.7");

        // (a) Range guard: rounding-independent, range only (not integrality).
        Assert.True(threeSeven.FitsInt64);
        Assert.True(threeSeven.FitsUInt64);
        Assert.True(Decimal128.Parse("-3.7").FitsInt64);
        Assert.False(Decimal128.Parse("-3.7").FitsUInt64);          // negative nonzero
        Assert.True(Decimal128.Parse("-0").FitsUInt64);             // -0 converts to 0
        Assert.False(Decimal128.Parse("1E100").FitsInt64);
        Assert.False(Decimal128.NaN.FitsInt64);
        Assert.False(Decimal128.Infinity.FitsInt64);
    }

    [Fact]
    public void FallibleExact_SucceedsOnlyForExactIntegersInRange()
    {
        // (b) Fallible-exact: succeeds only for exact integers in range.
        Assert.Equal(3L, new Decimal128(3).ToInt64Exact());
        Assert.Equal(-3L, new Decimal128(-3).ToInt64Exact());
        Assert.Equal(3UL, new Decimal128(3).ToUInt64Exact());
        Assert.Equal(0UL, Decimal128.Parse("-0").ToUInt64Exact()); // -0 -> 0
        Assert.Equal(long.MaxValue, Decimal128.Parse("9223372036854775807").ToInt64Exact());
        Assert.Equal(long.MinValue, Decimal128.Parse("-9223372036854775808").ToInt64Exact());
        Assert.Equal(ulong.MaxValue, Decimal128.Parse("18446744073709551615").ToUInt64Exact());
    }

    [Fact]
    public void FallibleExact_ThrowsOnFractionOutOfRangeOrNonFinite()
    {
        Assert.Throws<OverflowException>(() => Decimal128.Parse("3.7").ToInt64Exact());        // fractional
        Assert.Throws<OverflowException>(() => new Decimal128(-3).ToUInt64Exact());            // negative
        Assert.Throws<OverflowException>(() => Decimal128.Parse("1E100").ToInt64Exact());      // out of range
        Assert.Throws<OverflowException>(() => Decimal128.Parse("9223372036854775808").ToInt64Exact()); // Int64.max + 1
        Assert.Throws<OverflowException>(() => Decimal128.NaN.ToInt64Exact());                 // NaN
        Assert.Throws<OverflowException>(() => Decimal128.Infinity.ToInt64Exact());            // infinity
        Assert.Throws<OverflowException>(() => Decimal128.Infinity.ToUInt64Exact());
    }

    [Fact]
    public void Directed_ContextForms_RoundAndTrackFlags()
    {
        Decimal128 threeSeven = Decimal128.Parse("3.7");
        Decimal128 twoFive = Decimal128.Parse("2.5");

        // (c) Directed forms round a fraction (unchanged).
        Context tte = new Context(Rounding.TiesToEven);
        Assert.Equal(4L, tte.ToInt64(threeSeven));
        Assert.Equal(2L, tte.ToInt64(twoFive));                    // ties to even
        Context tp = new Context(Rounding.TowardPositive);
        Assert.Equal(3L, tp.ToInt64(twoFive));

        // signal-inexact variant records a discarded fraction...
        Context ctx = new Context(Rounding.TiesToEven);
        _ = ctx.ToInt64Exact(threeSeven);
        Assert.True((ctx.RaisedFlags & DecimalFlags.Inexact) != 0);

        // ...but an exact value raises nothing.
        Context ctxExact = new Context(Rounding.TiesToEven);
        _ = ctxExact.ToInt64Exact(new Decimal128(5));
        Assert.Equal(DecimalFlags.None, ctxExact.RaisedFlags);

        // Out-of-range is an invalid conversion.
        Context ctxRange = new Context(Rounding.TiesToEven);
        _ = ctxRange.ToInt64(Decimal128.Parse("1E100"));
        Assert.True((ctxRange.RaisedFlags & DecimalFlags.InvalidOperation) != 0);
    }
}

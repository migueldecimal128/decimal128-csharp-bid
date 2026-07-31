using System;
using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class WrapperTests
{
    [Fact]
    public void TestConstruction()
    {
        Decimal128 d1 = new Decimal128(123);
        Assert.Equal("123", d1.ToString());

        Decimal128 d2 = new Decimal128(-456L);
        Assert.Equal("-456", d2.ToString());

        Decimal128 d3 = new Decimal128(789U);
        Assert.Equal("789", d3.ToString());

        Decimal128 d4 = new Decimal128(999UL);
        Assert.Equal("999", d4.ToString());

        Decimal128 implicitInt = 12;
        Assert.Equal("12", implicitInt.ToString());

        Decimal128 implicitLong = -34L;
        Assert.Equal("-34", implicitLong.ToString());
    }

    [Fact]
    public void TestParseAndTryParse()
    {
        Decimal128 d = Decimal128.Parse("12.34");
        Assert.Equal("12.34", d.ToString());

        Assert.True(Decimal128.TryParse("-0.005", out Decimal128 res));
        Assert.Equal("-0.005", res.ToString());

        Assert.False(Decimal128.TryParse("invalid-text", out Decimal128 fail));
        Assert.Equal(default, fail);

        Decimal128 nan = Decimal128.ParseOrNaN("not-a-number");
        Assert.True(nan.IsNaN);
        Assert.False(nan.IsSignalingNaN);
    }

    [Fact]
    public void TestClassification()
    {
        Assert.True(Decimal128.NaN.IsNaN);
        Assert.True(Decimal128.SignalingNaN.IsSignalingNaN);
        Assert.True(Decimal128.Infinity.IsInfinity);
        Assert.True(Decimal128.NegativeInfinity.IsNegative);
        Assert.True(Decimal128.Zero.IsZero);
        Assert.True(Decimal128.MinusZero.IsNegative);
        Assert.False(Decimal128.Infinity.IsFinite);
        Assert.Equal(DecimalClass.PositiveNormal, Decimal128.Parse("1.23").DecimalClass);

        // isCanonical / isNormal / isSubnormal
        Assert.True(Decimal128.Parse("1.23").IsCanonical);
        Assert.True(Decimal128.NaN.IsCanonical);
        Assert.True(Decimal128.Infinity.IsCanonical);

        Assert.True(Decimal128.Parse("1.23").IsNormal);
        Assert.False(Decimal128.Parse("1.23").IsSubnormal);

        Decimal128 sub = Decimal128.Parse("1E-6150");
        Assert.True(sub.IsSubnormal);
        Assert.False(sub.IsNormal);

        // Zero, NaN and infinities are neither normal nor subnormal.
        Assert.False(Decimal128.Zero.IsNormal);
        Assert.False(Decimal128.Zero.IsSubnormal);
        Assert.False(Decimal128.NaN.IsNormal);
        Assert.False(Decimal128.Infinity.IsSubnormal);
    }

    [Fact]
    public void TestMinMaxFamily()
    {
        Decimal128 neg3 = Decimal128.Parse("-3");
        Decimal128 pos2 = Decimal128.Parse("2");

        Assert.Equal("-3", Decimal128.Minimum(neg3, pos2).ToString());
        Assert.Equal("2", Decimal128.Maximum(neg3, pos2).ToString());

        // Magnitude forms compare |x| vs |y|: |2| < |-3|.
        Assert.Equal("2", Decimal128.MinimumMagnitude(neg3, pos2).ToString());
        Assert.Equal("-3", Decimal128.MaximumMagnitude(neg3, pos2).ToString());

        // "Number" forms ignore a quiet NaN operand in favor of the number.
        Decimal128 nan = Decimal128.NaN;
        Assert.Equal("2", Decimal128.MinimumNumber(nan, pos2).ToString());
        Assert.Equal("2", Decimal128.MaximumNumber(nan, pos2).ToString());
        Assert.Equal("-3", Decimal128.MinimumMagnitudeNumber(nan, neg3).ToString());
        Assert.Equal("-3", Decimal128.MaximumMagnitudeNumber(nan, neg3).ToString());
        Assert.True(Decimal128.MinimumNumber(nan, nan).IsNaN);

        // Context "number" forms agree with the value-level forms.
        Context ctx = new Context();
        Assert.Equal("2", ctx.MinimumNumber(nan, pos2).ToString());
        Assert.Equal("2", ctx.MaximumNumber(nan, pos2).ToString());
        Assert.Equal("-3", ctx.MinimumMagnitudeNumber(nan, neg3).ToString());
        Assert.Equal("-3", ctx.MaximumMagnitudeNumber(nan, neg3).ToString());
    }

    [Fact]
    public void TestComparePartial()
    {
        Decimal128 two = Decimal128.Parse("2");
        Decimal128 three = Decimal128.Parse("3");

        Assert.Equal(DecimalComparison.Less, two.ComparePartial(three));
        Assert.Equal(DecimalComparison.Greater, three.ComparePartial(two));
        Assert.Equal(DecimalComparison.Equal, two.ComparePartial(Decimal128.Parse("2.0")));
        Assert.Equal(DecimalComparison.Unordered, two.ComparePartial(Decimal128.NaN));
        Assert.Equal(DecimalComparison.Unordered, Decimal128.NaN.ComparePartial(two));

        // Named quiet predicates: NotEqual / Greater / GreaterOrEqual.
        Assert.True(two.NotEqual(three));
        Assert.False(two.NotEqual(Decimal128.Parse("2.0")));
        Assert.True(three.Greater(two));
        Assert.False(two.Greater(three));
        Assert.False(two.Greater(Decimal128.Parse("2.0")));
        Assert.True(three.GreaterOrEqual(two));
        Assert.True(two.GreaterOrEqual(Decimal128.Parse("2.0")));
        Assert.False(two.GreaterOrEqual(three));

        // NaN is unordered: not-equal is true, ordering predicates are false.
        Assert.True(two.NotEqual(Decimal128.NaN));
        Assert.False(two.Greater(Decimal128.NaN));
        Assert.False(two.GreaterOrEqual(Decimal128.NaN));
    }

    [Fact]
    public void TestCopySign()
    {
        Decimal128 five = Decimal128.Parse("5");
        Decimal128 negOne = Decimal128.Parse("-1");
        Decimal128 posOne = Decimal128.Parse("1");

        // Magnitude of the first operand, sign of the second.
        Assert.Equal("-5", Decimal128.CopySign(five, negOne).ToString());
        Assert.Equal("5", Decimal128.CopySign(five, posOne).ToString());
        Assert.Equal("5", Decimal128.CopySign(Decimal128.Parse("-5"), posOne).ToString());
        Assert.True(Decimal128.CopySign(Decimal128.Zero, negOne).IsNegative);
    }

    [Fact]
    public void TestBasicOperators()
    {
        Decimal128 a = 10;
        Decimal128 b = 3;

        Assert.Equal("13", (a + b).ToString());
        Assert.Equal("7", (a - b).ToString());
        Assert.Equal("30", (a * b).ToString());
        Assert.Equal("3.333333333333333333333333333333333", (a / b).ToString());
        Assert.Equal((a % b).ToString(), a.RemainderTrunc(b).ToString());
        Assert.Equal("1", (a % b).ToString());
        Assert.Equal("-10", (-a).ToString());
    }

    [Fact]
    public void TestComparisonOperators()
    {
        Decimal128 a = 5;
        Decimal128 b = 10;
        Decimal128 c = 5;

        Assert.True(a < b);
        Assert.True(b > a);
        Assert.True(a <= b);
        Assert.True(a <= c);
        Assert.True(b >= a);
        Assert.True(a >= c);
        Assert.True(a == c);
        Assert.True(a != b);
    }

    [Fact]
    public void TestEqualsAndGetHashCode()
    {
        Decimal128 a = Decimal128.Parse("1.0");
        Decimal128 b = Decimal128.Parse("1.00");
        Decimal128 c = Decimal128.Parse("2.0");

        Assert.True(a.Equals(b));
        Assert.False(a.Equals(c));

        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a.GetHashCode(), c.GetHashCode());
    }

    [Fact]
    public void TestCompareTo()
    {
        Decimal128 a = 5;
        Decimal128 b = 10;

        Assert.True(a.CompareTo(b) < 0);
        Assert.True(b.CompareTo(a) > 0);
        Assert.Equal(0, a.CompareTo(a));

        // NaN sorting tests
        Decimal128 nan = Decimal128.NaN;
        Assert.True(nan.CompareTo(a) < 0);
        Assert.True(a.CompareTo(nan) > 0);
        Assert.Equal(0, nan.CompareTo(nan));
    }

    [Fact]
    public void TestIFormattable()
    {
        Decimal128 d = Decimal128.Parse("1.23E+5");
        Assert.Equal("1.23E+5", d.ToString());
        Assert.Equal("1.23E+5", d.ToString("e"));
        Assert.Equal("123E+3", d.ToString("eng"));
        Assert.Equal("123E+3", d.ToString("raw"));
    }

    [Fact]
    public void TestScaleBAndQuantize()
    {
        Decimal128 d = 12;
        Assert.Equal("1.2E+3", d.ScaleB(2).ToString());

        Decimal128 target = Decimal128.Parse("1.000");
        Assert.Equal("12.000", d.Quantize(target).ToString());
    }

    [Fact]
    public void TestSameQuantumAndExponent()
    {
        Decimal128 a = Decimal128.Parse("1.23");
        Decimal128 b = Decimal128.Parse("4.56");
        Decimal128 c = Decimal128.Parse("7.8");

        Assert.True(a.SameQuantum(b));
        Assert.False(a.SameQuantum(c));

        Assert.Equal(-2, a.QuantumExponent());
        Assert.Equal(-1, c.QuantumExponent());
    }

    [Fact]
    public void TestStripTrailingZeros()
    {
        Decimal128 d = Decimal128.Parse("12.300");
        Assert.Equal("12.3", d.StripTrailingZeros().ToString());
    }

    [Fact]
    public void TestBIDAndDPD()
    {
        Decimal128 original = Decimal128.Parse("3.1415926535");

        UInt128 bid = original.ToBid128();
        Decimal128 bidDecoded = Decimal128.FromBid128(bid);
        Assert.True(original.Equals(bidDecoded));

        UInt128 dpd = original.ToDpd128();
        Decimal128 dpdDecoded = Decimal128.FromDpd128(dpd);
        Assert.True(original.Equals(dpdDecoded));
    }

    [Fact]
    public void TestContextAddAndFlags()
    {
        Context ctx = new Context(Rounding.TowardZero);
        Decimal128 a = Decimal128.Parse("10.005");
        Decimal128 b = Decimal128.Parse("0.002");

        // Rounded to toward zero
        Decimal128 result = ctx.Add(a, b);
        Assert.Equal(DecimalFlags.None, ctx.RaisedFlags);

        // Division by zero
        ctx.ClearFlags();
        Decimal128 divByZero = ctx.Divide(a, Decimal128.Zero);
        Assert.True(divByZero.IsInfinity);
        Assert.Equal(DecimalFlags.DivisionByZero, ctx.RaisedFlags);
    }

    [Fact]
    public void TestCompareFamily()
    {
        Decimal128 two = Decimal128.Parse("2");
        Decimal128 three = Decimal128.Parse("3");
        Decimal128 nan = Decimal128.NaN;

        // Quiet composite predicates.
        Assert.True(two.NotGreater(three));
        Assert.False(three.NotGreater(two));
        Assert.True(two.NotGreater(nan));      // unordered => not greater

        Assert.True(three.NotLess(two));
        Assert.False(two.NotLess(three));
        Assert.True(two.NotLess(nan));         // unordered => not less

        Assert.True(two.IsOrdered(three));
        Assert.False(two.IsOrdered(nan));

        Assert.True(three.GreaterUnordered(two));
        Assert.False(two.GreaterUnordered(three));
        Assert.True(two.GreaterUnordered(nan));   // unordered counts

        Assert.True(two.LessUnordered(three));
        Assert.False(three.LessUnordered(two));
        Assert.True(two.LessUnordered(nan));      // unordered counts

        // Signaling predicates on Context.
        Context ctx = new Context();
        Assert.True(ctx.GreaterSignaling(three, two));
        Assert.False(ctx.GreaterSignaling(two, three));

        // Signaling comparison with a NaN operand raises invalid-operation.
        ctx.ClearFlags();
        bool eq = ctx.EqualSignaling(two, Decimal128.NaN);
        Assert.False(eq);
        Assert.True((ctx.RaisedFlags & DecimalFlags.InvalidOperation) != 0);
    }

    private static readonly Rounding[] AllDirections =
    {
        Rounding.TiesToEven, Rounding.TiesToAway, Rounding.TowardZero,
        Rounding.TowardPositive, Rounding.TowardNegative,
    };

    // The flag-free math surface on Rounding (_rnd) must be bit-identical to the
    // flag-tracking Context surface (_ctx) in every direction — they forward to the
    // same core body. (C# has no corpus-driven wrapper rosetta like the sibling ports,
    // so this stands in for the shared _rnd-vs-_ctx cross-check.)
    [Fact]
    public void TestRoundingMathMatchesContext()
    {
        Decimal128 two = 2, three = 3, ten = 10, half = Decimal128.Parse("0.5");
        foreach (Rounding r in AllDirections)
        {
            Context ctx = new Context(r);
            Assert.Equal(ctx.Sqrt(two).ToBid128(), r.Sqrt(two).ToBid128());
            Assert.Equal(ctx.Square(three).ToBid128(), r.Square(three).ToBid128());
            Assert.Equal(ctx.Exp(two).ToBid128(), r.Exp(two).ToBid128());
            Assert.Equal(ctx.Exp10(half).ToBid128(), r.Exp10(half).ToBid128());
            Assert.Equal(ctx.Ln(ten).ToBid128(), r.Ln(ten).ToBid128());
            Assert.Equal(ctx.Log10(two).ToBid128(), r.Log10(two).ToBid128());
            Assert.Equal(ctx.FusedMultiplyAdd(two, three, half).ToBid128(), r.FusedMultiplyAdd(two, three, half).ToBid128());
            Assert.Equal(ctx.Pow(two, half).ToBid128(), r.Pow(two, half).ToBid128());
            Assert.Equal(ctx.Pow(two, 10).ToBid128(), r.Pow(two, 10).ToBid128());
            Assert.Equal(ctx.RootN(two, 3).ToBid128(), r.RootN(two, 3).ToBid128());
            Assert.Equal(ctx.Compound(half, 3).ToBid128(), r.Compound(half, 3).ToBid128());
        }

        // Sanity: directed rounding of an inexact result actually diverges, so the
        // per-direction equalities above have teeth.
        Assert.NotEqual(
            Rounding.TowardPositive.Ln(ten).ToBid128(),
            Rounding.TowardNegative.Ln(ten).ToBid128());
    }

    // The bare (ties-to-even) instance methods must equal the Rounding.TiesToEven
    // (_rnd) forms.
    [Fact]
    public void TestBareMathIsTiesToEven()
    {
        Decimal128 two = 2, three = 3, ten = 10, half = Decimal128.Parse("0.5");
        Rounding r = Rounding.TiesToEven;
        Assert.Equal(r.Sqrt(two).ToBid128(), two.Sqrt().ToBid128());
        Assert.Equal(r.Square(three).ToBid128(), three.Square().ToBid128());
        Assert.Equal(r.Exp(two).ToBid128(), two.Exp().ToBid128());
        Assert.Equal(r.Exp10(half).ToBid128(), half.Exp10().ToBid128());
        Assert.Equal(r.Ln(ten).ToBid128(), ten.Ln().ToBid128());
        Assert.Equal(r.Log10(two).ToBid128(), two.Log10().ToBid128());
        Assert.Equal(r.Pow(two, half).ToBid128(), two.Pow(half).ToBid128());
        Assert.Equal(r.Pow(two, 10).ToBid128(), two.Pow(10).ToBid128());
        Assert.Equal(r.RootN(two, 3).ToBid128(), two.RootN(3).ToBid128());
        Assert.Equal(r.Compound(half, 3).ToBid128(), half.Compound(3).ToBid128());
        // fma bare: c.FusedMultiplyAdd(a, b) = a*b + c.
        Assert.Equal(r.FusedMultiplyAdd(two, three, half).ToBid128(), half.FusedMultiplyAdd(two, three).ToBid128());
    }

    [Fact]
    public void TestSquareAllLevels()
    {
        Decimal128 x = Decimal128.Parse("1.5");
        UInt128 want = Decimal128.Parse("2.25").ToBid128();
        Assert.Equal(want, x.Square().ToBid128());
        Assert.Equal(want, Rounding.TiesToEven.Square(x).ToBid128());
        Assert.Equal(want, new Context(Rounding.TiesToEven).Square(x).ToBid128());
    }

    [Fact]
    public void TestRoundingRoundToIntegral()
    {
        Decimal128 twoPointFive = Decimal128.Parse("2.5");
        Assert.Equal("2", Rounding.TiesToEven.RoundToIntegral(twoPointFive).ToString());
        Assert.Equal("2", Rounding.TowardZero.RoundToIntegral(twoPointFive).ToString());
        Assert.Equal("3", Rounding.TowardPositive.RoundToIntegral(twoPointFive).ToString());
    }
}

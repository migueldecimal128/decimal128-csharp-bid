// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using Xunit;

namespace Decimal128.Tests;

// Exercises the public wrapper surface end-to-end, through the public Decimal128 /
// Context / Rounding API only — the API a real consumer sees, sitting on top of the
// validated core. Test names and cases follow Swift's Decimal128WrapperTests; the C#
// idioms the other ports lack (IFormattable, Equals/GetHashCode, IComparable order,
// the throwing exact conversions) are checked inside the test they belong to.
public class Decimal128WrapperTests
{
    private static Decimal128 D(string s) => Decimal128.Parse(s);

    [Fact]
    public void constructFromInt()
    {
        Assert.Equal("42", new Decimal128(42).ToString());
        Assert.Equal("-7", new Decimal128(-7).ToString());
        Assert.True(new Decimal128(0).IsZero);

        // Every integer width constructs exactly, explicitly or implicitly.
        Assert.Equal("-456", new Decimal128(-456L).ToString());
        Assert.Equal("789", new Decimal128(789U).ToString());
        Assert.Equal("999", new Decimal128(999UL).ToString());
        Decimal128 implicitInt = 12;
        Assert.Equal("12", implicitInt.ToString());
        Decimal128 implicitLong = -34L;
        Assert.Equal("-34", implicitLong.ToString());
    }

    [Fact]
    public void parseValidAndInvalid()
    {
        Assert.True(Decimal128.TryParse("3.14", out Decimal128 pi));
        Assert.Equal("3.14", pi.ToString());
        Assert.True(Decimal128.TryParse("-1E+10", out _));
        Assert.False(Decimal128.TryParse("not a number", out Decimal128 fail));
        Assert.Equal(default, fail);

        // Parse throws where TryParse returns false; ParseOrNaN yields a quiet NaN.
        Assert.Throws<FormatException>(() => Decimal128.Parse("not a number"));
        Decimal128 nan = Decimal128.ParseOrNaN("not a number");
        Assert.True(nan.IsNaN);
        Assert.False(nan.IsSignalingNaN);
    }

    [Fact]
    public void constructionFromValueAndString()
    {
        Decimal128 a = 100;
        Decimal128 b = D("2.5");
        Assert.True(a == new Decimal128(100));
        Assert.Equal("2.5", b.ToString());
    }

    [Fact]
    public void arithmetic()
    {
        Decimal128 x = D("0.1");
        Decimal128 y = D("0.2");
        // The headline decimal property: 0.1 + 0.2 is exactly 0.3.
        Assert.Equal("0.3", (x + y).ToString());
        Assert.True(new Decimal128(6) * new Decimal128(7) == new Decimal128(42));
        Assert.True(new Decimal128(10) - new Decimal128(3) == new Decimal128(7));
        Assert.True(new Decimal128(1) / new Decimal128(4) == D("0.25"));
        // % is the truncating remainder.
        Assert.Equal("1", (new Decimal128(10) % new Decimal128(3)).ToString());
    }

    [Fact]
    public void accumulation()
    {
        Decimal128 acc = 0;
        acc += new Decimal128(5);
        acc -= new Decimal128(2);
        acc *= new Decimal128(4);
        Assert.True(acc == new Decimal128(12));
    }

    [Fact]
    public void comparingAndSorting()
    {
        Decimal128[] unsorted = { 3, 1, 2, -5, 10 };
        Decimal128[] sorted = unsorted.OrderBy(v => v).ToArray();
        Assert.Equal(new Decimal128[] { -5, 1, 2, 3, 10 }, sorted);
        Assert.True(new Decimal128(1) < new Decimal128(2));
        Assert.True(Decimal128.Zero == new Decimal128(0));

        // IComparable puts NaN first, so a sort is total.
        Decimal128 five = 5;
        Assert.True(Decimal128.NaN.CompareTo(five) < 0);
        Assert.True(five.CompareTo(Decimal128.NaN) > 0);
        Assert.Equal(0, Decimal128.NaN.CompareTo(Decimal128.NaN));
    }

    [Fact]
    public void ieeeEqualitySemantics()
    {
        // +0 == -0, and NaN != NaN, matching double.
        Assert.True(new Decimal128(0) == -new Decimal128(0));
        Assert.True(Decimal128.NaN != Decimal128.NaN);
        Assert.False(Decimal128.NaN < new Decimal128(1));

        // Equals(object) follows the .NET contract instead (as double.Equals does):
        // NaN equals itself, cohorts are equal, and equal values hash alike.
        Assert.True(Decimal128.NaN.Equals(Decimal128.NaN));
        Assert.True(D("1.0").Equals(D("1.00")));
        Assert.False(D("1.0").Equals(D("2.0")));
        Assert.Equal(D("1.0").GetHashCode(), D("1.00").GetHashCode());
    }

    [Fact]
    public void signAndMagnitude()
    {
        Assert.Equal("-3", (-new Decimal128(3)).ToString());
        Assert.True(new Decimal128(-9).Abs() == new Decimal128(9));
        Decimal128 v = 4;
        v = v.Negate();
        Assert.True(v == new Decimal128(-4));
    }

    [Fact]
    public void classification()
    {
        Assert.True(Decimal128.Infinity.IsInfinity);
        Assert.True((-Decimal128.Infinity).IsInfinity);
        Assert.True(Decimal128.NaN.IsNaN);
        Assert.True(Decimal128.SignalingNaN.IsSignalingNaN);
        Assert.True(new Decimal128(0).IsFinite);
        Assert.True(new Decimal128(-1).IsNegative);
        Assert.False(new Decimal128(1).IsNegative);
    }

    [Fact]
    public void roundingModeBridge()
    {
        Decimal128 third = Rounding.TowardZero.Divide(1, 3);
        // Toward-zero keeps the last digit a 3, never rounding the tail up.
        Assert.EndsWith("3", third.ToString());

        Decimal128 up = Rounding.TowardPositive.Divide(1, 3);
        Assert.EndsWith("4", up.ToString());
    }

    [Fact]
    public void formatStyles()
    {
        Decimal128 v = D("1500");
        Assert.Equal("1500", v.ToString("auto"));
        Assert.Equal("1.500E+3", v.ToString("e"));
        Assert.Equal("1500E+0", v.ToString("raw"));
        Assert.Equal("+1500E+0", v.ToString("IntelLibbid"));
        Assert.Equal("-50E-3", D("-0.050").ToString("IntelLibbid"));
        Assert.Equal("-Inf", D("-Infinity").ToString("IntelLibbid"));
        Assert.Equal("+NaN", D("NaN12").ToString("IntelLibbid"));
        Assert.Equal("-SNaN", D("-sNaN").ToString("IntelLibbid"));
        // Engineering keeps a value within plain range as-is (it only forces an
        // exponent — a multiple of 3 — once out of plain range).
        Assert.Equal("1500", v.ToString("eng"));

        Decimal128 w = D("0.00001234");
        Assert.Equal("1.234E-5", w.ToString("e"));
        Assert.Equal("0.00001234", w.ToString());

        // IFormattable: the short and long spellings agree, an unknown one throws.
        Assert.Equal(v.ToString("e"), v.ToString("exp"));
        Assert.Equal(v.ToString("raw"), v.ToString("r"));
        Assert.Throws<FormatException>(() => v.ToString("x"));
    }

    [Fact]
    public void decimalFlagsBitLayout()
    {
        // Raw bit positions are load-bearing: they must equal the core's Exception754
        // ordering so a snapshot crosses as a bare int.
        Assert.Equal(1 << 0, (int)DecimalFlags.InvalidOperation);
        Assert.Equal(1 << 1, (int)DecimalFlags.DivisionByZero);
        Assert.Equal(1 << 2, (int)DecimalFlags.Overflow);
        Assert.Equal(1 << 3, (int)DecimalFlags.Underflow);
        Assert.Equal(1 << 4, (int)DecimalFlags.Inexact);
    }

    [Fact]
    public void decimalFlagsSetAlgebra()
    {
        DecimalFlags f = DecimalFlags.Inexact | DecimalFlags.Overflow;
        Assert.True(f.HasFlag(DecimalFlags.Overflow));
        Assert.False(f.HasFlag(DecimalFlags.Underflow));
        Assert.Equal((1 << 4) | (1 << 2), (int)f);
        f |= DecimalFlags.Underflow;
        Assert.True(f.HasFlag(DecimalFlags.Underflow));
        // Round-trips through the raw int the core boundary hands back.
        Assert.Equal(f, (DecimalFlags)(int)f);
        Assert.Equal(0, (int)DecimalFlags.None);
    }

    [Fact]
    public void contextAccumulatesAndClearsFlags()
    {
        var ctx = new Context();
        Assert.Equal(DecimalFlags.None, ctx.RaisedFlags);

        // 1/3 is inexact.
        _ = ctx.Divide(1, 3);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.Inexact));

        ctx.ClearFlags();
        Assert.Equal(DecimalFlags.None, ctx.RaisedFlags);

        // An exact operation raises nothing.
        _ = ctx.Add(2, 2);
        Assert.Equal(DecimalFlags.None, ctx.RaisedFlags);
    }

    [Fact]
    public void contextSignalsDivisionByZero()
    {
        var ctx = new Context();
        Decimal128 result = ctx.Divide(1, 0);
        Assert.True(result.IsInfinity);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.DivisionByZero));
    }

    [Fact]
    public void contextRoundingDirects()
    {
        // Same operation, two directions, through a context.
        var down = new Context(Rounding.TowardZero);
        var up = new Context(Rounding.TowardPositive);
        Decimal128 a = down.Divide(2, 3);
        Decimal128 b = up.Divide(2, 3);
        Assert.EndsWith("6", a.ToString());   // 0.666…6 truncated
        Assert.EndsWith("7", b.ToString());   // rounded up
        Assert.True(down.RaisedFlags.HasFlag(DecimalFlags.Inexact));
    }

    // MARK: - Broadened op coverage

    [Fact]
    public void squareRootAndFma()
    {
        Assert.True(new Decimal128(144).Sqrt() == new Decimal128(12));
        Assert.True(new Decimal128(9).Sqrt() == new Decimal128(3));
        // 1 + 2*3 with a single rounding (c.FusedMultiplyAdd(a, b) = a*b + c).
        Assert.True(new Decimal128(1).FusedMultiplyAdd(2, 3) == new Decimal128(7));
        Assert.Equal("2.25", D("1.5").Square().ToString());

        var ctx = new Context();
        _ = ctx.Sqrt(2);   // √2 is inexact
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.Inexact));
    }

    [Fact]
    public void transcendentals()
    {
        Assert.True(new Decimal128(0).Exp() == new Decimal128(1));       // e^0 = 1
        Assert.True(new Decimal128(2).Exp10() == new Decimal128(100));   // 10^2 = 100
        Assert.True(new Decimal128(1).Log() == new Decimal128(0));        // ln 1 = 0
        Assert.True(D("1000").Log10() == new Decimal128(3));             // log10 1000 = 3
    }

    [Fact]
    public void remainders()
    {
        // Truncating: quotient toward zero (5/3 -> 1, rem 2).
        Assert.True(new Decimal128(5).RemainderTrunc(3) == new Decimal128(2));
        // IEEE nearest: quotient to nearest even (5/3 -> 2, rem -1).
        Assert.True(new Decimal128(5).RemainderNear(3) == new Decimal128(-1));
    }

    [Fact]
    public void roundToIntegral()
    {
        Assert.True(D("2.5").RoundToIntegral() == new Decimal128(2));   // ties to even
        Assert.True(D("3.5").RoundToIntegral() == new Decimal128(4));   // ties to even
        Assert.True(Rounding.TowardZero.RoundToIntegral(D("2.5")) == new Decimal128(2));
        Assert.True(Rounding.TowardPositive.RoundToIntegral(D("2.5")) == new Decimal128(3));

        var ctx = new Context();
        _ = ctx.RoundToIntegral(D("2.5"));
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.Inexact));
    }

    [Fact]
    public void adjacentValues()
    {
        Assert.True(new Decimal128(1).NextUp() > new Decimal128(1));
        Assert.True(new Decimal128(1).NextDown() < new Decimal128(1));
    }

    [Fact]
    public void scaleAndQuantum()
    {
        Assert.True(new Decimal128(5).ScaleB(2) == new Decimal128(500));
        Decimal128 v = D("2.5");
        Assert.Equal("2.5", v.Quantize(D("0.1")).ToString());
        Assert.Equal("2", v.Quantize(1).ToString());   // to integer, ties to even
        Assert.True(v.SameQuantum(D("0.1")));
        Assert.False(v.SameQuantum(1));
    }

    [Fact]
    public void minMax()
    {
        Assert.True(Decimal128.Minimum(2, 5) == new Decimal128(2));
        Assert.True(Decimal128.Maximum(2, 5) == new Decimal128(5));
        Assert.True(Decimal128.MinimumMagnitude(-3, 2) == new Decimal128(2));
        Assert.True(Decimal128.MaximumMagnitude(-3, 2) == new Decimal128(-3));
        // NaN propagates (IEEE 754-2019 minimum/maximum).
        Assert.True(Decimal128.Minimum(Decimal128.NaN, 5).IsNaN);
    }

    [Fact]
    public void finerClassification()
    {
        Assert.True(new Decimal128(1).IsNormal);
        Assert.False(new Decimal128(0).IsNormal);
        Assert.True(new Decimal128(1).IsCanonical);
        Assert.False(new Decimal128(1).IsSubnormal);
        Assert.True(Decimal128.TryParse("1E-6176", out Decimal128 tiny));
        Assert.True(tiny.IsSubnormal);
    }

    [Fact]
    public void totalOrderAndCopySign()
    {
        Assert.True(new Decimal128(1).IsTotallyOrdered(2));
        Assert.False(new Decimal128(2).IsTotallyOrdered(1));
        // NaN is greatest in total order.
        Assert.True(new Decimal128(1).IsTotallyOrdered(Decimal128.NaN));

        // Magnitude of the first operand, sign of the second.
        Assert.True(Decimal128.CopySign(5, -1) == new Decimal128(-5));
        Assert.True(Decimal128.CopySign(-5, 1) == new Decimal128(5));
    }

    [Fact]
    public void threeWayCompare()
    {
        Assert.Equal(DecimalComparison.Less, new Decimal128(1).ComparePartial(2));
        Assert.Equal(DecimalComparison.Equal, new Decimal128(2).ComparePartial(2));
        Assert.Equal(DecimalComparison.Greater, new Decimal128(3).ComparePartial(2));
        Assert.Equal(DecimalComparison.Unordered, Decimal128.NaN.ComparePartial(1));
        // Cohorts compare numerically equal under the IEEE compare.
        Assert.Equal(DecimalComparison.Equal, D("1.0").ComparePartial(D("1.00")));
    }

    [Fact]
    public void compareSignalsOnNaN()
    {
        // Quiet compare: a *quiet* NaN does not signal; a signaling NaN does.
        var q = new Context();
        _ = q.ComparePartial(Decimal128.NaN, 1);
        Assert.Equal(DecimalFlags.None, q.RaisedFlags);

        var s = new Context();
        _ = s.ComparePartial(Decimal128.SignalingNaN, 1);
        Assert.True(s.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));

        // Signaling compare: even a quiet NaN signals.
        var sig = new Context();
        DecimalComparison r = sig.ComparePartialSignaling(Decimal128.NaN, 1);
        Assert.Equal(DecimalComparison.Unordered, r);
        Assert.True(sig.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }

    [Fact]
    public void totalOrderingThreeWay()
    {
        Assert.Equal(DecimalComparison.Less, new Decimal128(1).TotalOrdering(2));
        Assert.Equal(DecimalComparison.Equal, new Decimal128(2).TotalOrdering(2));
        // Distinct cohorts are NOT equal under total order (it never returns
        // Unordered, and it distinguishes 1.0 from 1.00).
        Assert.NotEqual(DecimalComparison.Equal, D("1.0").TotalOrdering(D("1.00")));
        // Magnitude total order ignores sign.
        Assert.Equal(DecimalComparison.Equal, new Decimal128(-5).TotalMagnitudeOrdering(5));
    }

    [Fact]
    public void ieeePredicates()
    {
        Assert.True(new Decimal128(1).Equal(1));
        Assert.True(new Decimal128(1).Less(2));
        Assert.True(new Decimal128(2).LessOrEqual(2));
        Assert.True(Decimal128.NaN.IsUnordered(1));
        Assert.False(new Decimal128(1).IsUnordered(2));
        // NaN is unequal and not less-than anything.
        Assert.False(Decimal128.NaN.Equal(Decimal128.NaN));
        Assert.False(Decimal128.NaN.Less(1));
    }

    [Fact]
    public void integerDivisionAndRemainder()
    {
        Assert.True(new Decimal128(7).IntegerDivide(2) == new Decimal128(3));
        var ctx = new Context();
        Decimal128 r = ctx.RemainderNear(7, 0);
        Assert.True(r.IsNaN);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }

    [Fact]
    public void minMaxNumberIgnoresNaN()
    {
        // "Number" forms return the number when one operand is NaN…
        Assert.True(Decimal128.MaximumNumber(Decimal128.NaN, 5) == new Decimal128(5));
        Assert.True(Decimal128.MinimumNumber(2, Decimal128.NaN) == new Decimal128(2));
        // …whereas the propagating forms yield NaN.
        Assert.True(Decimal128.Maximum(Decimal128.NaN, 5).IsNaN);
    }

    [Fact]
    public void contextParseIEEE()
    {
        // Valid, in-precision: exact, no flags.
        var ctx = new Context();
        Assert.Equal("3.14", ctx.ParseOrNaN("3.14").ToString());
        Assert.Equal(DecimalFlags.None, ctx.RaisedFlags);

        // Over-precision literal (35 digits) is rounded -> inexact.
        var ctxRound = new Context();
        Decimal128 v = ctxRound.ParseOrNaN("1.0000000000000000000000000000000005");
        Assert.True(v.IsFinite);
        Assert.True(ctxRound.RaisedFlags.HasFlag(DecimalFlags.Inexact));

        // Malformed input -> quiet NaN + InvalidOperation (never a throw).
        var ctxBad = new Context();
        Assert.True(ctxBad.ParseOrNaN("not a number").IsNaN);
        Assert.True(ctxBad.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));

        // Rounding direction governs the over-precision rounding.
        var up = new Context(Rounding.TowardPositive);
        Decimal128 r = up.ParseOrNaN("1.0000000000000000000000000000000001");
        Assert.EndsWith("1", r.ToString());   // rounded up at the 34th digit
    }

    [Fact]
    public void classAndQuantumExponent()
    {
        Assert.Equal(DecimalClass.PositiveNormal, new Decimal128(1).DecimalClass);
        Assert.Equal(DecimalClass.NegativeNormal, new Decimal128(-1).DecimalClass);
        Assert.Equal(DecimalClass.PositiveZero, new Decimal128(0).DecimalClass);
        Assert.Equal(DecimalClass.NegativeZero, (-new Decimal128(0)).DecimalClass);
        Assert.Equal(DecimalClass.PositiveInfinity, Decimal128.Infinity.DecimalClass);
        Assert.Equal(DecimalClass.QuietNaN, Decimal128.NaN.DecimalClass);
        Assert.Equal(DecimalClass.SignalingNaN, Decimal128.SignalingNaN.DecimalClass);
        Assert.Equal(DecimalClass.PositiveSubnormal, D("1E-6176").DecimalClass);

        // Quantum exponent = the value's decimal (stored) exponent.
        Assert.Equal(-2, D("1.00").QuantumExponent());
        Assert.Equal(5, D("1E5").QuantumExponent());
        // NaN is an invalid quantum query.
        var ctx = new Context();
        _ = ctx.QuantumExponent(Decimal128.NaN);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }

    [Fact]
    public void toInt64Conversions()
    {
        Decimal128 threeSeven = D("3.7");
        Decimal128 twoFive = D("2.5");

        // (a) Range guard: rounding-independent, range only (not integrality).
        Assert.True(threeSeven.FitsInt64);
        Assert.True(threeSeven.FitsUInt64);
        Assert.True((-threeSeven).FitsInt64);
        Assert.False((-threeSeven).FitsUInt64);                    // negative nonzero
        Assert.True(D("-0").FitsUInt64);                           // -0 converts to 0
        Assert.False(D("1E100").FitsInt64);
        Assert.False(Decimal128.NaN.FitsInt64);
        Assert.False(Decimal128.Infinity.FitsInt64);

        // (b) Fallible-exact: succeeds only for exact integers in range, and throws
        // OverflowException otherwise (the .NET checked-conversion idiom).
        Assert.Equal(3L, new Decimal128(3).ToInt64Exact());
        Assert.Equal(-3L, new Decimal128(-3).ToInt64Exact());
        Assert.Equal(3UL, new Decimal128(3).ToUInt64Exact());
        Assert.Equal(0UL, D("-0").ToUInt64Exact());                // -0 -> 0
        Assert.Equal(long.MaxValue, D("9223372036854775807").ToInt64Exact());
        Assert.Equal(long.MinValue, D("-9223372036854775808").ToInt64Exact());
        Assert.Equal(ulong.MaxValue, D("18446744073709551615").ToUInt64Exact());
        Assert.Throws<OverflowException>(() => threeSeven.ToInt64Exact());                 // fractional
        Assert.Throws<OverflowException>(() => new Decimal128(-3).ToUInt64Exact());        // negative
        Assert.Throws<OverflowException>(() => D("1E100").ToInt64Exact());                 // out of range
        Assert.Throws<OverflowException>(() => D("9223372036854775808").ToInt64Exact());   // Int64.max + 1
        Assert.Throws<OverflowException>(() => Decimal128.NaN.ToInt64Exact());             // NaN
        Assert.Throws<OverflowException>(() => Decimal128.Infinity.ToUInt64Exact());       // infinity

        // (c) Directed forms round a fraction (unchanged).
        Assert.Equal(4L, Rounding.TiesToEven.ToInt64(threeSeven));
        Assert.Equal(2L, Rounding.TiesToEven.ToInt64(twoFive));   // ties to even
        Assert.Equal(3L, Rounding.TowardPositive.ToInt64(twoFive));

        // The signal-inexact variant records a discarded fraction…
        var ctx = new Context();
        _ = ctx.ToInt64Exact(threeSeven);
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.Inexact));
        // …but an exact value raises nothing.
        var ctxExact = new Context();
        _ = ctxExact.ToInt64Exact(5);
        Assert.Equal(DecimalFlags.None, ctxExact.RaisedFlags);

        // Out-of-range is an invalid conversion.
        var ctxRange = new Context();
        _ = ctxRange.ToInt64(D("1E100"));
        Assert.True(ctxRange.RaisedFlags.HasFlag(DecimalFlags.InvalidOperation));
    }

    [Fact]
    public void bidDpdInterchange()
    {
        // Both encodings round-trip losslessly, preserving value AND cohort.
        foreach (string s in new[] { "3.14", "-1E+10", "0", "-0", "1.00", "Infinity", "-Infinity", "NaN" })
        {
            Decimal128 v = D(s);
            string raw = v.ToString("raw");
            Assert.Equal(raw, Decimal128.FromBid128(v.ToBid128()).ToString("raw"));
            Assert.Equal(raw, Decimal128.FromDpd128(v.ToDpd128()).ToString("raw"));
        }
        // Cohort survives the round trip (1.00 stays 1.00, not 1).
        Assert.Equal("1.00", Decimal128.FromDpd128(D("1.00").ToDpd128()).ToString());
        // The two encodings of the same value decode equal.
        Assert.True(Decimal128.FromBid128(new Decimal128(42).ToBid128()) == new Decimal128(42));
    }

    [Fact]
    public void stripTrailingZerosAndLogB()
    {
        Assert.Equal("1.2", D("1.200").StripTrailingZeros().ToString());
        Assert.True(D("1000").ILogB() == new Decimal128(3));   // adjusted exponent

        var ctx = new Context();
        Decimal128 r = ctx.ILogB(0);
        Assert.True(r.IsInfinity && r.IsNegative);            // logB(0) = -Inf
        Assert.True(ctx.RaisedFlags.HasFlag(DecimalFlags.DivisionByZero));
    }
}

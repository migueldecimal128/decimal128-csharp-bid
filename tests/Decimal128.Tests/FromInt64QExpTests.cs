// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using Xunit;

namespace Decimal128.Tests;

// FromInt64QExp: n * 10^qExp from a signed coefficient and a quantum exponent.
// In range it packs exactly; out of range it is ScaleB. The reference for both
// is ScaleB of the parsed integer, compared bit for bit with the same flags, in
// every rounding direction. Mirrors decimal128-c's test_from_int64_qexp.c.
public class FromInt64QExpTests
{
    private static bool SignBit(Decimal128 x) => (x.ToBid128() >> 127) != 0;

    [Theory]
    [InlineData(1234L, -2, "12.34")]
    [InlineData(-1234L, -2, "-12.34")]
    [InlineData(0L, -2, "0.00")]
    [InlineData(long.MinValue, 0, "-9223372036854775808")]
    [InlineData(long.MaxValue, 6111, "9.223372036854775807E+6129")]
    [InlineData(-1L, -6176, "-1E-6176")]
    public void packsInRange(long n, int qExp, string want)
    {
        Decimal128 x = Decimal128.FromInt64QExp(n, qExp);
        Assert.Equal(want, x.ToString());
        Assert.Equal(qExp, x.QuantumExponent());
        var c = new Context();
        Assert.Equal(x.ToBid128(), c.FromInt64QExp(n, qExp).ToBid128());
        Assert.Equal(DecimalFlags.None, c.RaisedFlags);
    }

    [Fact]
    public void zeroIsPositive()
    {
        Assert.False(SignBit(Decimal128.FromInt64QExp(0, -2)));
    }

    [Fact]
    public void outOfRange()
    {
        var c = new Context();
        Decimal128 x = c.FromInt64QExp(5, 6112);
        Assert.Equal("5.0E+6112", x.ToString());
        Assert.Equal(DecimalFlags.None, c.RaisedFlags);

        x = c.FromInt64QExp(1, 6200);
        Assert.True(x.IsInfinity && !SignBit(x));
        Assert.Equal(DecimalFlags.Overflow | DecimalFlags.Inexact,
            c.RaisedFlags & (DecimalFlags.Overflow | DecimalFlags.Inexact));

        c.ClearFlags();
        x = c.FromInt64QExp(15, -6177);
        Assert.Equal("2E-6176", x.ToString());
        Assert.Equal(DecimalFlags.Underflow | DecimalFlags.Inexact,
            c.RaisedFlags & (DecimalFlags.Underflow | DecimalFlags.Inexact));

        x = Decimal128.FromInt64QExp(-1, int.MaxValue);
        Assert.True(x.IsInfinity && SignBit(x));
        Assert.True(Decimal128.FromInt64QExp(1, int.MinValue).IsZero);
    }

    [Fact]
    public void matchesScaleB()
    {
        long[] ns =
        {
            0, 1, -1, 9, -10, 1234, -1234, 999999999999999999, long.MaxValue, -long.MaxValue, long.MinValue,
            5000000000000000000, 15, 25, -35,
        };
        // The Go test's exponents, limited to C#'s int (its math.MinInt/MaxInt are
        // int32's limits here).
        int[] qs =
        {
            int.MinValue, -100000, -6200, -6195, -6177, -6176, -6175, -2, 0, 2, 6100, 6110,
            6111, 6112, 6125, 6129, 6130, 6145, 6146, 6200, 100000, int.MaxValue,
        };
        Rounding[] dirs =
        {
            Rounding.TiesToEven, Rounding.TiesToAway, Rounding.TowardZero, Rounding.TowardPositive,
            Rounding.TowardNegative, Rounding.AwayFromZero, Rounding.Round05Up,
        };
        foreach (long n in ns)
        {
            Decimal128 parsed = Decimal128.Parse(n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (int q in qs)
            {
                foreach (Rounding r in dirs)
                {
                    var got = new Context(r);
                    var want = new Context(r);
                    Decimal128 x = got.FromInt64QExp(n, q);
                    Decimal128 y = want.ScaleB(parsed, q);
                    Assert.True(x.ToBid128() == y.ToBid128() && got.RaisedFlags == want.RaisedFlags,
                        $"n={n} qExp={q} {r}: {x} flags {got.RaisedFlags}, ScaleB {y} flags {want.RaisedFlags}");
                }
                Decimal128 a = Decimal128.FromInt64QExp(n, q), b = parsed.ScaleB(q);
                Assert.True(a.ToBid128() == b.ToBid128(), $"n={n} qExp={q}: {a}, ScaleB {b}");
            }
        }
    }
}

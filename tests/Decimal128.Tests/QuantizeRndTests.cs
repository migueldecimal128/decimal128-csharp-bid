// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Xunit;

namespace Decimal128.Tests;

// The quantize _rnd rung, through the public wrapper: Rounding.Quantize carries a
// rounding direction with NO flag sink, and agrees with the Context.Quantize
// (flag-bearing) rung fed the same direction.
public class QuantizeRndTests
{
    private static readonly Decimal128 x = Decimal128.Parse("2.175");
    private static readonly Decimal128 q = Decimal128.Parse("0.01");

    [Fact]
    public void roundingQuantizeHonorsDirection()
    {
        // toward-zero truncates, ties-even rounds — direction is load-bearing.
        Assert.True(Rounding.TowardZero.Quantize(x, q) == Decimal128.Parse("2.17"));
        Assert.True(Rounding.TiesToEven.Quantize(x, q) == Decimal128.Parse("2.18"));

        // bare instance method is the ties-even form.
        Assert.True(x.Quantize(q) == Decimal128.Parse("2.18"));
    }

    [Fact]
    public void rndAgreesWithCtx()
    {
        foreach (Rounding r in new[] { Rounding.TowardZero, Rounding.TiesToEven, Rounding.TowardPositive, Rounding.TowardNegative, Rounding.TiesToAway })
        {
            var ctx = new Context(r);
            Assert.True(r.Quantize(x, q) == ctx.Quantize(x, q), $"quantize _rnd vs _ctx disagree for {r}");
        }
    }
}

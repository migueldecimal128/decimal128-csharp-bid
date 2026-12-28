// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.ResidueClassify;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Residue conformance (D17): the (round << 1) | sticky encoding, and the
// single-discarded-digit map (0 -> EXACT, 1-4 -> LT_HALF, 5 -> HALF,
// 6-9 -> GT_HALF).
public class ResidueTests
{
    [Fact]
    public void encodingValuesAreFrozen()
    {
        Assert.Equal(0, (int)Residue.RESIDUE_EXACT);
        Assert.Equal(1, (int)Residue.RESIDUE_LT_HALF);
        Assert.Equal(2, (int)Residue.RESIDUE_HALF);
        Assert.Equal(3, (int)Residue.RESIDUE_GT_HALF);
    }

    [Fact]
    public void fromDecimalDigit_mapsEachDigit()
    {
        Assert.Equal(Residue.RESIDUE_EXACT, residueFromDecimalDigit(0));
        Assert.Equal(Residue.RESIDUE_LT_HALF, residueFromDecimalDigit(1));
        Assert.Equal(Residue.RESIDUE_LT_HALF, residueFromDecimalDigit(4));
        Assert.Equal(Residue.RESIDUE_HALF, residueFromDecimalDigit(5));
        Assert.Equal(Residue.RESIDUE_GT_HALF, residueFromDecimalDigit(6));
        Assert.Equal(Residue.RESIDUE_GT_HALF, residueFromDecimalDigit(9));
    }
}

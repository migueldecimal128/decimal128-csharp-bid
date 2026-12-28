// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.DivMagic;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift Tests/PrimitiveTests/TestU128Div10.swift.
public class U128Div10Tests
{
    private static readonly BigInteger U64_MAX = ((BigInteger.One << 64) - BigInteger.One);
    private static readonly BigInteger U128_MAX = ((BigInteger.One << 128) - BigInteger.One);

    private record TC(string name, BigInteger n, Residue expectedResidue);

    private static readonly TC[] TCS = {
            new TC("zero", BigInteger.Zero, Residue.RESIDUE_EXACT),
            new TC("small_exact", new BigInteger(100), Residue.RESIDUE_EXACT),
            new TC("small_ltHalf", new BigInteger(102), Residue.RESIDUE_LT_HALF),
            new TC("small_half", new BigInteger(105), Residue.RESIDUE_HALF),
            new TC("small_gtHalf", new BigInteger(107), Residue.RESIDUE_GT_HALF),
            new TC("uint64_boundary", U64_MAX, Residue.RESIDUE_HALF),
            new TC("uint128_max", U128_MAX, Residue.RESIDUE_HALF),
    };

    [Fact]
    public void testCases()
    {
        foreach (TC tc in TCS)
        {
            long dw0 = lo64(tc.n);
            long dw1 = lo64((tc.n >> 64));
            quot128Residue qr = div1e1_q128res_128_magic(dw0, dw1);
            BigInteger q = ((u(qr.quotDw1) << 64) | u(qr.quotDw0));
            Check.Equal((tc.n / new BigInteger(10)), q, "quotient: " + tc.name);
            Check.Equal(tc.expectedResidue, qr.residue, "residue: " + tc.name);
        }
    }
}

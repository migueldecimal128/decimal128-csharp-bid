// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.Tier0;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Tier-0 conformance (PrimitiveLayer.md Section 3.2). The cases deliberately
// exercise the sign boundary, where the unsigned contract diverges from
// the signed `long` limbs, since that divergence is the whole reason these ops
// are named.
public class Tier0Tests
{
    private static readonly long MAX_U = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL); // 2^64 - 1, "-1" signed
    private static readonly long BIT63 = unchecked((long)0x8000_0000_0000_0000UL); // 2^63, "min" signed

    [Fact]
    public void umulHi_matchesBigInteger()
    {
        long[] xs = {0L, 1L, 2L, 10L, BIT63, MAX_U, 0x0123_4567_89AB_CDEFL, unchecked((long)0xDEAD_BEEF_CAFE_BABEUL)};
        foreach (long a in xs)
        {
            foreach (long b in xs)
            {
                long expected = lo64(((u(a) * u(b)) >> 64));
                Check.Equal(expected, umulHi_64_64x64(a, b), "umulHi(" + ((ulong)a).ToString() + ", " + ((ulong)b).ToString() + ")");
            }
        }
    }

    [Fact]
    public void udiv_urem_unsignedSemantics()
    {
        // MAX_U / 2: signed division of -1 would give 0; unsigned must give 2^63 - 1.
        Assert.Equal(0x7FFF_FFFF_FFFF_FFFFL, udiv_64_64x64(MAX_U, 2L));
        Assert.Equal(1L, urem_64_64x64(MAX_U, 2L));
        // BIT63 (2^63) / 3.
        Assert.Equal(lo64((u(BIT63) / new BigInteger(3))), udiv_64_64x64(BIT63, 3L));
        Assert.Equal(lo64(mod(u(BIT63), new BigInteger(3))), urem_64_64x64(BIT63, 3L));
        Assert.Equal(0L, udiv_64_64x64(5L, 7L));
        Assert.Equal(5L, urem_64_64x64(5L, 7L));
    }

    [Fact]
    public void ucmp_isMinusOneZeroPlusOne_acrossSignBoundary()
    {
        // Signed: BIT63 < 1. Unsigned: BIT63 (2^63) > 1.
        Assert.Equal(1, ucmp_int_64x64(BIT63, 1L));
        Assert.Equal(-1, ucmp_int_64x64(1L, BIT63));
        Assert.Equal(0, ucmp_int_64x64(MAX_U, MAX_U));
        Assert.Equal(1, ucmp_int_64x64(MAX_U, 0L)); // 2^64-1 > 0
        Assert.Equal(-1, ucmp_int_64x64(0L, 1L));
    }

    [Fact]
    public void clz_definedAtZeroAndBoundaries()
    {
        Assert.Equal(64, clz_int_64(0L));
        Assert.Equal(0, clz_int_64(BIT63));   // top bit set
        Assert.Equal(0, clz_int_64(MAX_U));
        Assert.Equal(63, clz_int_64(1L));
        Assert.Equal(56, clz_int_64(0xFFL));
    }

    [Fact]
    public void ushr_isLogicalNotArithmetic()
    {
        // Arithmetic >> on MAX_U (-1) stays -1; logical >>> must zero-fill.
        Assert.Equal(0x7FFF_FFFF_FFFF_FFFFL, ushr_64_64(MAX_U, 1));
        Assert.Equal(1L, ushr_64_64(MAX_U, 63));
        Assert.Equal(MAX_U, ushr_64_64(MAX_U, 0));
        Assert.Equal(1L, ushr_64_64(BIT63, 63));
    }

    [Fact]
    public void hi32_lo32_splitDword()
    {
        long v = unchecked((long)0xDEAD_BEEF_CAFE_BABEUL);
        Assert.Equal(0x0000_0000_DEAD_BEEFL, hi32_64(v));
        Assert.Equal(0x0000_0000_CAFE_BABEL, lo32_64(v));
        // Reassembly round-trips.
        Assert.Equal(v, (hi32_64(v) << 32) | lo32_64(v));
        Assert.Equal(0L, hi32_64(0xCAFE_BABEL & 0xFFFF_FFFFL));
    }
}

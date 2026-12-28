// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// mulPow10 conformance (PrimitiveLayer.md D4), cross-checked against
// BigInteger.
public class MulPow10Tests
{
    private static readonly BigInteger MOD128 = (BigInteger.One << 128);
    private static readonly BigInteger MOD256 = (BigInteger.One << 256);
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);

    private static BigInteger bi128(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    private static BigInteger bi(U256 v)
    {
        return ((((u(v.dw3) << 192) | (u(v.dw2) << 128)) | (u(v.dw1) << 64)) | u(v.dw0));
    }

    private static BigInteger ten(int p)
    {
        return BigInteger.Pow(new BigInteger(10), p);
    }

    private static readonly long[][] X128 = {
            new[] {0L, 0L}, new[] {1L, 0L}, new[] {MAX, 0L}, new[] {MAX, MAX},
            new[] {0x0123_4567_89AB_CDEFL, 0x0000_0000_DEAD_BEEFL}, new[] {0L, 1L}
    };

    [Fact]
    public void mulPow10_128_128_wrapsMod2pow128()
    {
        foreach (long[] x in X128)
        {
            for (int p = 0; p <= 38; p++)
            {
                BigInteger expected = mod((bi128(x[0], x[1]) * ten(p)), MOD128);
                U128 r = mulPow10_128_128(x[0], x[1], p);
                Check.Equal(expected, bi128(r.dw0, r.dw1), "10^" + p);
            }
        }
    }

    [Fact]
    public void mulPow10_256_128_fitOrTrap()
    {
        foreach (long[] x in X128)
        {
            for (int p = 0; p <= 77; p++)
            {
                BigInteger expected = (bi128(x[0], x[1]) * ten(p));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Check.Equal(expected, bi(mulPow10_256_128(x[0], x[1], p)), "10^" + p);
                }
                else
                {
                    expectTrap("mulPow10_256_128", x[0], x[1], p);
                }
            }
        }
    }

    [Fact]
    public void mulPow10_256_256_hiZero_allPaths()
    {
        // x <= 128 bits: every path here uses an exact multiply, so fit/trap
        // is exact across the full power range.
        foreach (long[] x in X128)
        {
            for (int p = 0; p <= 77; p++)
            {
                BigInteger expected = (bi128(x[0], x[1]) * ten(p));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Check.Equal(expected, bi(mulPow10_256_256(x[0], x[1], 0L, 0L, p)), "10^" + p);
                }
                else
                {
                    expectTrap("mulPow10_256_256", x[0], x[1], 0L, 0L, p);
                }
            }
        }
    }

    [Fact]
    public void mulPow10_256_256_wideX_smallPow_exact()
    {
        // x > 128 bits, pow <= 38: routes through exact 256x64 / 256x128.
        U256[] wide = {
                new U256(MAX, MAX, 1L, 0L),
                new U256(0x1234L, 0x5678L, 0x9ABCL, 0L),
                new U256(MAX, MAX, MAX, 0L),
                new U256(1L, 0L, 0L, 1L),
        };
        foreach (U256 x in wide)
        {
            for (int p = 0; p <= 38; p++)
            {
                BigInteger expected = (bi(x) * ten(p));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Check.Equal(expected, bi(mulPow10_256_256(x.dw0, x.dw1, x.dw2, x.dw3, p)), "10^" + p);
                }
                else
                {
                    expectTrap("mulPow10_256_256", x.dw0, x.dw1, x.dw2, x.dw3, p);
                }
            }
        }
    }

    [Fact]
    public void mulPow10_256_256_wideX_bigPow_traps()
    {
        // x > 2^128 and pow in 39..77: the product exceeds 2^256 (x >= 2^131,
        // 10^39 > 2^129), so mulPow10_256_256 must trap.
        U256[] wide = {
                new U256(0x1234L, 0x5678L, 0x0000_00ABL, 0L),
                new U256(MAX, 0x00FFL, 0x000FL, 0L),
                new U256(7L, 0L, 0L, 1L),
        };
        foreach (U256 x in wide)
        {
            for (int p = 39; p <= 77; p++)
            {
                Assert.True((bi(x) * ten(p)).CompareTo(MOD256) >= 0);
                expectTrap("mulPow10_256_256", x.dw0, x.dw1, x.dw2, x.dw3, p);
            }
        }
    }
}

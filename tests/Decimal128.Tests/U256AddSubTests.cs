// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// U256 add/sub/subAbs conformance (PrimitiveLayer.md Section 4.2),
// cross-checked against BigInteger. Trapping ops are checked both for the
// in-range result and for the overflow/underflow abort.
public class U256AddSubTests
{
    private static readonly BigInteger MOD256 = (BigInteger.One << 256);
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);
    private static readonly long BIT63 = unchecked((long)0x8000_0000_0000_0000UL);

    private static readonly U256[] S = {
            new U256(0L, 0L, 0L, 0L),
            new U256(1L, 0L, 0L, 0L),
            new U256(MAX, 0L, 0L, 0L),
            new U256(MAX, MAX, 0L, 0L),
            new U256(MAX, MAX, MAX, 0L),
            new U256(MAX, MAX, MAX, MAX),
            new U256(0x0123_4567_89AB_CDEFL, unchecked((long)0x89AB_CDEF_0123_4567UL), unchecked((long)0xDEAD_BEEF_CAFE_BABEUL), 1L),
            new U256(BIT63, BIT63, BIT63, BIT63),
    };

    private static BigInteger bi(long dw0, long dw1, long dw2, long dw3)
    {
        return ((((u(dw3) << 192) | (u(dw2) << 128)) | (u(dw1) << 64)) | u(dw0));
    }

    private static BigInteger bi(U256 v)
    {
        return bi(v.dw0, v.dw1, v.dw2, v.dw3);
    }

    private static BigInteger bi128(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    [Fact]
    public void add_256x256_andOverflowTrap()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger expected = (bi(x) + bi(y));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Assert.Equal(expected, bi(add_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3,
                                    y.dw0, y.dw1, y.dw2, y.dw3)));
                }
                else
                {
                    expectTrap("add_256_256x256", x.dw0, x.dw1, x.dw2, x.dw3,
                                    y.dw0, y.dw1, y.dw2, y.dw3);
                }
            }
        }
    }

    [Fact]
    public void add_256x128_andOverflowTrap()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger expected = (bi(x) + bi128(y.dw0, y.dw1));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Assert.Equal(expected, bi(add_256_256x128(x.dw0, x.dw1, x.dw2, x.dw3, y.dw0, y.dw1)));
                }
                else
                {
                    expectTrap("add_256_256x128", x.dw0, x.dw1, x.dw2, x.dw3, y.dw0, y.dw1);
                }
            }
        }
    }

    [Fact]
    public void add_256x64_andOverflowTrap()
    {
        long[] ys = {0L, 1L, MAX, BIT63};
        foreach (U256 x in S)
        {
            foreach (long y in ys)
            {
                BigInteger expected = (bi(x) + u(y));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Assert.Equal(expected, bi(add_256_256x64(x.dw0, x.dw1, x.dw2, x.dw3, y)));
                }
                else
                {
                    expectTrap("add_256_256x64", x.dw0, x.dw1, x.dw2, x.dw3, y);
                }
            }
        }
    }

    [Fact]
    public void add_128x128_neverOverflows()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger expected = (bi128(x.dw0, x.dw1) + bi128(y.dw0, y.dw1));
                Assert.Equal(expected, bi(add_256_128x128(x.dw0, x.dw1, y.dw0, y.dw1)));
            }
        }
    }

    [Fact]
    public void sub_256x256_andUnderflowTrap()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger bx = bi(x);
                BigInteger by = bi(y);
                if (bx.CompareTo(by) >= 0)
                {
                    Assert.Equal((bx - by), bi(sub_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3,
                                    y.dw0, y.dw1, y.dw2, y.dw3)));
                }
                else
                {
                    expectTrap("sub_256_256x256", x.dw0, x.dw1, x.dw2, x.dw3,
                                    y.dw0, y.dw1, y.dw2, y.dw3);
                }
            }
        }
    }

    [Fact]
    public void subAbs_256x256_absAndSwap()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger bx = bi(x);
                BigInteger by = bi(y);
                diff256Swap d = subAbs_d256swap_256x256(x.dw0, x.dw1, x.dw2, x.dw3,
                        y.dw0, y.dw1, y.dw2, y.dw3);
                Assert.Equal(BigInteger.Abs((bx - by)), bi(d.diffDw0, d.diffDw1, d.diffDw2, d.diffDw3));
                Assert.Equal(by.CompareTo(bx) > 0, d.swap);
            }
        }
    }

    [Fact]
    public void subAbs_256x128_absAndSwap()
    {
        foreach (U256 x in S)
        {
            foreach (U256 y in S)
            {
                BigInteger bx = bi(x);
                BigInteger by = bi128(y.dw0, y.dw1);
                diff256Swap d = subAbs_d256swap_256x128(x.dw0, x.dw1, x.dw2, x.dw3, y.dw0, y.dw1);
                Assert.Equal(BigInteger.Abs((bx - by)), bi(d.diffDw0, d.diffDw1, d.diffDw2, d.diffDw3));
                Assert.Equal(by.CompareTo(bx) > 0, d.swap);
            }
        }
    }
}

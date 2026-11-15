// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// U256 mul conformance (PrimitiveLayer.md Section 4.2), cross-checked
// against BigInteger.
public class U256MulTests
{
    private static readonly BigInteger MOD256 = (BigInteger.One << 256);
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);

    private static readonly long[] LIMBS = {
            0L, 1L, MAX, unchecked((long)0x8000_0000_0000_0000UL), 0x0123_4567_89AB_CDEFL, unchecked((long)0xDEAD_BEEF_CAFE_BABEUL)
    };

    private static BigInteger bi(U256 v)
    {
        return ((((u(v.dw3) << 192) | (u(v.dw2) << 128)) | (u(v.dw1) << 64)) | u(v.dw0));
    }

    private static BigInteger bi128(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    [Fact]
    public void mul_128x128_isExactFullWidth()
    {
        foreach (long x0 in LIMBS)
        {
            foreach (long x1 in LIMBS)
            {
                foreach (long y0 in LIMBS)
                {
                    foreach (long y1 in LIMBS)
                    {
                        BigInteger expected = (bi128(x0, x1) * bi128(y0, y1));
                        Check.Equal(expected, bi(mul_256_128x128(x0, x1, y0, y1)), "mul_256_128x128");
                    }
                }
            }
        }
    }

    [Fact]
    public void mul_256x64_andOverflowTrap()
    {
        long[] ys = {0L, 1L, MAX, 1000000L};
        foreach (long x3 in LIMBS)
        {
            foreach (long y in ys)
            {
                long x0 = 0x0123_4567_89AB_CDEFL;
                long x1 = unchecked((long)0xCAFE_BABE_0000_0001UL);
                long x2 = 0x0000_0000_DEAD_BEEFL;
                BigInteger expected = ((((u(x0) | (u(x1) << 64)) | (u(x2) << 128)) | (u(x3) << 192)) * u(y));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Assert.Equal(expected, bi(mul_256_256x64(x0, x1, x2, x3, y)));
                }
                else
                {
                    expectTrap("mul_256_256x64", x0, x1, x2, x3, y);
                }
            }
        }
    }

    [Fact]
    public void mul_256x128_andOverflowTrap()
    {
        long[][] xs = {
                new[] {1L, 0L, 0L, 0L},
                new[] {MAX, MAX, 0L, 0L},
                new[] {MAX, MAX, MAX, 0L},
                new[] {0x1L, 0x2L, 0x3L, 0x4L},
                new[] {MAX, MAX, MAX, MAX},
        };
        long[][] ys = {new[] {1L, 0L}, new[] {MAX, 0L}, new[] {MAX, MAX}, new[] {0xDEADL, 0xBEEFL}};
        foreach (long[] x in xs)
        {
            foreach (long[] y in ys)
            {
                BigInteger expected = (bi(new U256(x[0], x[1], x[2], x[3])) * bi128(y[0], y[1]));
                if (expected.CompareTo(MOD256) < 0)
                {
                    Assert.Equal(expected, bi(mul_256_256x128(x[0], x[1], x[2], x[3], y[0], y[1])));
                }
                else
                {
                    expectTrap("mul_256_256x128", x[0], x[1], x[2], x[3], y[0], y[1]);
                }
            }
        }
    }

    [Fact]
    public void mul_128x64_interior_isExact()
    {
        foreach (long x0 in LIMBS)
        {
            foreach (long x1 in LIMBS)
            {
                foreach (long y in LIMBS)
                {
                    Check.Equal((bi128(x0, x1) * u(y)), bi(mul_256_128x64(u128Of(x0, x1), (ulong)y)), "mul_256_128x64");
                }
            }
        }
    }

    [Fact]
    public void mul_256x256_withinEnvelope_isExact()
    {
        // Operands bounded to <= 2^120 (top limb <= 2^56) so intermediate
        // columns stay within the 128-bit accumulator — the supported
        // envelope. Products here are <= 2^240 and verified exactly.
        long[] small = {0L, 1L, 0x00FF_FFFF_FFFF_FFFFL, 0x0012_3456_789A_BCDEL};
        long[] full = {0L, 1L, MAX, unchecked((long)0xCAFE_BABE_1234_5678UL)};
        foreach (long x2 in small)
        {
            foreach (long x0 in full)
            {
                foreach (long y2 in small)
                {
                    foreach (long y0 in full)
                    {
                        U256 x = new U256(x0, 0L, x2, 0L);
                        U256 y = new U256(y0, 0L, y2, 0L);
                        BigInteger expected = (bi(x) * bi(y));
                        if (expected.CompareTo(MOD256) < 0)
                        {
                            Assert.Equal(expected, bi(mul_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3,
                                            y.dw0, y.dw1, y.dw2, y.dw3)));
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void mul_256x256_clearOverflowTraps()
    {
        // 2^200 * 2^200 = 2^400, unambiguously over 2^256.
        long hiLimb = 1L << (200 - 192); // bit 200 lives in limb 3
        U256 big = new U256(0L, 0L, 0L, hiLimb);
        expectTrap("mul_256_256x256", big.dw0, big.dw1, big.dw2, big.dw3,
                        big.dw0, big.dw1, big.dw2, big.dw3);
    }
}

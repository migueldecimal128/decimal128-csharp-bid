// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// 128-bit divRem conformance (PrimitiveLayer.md D15), cross-checked against
// BigInteger. Divisors span < 2^64 (delegates to 128/64) and >= 2^64 (the
// normalized single-digit path), plus the x < y short-circuit.
public class U128DivRemTests
{
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);

    private static readonly long[] LIMBS = {
            0L, 1L, 2L, MAX, unchecked((long)0x8000_0000_0000_0000UL), 0x7FFF_FFFF_FFFF_FFFFL,
            0x0123_4567_89AB_CDEFL, unchecked((long)0xDEAD_BEEF_CAFE_BABEUL)
    };

    private static BigInteger bi(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    [Fact]
    public void divRem_128x64_matchesBigInteger()
    {
        long[] divisors = {1L, 2L, 3L, 7L, 0xFFFFL, 0xFFFF_FFFBL,
                0x1_0000_0007L, unchecked((long)0x8000_0000_0000_0001UL), MAX, (1L << 40)};
        foreach (long x1 in LIMBS)
        {
            foreach (long x0 in LIMBS)
            {
                BigInteger bx = bi(x0, x1);
                foreach (long y in divisors)
                {
                    var qr = BigInteger.DivRem(bx, u(y));
                    quot128Rem64 r = divRem_q128r64_128x64(x0, x1, y);
                    Check.Equal(qr.Quotient, bi(r.quotDw0, r.quotDw1), "quot " + bx + " / " + ((ulong)y).ToString());
                    Check.Equal(qr.Remainder, u(r.remDw0), "rem " + bx + " % " + ((ulong)y).ToString());
                }
            }
        }
    }

    [Fact]
    public void divRem_128x128_matchesBigInteger()
    {
        long[][] divisors = {
                new[] {1L, 0L}, new[] {7L, 0L}, new[] {MAX, 0L},                       // < 2^64
                new[] {0L, 1L}, new[] {1L, 1L}, new[] {MAX, MAX},                      // >= 2^64
                new[] {0x1L, unchecked((long)0x8000_0000_0000_0000UL)},                     // top bit set, s == 0
                new[] {0xCAFE_BABEL, 0x0000_0000_DEAD_BEEFL},             // mid-range >= 2^64
                new[] {3L, 5L},
        };
        foreach (long x1 in LIMBS)
        {
            foreach (long x0 in LIMBS)
            {
                BigInteger bx = bi(x0, x1);
                foreach (long[] y in divisors)
                {
                    BigInteger by = bi(y[0], y[1]);
                    var qr = BigInteger.DivRem(bx, by);
                    quot128Rem128 r = divRem_q128r128_128x128(x0, x1, y[0], y[1]);
                    Check.Equal(qr.Quotient, bi(r.quotDw0, r.quotDw1), "quot " + bx + " / " + by);
                    Check.Equal(qr.Remainder, bi(r.remDw0, r.remDw1), "rem " + bx + " % " + by);
                }
            }
        }
    }

    [Fact]
    public void divisionByZeroTraps()
    {
        expectTrap("divRem_q128r64_128x64", 1L, 2L, 0L);
        expectTrap("divRem_q128r128_128x128", 1L, 2L, 0L, 0L);
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.U256DivRem64;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift Tests/PrimitiveTests/TestDivRem64.swift. Each case checks
// the remainder is below the divisor and the round-trip invariant
// q * y0 + r == x (via mul_256_256x64 + add_256_256x64).
public class U256DivRem64Tests
{
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);

    // {name index implied}, fields: dw0, dw1, dw2, dw3, y0
    private static readonly long[][] CASES = {
            new[] {0L, 0L, 0L, 0L, 1L},                                   // y=1, x=0
            new[] {MAX, MAX, MAX, MAX, 1L},                               // y=1, x=max256
            new[] {1_000_000L, 0L, 0L, 0L, 1_000L},                       // exact
            new[] {1_000_007L, 0L, 0L, 0L, 1_000L},                       // remainder
            new[] {12345L, 0L, 0L, 0L, 12345L},                           // x==y
            new[] {99L, 0L, 0L, 0L, 100L},                                // x<y
            new[] {MAX, 0L, 0L, 0L, 3L},                                  // x==u64.max
            new[] {unchecked((long)0xFFFF_FFFF_FFFF_FFFEUL), 0L, 0L, 0L, 2L},               // pow2, even
            new[] {MAX, 0L, 0L, 0L, 2L},                                  // pow2, odd
            new[] {unchecked((long)0xDEAD_BEEF_CAFE_BABEUL), 0x1234_5678L, 0L, 0L, 256L},   // pow2 spanning
            new[] {MAX, MAX, MAX, MAX, 1L << 32},                         // pow2 2^32 full
            new[] {0L, 1L << 8, 0L, 0L, 1L << 63},                        // pow2 2^63
            new[] {10L, 0L, 0L, 0L, 3L},                                  // x16 y=3
            new[] {0L, 1L, 0L, 0L, 7L},                                   // x16 y=7, x=2^64
            new[] {0x6BC7_5E2D_6310_0000L, 0x5L, 0L, 0L, 10L},            // x16 y=10, x=10^20
            new[] {0L, 0L, 0L, 1L, 0xFFFFL},                              // x16 y=65535, x=2^192
            new[] {MAX, MAX, MAX, MAX, 9_999L},                           // x16 y=9999, max256
            new[] {0L, 1L, 0L, 0L, 100_003L},                             // x32 ~17 bits
            new[] {MAX, MAX, 0L, 0L, 0x7FFF_FFFFL},                       // x32 Mersenne
            new[] {0L, 0L, 0L, MAX, 0xFFFF_FFFFL},                        // x32 u32.max
            new[] {MAX, MAX, MAX, MAX, 0xDEAD_BEEFL},                     // x32, max256
            new[] {0L, 1L, 0L, 0L, 1L << 33},                             // knuth 2^33
            new[] {0x2345_6789_ABCD_EF01L, 0xABCD_EF01L, 0L, 0L, 0xF_FFFF_FFFBL}, // knuth 2^40-5
            new[] {MAX, MAX, MAX, MAX, MAX},                              // knuth u64.max
            new[] {MAX, MAX, MAX, MAX, MAX - 1L},                         // knuth u64.max-1
            new[] {MAX, MAX, MAX, MAX, unchecked((long)0x8AC7_2304_89E8_0000UL)},           // knuth 10^19
            new[] {0x4444_4444_4444_4444L, 0x3333_3333_3333_3333L,
                    0x2222_2222_2222_2222L, 0x1111_1111_1111_1111L, unchecked((long)0x9E37_79B9_7F4A_7C15UL)},
    };

    [Fact]
    public void testCase()
    {
        foreach (long[] c in CASES)
        {
            long x0 = c[0];
            long x1 = c[1];
            long x2 = c[2];
            long x3 = c[3];
            long y0 = c[4];

            quot256Rem64 qr = divRem_q256r64_256x64(x0, x1, x2, x3, y0);
            long r = qr.remDw0;

            Assert.True(((ulong)r).CompareTo((ulong)y0) < 0,
                    "remainder >= divisor for y=" + ((ulong)y0).ToString());

            // q * y0 + r == x
            U256 prod = mul_256_256x64(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3, y0);
            U256 reconstructed = add_256_256x64(prod.dw0, prod.dw1, prod.dw2, prod.dw3, r);
            Check.Equal(new U256(x0, x1, x2, x3), reconstructed, "round-trip failed for y=" + ((ulong)y0).ToString());
        }
    }

    private static readonly U256[] DIVIDENDS = {
            new U256(0L, 0L, 0L, 0L),
            new U256(12345L, 0L, 0L, 0L),
            new U256(MAX, 0L, 0L, 0L),
            new U256(0x0123_4567_89AB_CDEFL, 0xCAFEL, 0L, 0L),
            new U256(MAX, MAX, 0L, 0L),
            new U256(0x1111_2222_3333_4444L, 0x5555_6666_7777_8888L, 0xABCDL, 0L),
            new U256(MAX, MAX, MAX, 0L),
            new U256(MAX, MAX, MAX, MAX),
            new U256(0x0123_4567_89AB_CDEFL, unchecked((long)0x89AB_CDEF_0123_4567UL),
                    unchecked((long)0xFEDC_BA98_7654_3210UL), 0x0011_2233_4455_6677L),
            new U256(1L, 0L, 0L, 1L),
    };

    private static readonly long[] DIVISORS = {
            1L, 2L, 3L, 7L, 100L, 1024L,                 // tiny / power-of-two
            65521L, 0xFFFFL,                              // < 2^16 (prime, max16)
            0x1_0000L, 1_000_003L, 0xFFFF_FFFBL,         // 2^16 .. < 2^32
            (1L << 40),                                  // power-of-two > 2^32
            0x1_0000_0007L,                              // just over 2^32
            unchecked((long)0x8000_0000_0000_0001UL),                      // 64-bit, top bit set
            unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL),                      // 2^64 - 1
            7_237_005_577_332_262_213L,                  // a 63-bit prime
    };

    private static BigInteger bi(long dw0, long dw1, long dw2, long dw3)
    {
        return ((((u(dw3) << 192) | (u(dw2) << 128)) | (u(dw1) << 64)) | u(dw0));
    }

    [Fact]
    public void divRem_matchesBigInteger_acrossAllBranches()
    {
        foreach (U256 x in DIVIDENDS)
        {
            BigInteger bx = bi(x.dw0, x.dw1, x.dw2, x.dw3);
            foreach (long y in DIVISORS)
            {
                BigInteger by = u(y);
                var qr = BigInteger.DivRem(bx, by);
                quot256Rem64 r = divRem_q256r64_256x64(x.dw0, x.dw1, x.dw2, x.dw3, y);
                Check.Equal(qr.Quotient, bi(r.quotDw0, r.quotDw1, r.quotDw2, r.quotDw3), "quot " + bx + " / " + ((ulong)y).ToString());
                Check.Equal(qr.Remainder, u(r.remDw0), "rem " + bx + " % " + ((ulong)y).ToString());
            }
        }
    }

    [Fact]
    public void divisionByZeroTraps()
    {
        expectTrap("divRem_q256r64_256x64", 1L, 2L, 3L, 4L, 0L);
    }
}

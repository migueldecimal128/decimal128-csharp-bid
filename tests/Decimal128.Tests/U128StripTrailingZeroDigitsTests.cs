// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U128Strip;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift Tests/PrimitiveTests/TestU128StripTrailingZeroDigits.swift.
public class U128StripTrailingZeroDigitsTests
{
    private record TC(string name, string cStr, int maxToStrip,
                      string expectedStrippedStr, int expectedStripCount);

    private static string zeros(int n)
    {
        return string.Concat(Enumerable.Repeat("0", n));
    }

    private static readonly TC[] TCS = {
            new TC("one_noZeros", "1", 10, "1", 0),
            new TC("odd_noZeros", "12345", 10, "12345", 0),
            new TC("budgetZero_evenWithZeros", "1000", 0, "1000", 0),
            new TC("strip1", "10", 5, "1", 1),
            new TC("strip3", "123000", 5, "123", 3),
            new TC("budgetCapsBelowAvailable", "1000000", 2, "10000", 2),
            new TC("strip14_exact", "1" + zeros(14), 14, "1", 14),
            new TC("strip28_twoFullChunks", "7" + zeros(28), 30, "7", 28),
            new TC("remNonzero_tailStrips5", "12345" + zeros(5), 20, "12345", 5),
            new TC("budgetExactlyInsideChunk", "1" + zeros(20), 7, "1" + zeros(13), 7),
            new TC("above_u64_strip20", "1" + zeros(20), 25, "1", 20),
            new TC("near_u128_max_strip38", "1" + zeros(38), 38, "1", 38),
            new TC("above_u64_mixed", "987654321" + zeros(25), 30, "987654321", 25),
    };

    private static U128 u128(string s)
    {
        BigInteger v = BigInteger.Parse(s);
        return u128Of(lo64(v), lo64((v >> 64)));
    }

    [Fact]
    public void testCase()
    {
        foreach (TC tc in TCS)
        {
            U128 c = u128(tc.cStr);
            U128 expectedStripped = u128(tc.expectedStrippedStr);
            stripped128StripCount ss = strip_s128sc_128(c.dw0, c.dw1, tc.maxToStrip);
            Check.Equal(expectedStripped, u128Of(ss.strippedDw0, ss.strippedDw1), "stripped mismatch: " + tc.name);
            Check.Equal(tc.expectedStripCount, ss.stripCount, "stripCount mismatch: " + tc.name);
        }
    }

    private static readonly BigInteger MOD128 = (BigInteger.One << 128);
    private static readonly BigInteger TEN = new BigInteger(10);

    private static long lo(BigInteger v)
    {
        return lo64(v);
    }

    private static long hi(BigInteger v)
    {
        return lo64((v >> 64));
    }

    private static BigInteger bi(long dw0, long dw1)
    {
        return ((u(dw1) << 64) + u(dw0));
    }

    private static void check(BigInteger c, int maxToStrip)
    {
        // Reference: strip trailing zeros up to the cap.
        BigInteger v = c;
        int count = 0;
        while (count < maxToStrip && v.Sign != 0
                && mod(v, TEN).Sign == 0)
                {
            v = (v / TEN);
            count++;
        }
        stripped128StripCount r = strip_s128sc_128(lo(c), hi(c), maxToStrip);
        Check.Equal(v, bi(r.strippedDw0, r.strippedDw1), "stripped " + c + " max=" + maxToStrip);
        Check.Equal(count, r.stripCount, "count " + c + " max=" + maxToStrip);
    }

    [Fact]
    public void strip_acrossDigitsAndCaps()
    {
        long[] leaders = {1L, 7L, 123L, 99_999L, 1_000_000_007L};
        int[] zeros = {0, 1, 2, 5, 13, 20, 30, 36};
        int[] caps = {0, 1, 3, 8, 13, 20, 40};
        foreach (long d in leaders)
        {
            BigInteger basis = new BigInteger(d);
            foreach (int k in zeros)
            {
                BigInteger c = (basis * BigInteger.Pow(TEN, k));
                if (c.Sign == 0 || c.CompareTo(MOD128) >= 0)
                {
                    continue; // must be nonzero and fit 128 bits
                }
                foreach (int cap in caps)
                {
                    check(c, cap);
                }
            }
        }
    }

    [Fact]
    public void strip_maxMagnitudeNoTrailingZero()
    {
        // 2^128 - 1 ends in ...455 (no trailing zero): nothing stripped.
        BigInteger c = (MOD128 - BigInteger.One);
        check(c, 40);
    }
}

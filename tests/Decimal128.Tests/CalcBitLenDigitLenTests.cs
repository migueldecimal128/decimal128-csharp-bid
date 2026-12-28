// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift Tests/PrimitiveTests/TestCalcDigitLen.swift. Random tests
// use a fixed seed for reproducibility (the Swift original used the system
// RNG); randomized256 also exercises U256.from.
public class CalcBitLenDigitLenTests
{
    private static long lo(BigInteger v)
    {
        return lo64(v);
    }

    private static long limb(BigInteger v, int i)
    {
        return lo64((v >> 64 * i));
    }

    [Fact]
    public void testCases()
    {
        Assert.Equal(1, digitLen_int_128(1L, 0L));
        BigInteger p38 = BigInteger.Pow(new BigInteger(10), 38);
        BigInteger below = (p38 - BigInteger.One);
        Assert.Equal(38, digitLen_int_128(lo(below), limb(below, 1)));
        Assert.Equal(39, digitLen_int_128(lo(p38), limb(p38, 1)));
        Assert.Equal(39, digitLen_int_128(lo((p38 + BigInteger.One)), limb((p38 + BigInteger.One), 1)));
    }

    [Fact]
    public void boundarySweep128()
    {
        Assert.Equal(0, digitLen_int_128(0L, 0L));
        Assert.Equal(39, digitLen_int_128(-1L, -1L)); // u128 max

        BigInteger p = BigInteger.One;
        for (int k = 0; k <= 38; k++)
        {
            BigInteger pm1 = (p - BigInteger.One);
            BigInteger pp1 = (p + BigInteger.One);
            Check.Equal(k, digitLen_int_128(lo(pm1), limb(pm1, 1)), "10^" + k + " - 1");
            Check.Equal(k + 1, digitLen_int_128(lo(p), limb(p, 1)), "10^" + k);
            Check.Equal(k + 1, digitLen_int_128(lo(pp1), limb(pp1, 1)), "10^" + k + " + 1");
            p = (p * new BigInteger(10));
        }
    }

    [Fact]
    public void boundarySweep256()
    {
        Assert.Equal(0, digitLen_int_256(0L, 0L, 0L, 0L));
        Assert.Equal(78, digitLen_int_256(-1L, -1L, -1L, -1L)); // u256 max
        Assert.Equal(39, digitLen_int_256(0L, 0L, 1L, 0L));     // bitLen 129, max(_,39) clamp

        BigInteger p = BigInteger.One;
        for (int k = 0; k <= 77; k++)
        {
            BigInteger pm1 = (p - BigInteger.One);
            BigInteger pp1 = (p + BigInteger.One);
            Check.Equal(k, digitLen_int_256(limb(pm1, 0), limb(pm1, 1), limb(pm1, 2), limb(pm1, 3)), "10^" + k + " - 1");
            Check.Equal(k + 1, digitLen_int_256(limb(p, 0), limb(p, 1), limb(p, 2), limb(p, 3)), "10^" + k);
            Check.Equal(k + 1, digitLen_int_256(limb(pp1, 0), limb(pp1, 1), limb(pp1, 2), limb(pp1, 3)), "10^" + k + " + 1");
            p = (p * new BigInteger(10));
        }
    }

    [Fact]
    public void randomized128()
    {
        Random rng = new Random(0x1234_5678);
        for (int t = 0; t < 10_000; t++)
        {
            int bitLen = 1 + rng.Next(128);
            BigInteger full = ((u(nextLong(rng)) << 64) | u(nextLong(rng)));
            BigInteger x = (full >> (128 - bitLen));
            int expected = (x.Sign == 0) ? 0 : x.ToString().Length;
            Check.Equal(expected, digitLen_int_128(limb(x, 0), limb(x, 1)), "x=" + x);
        }
    }

    [Fact]
    public void randomized256()
    {
        Random rng = new Random(unchecked((int)0x9ABC_DEF0));
        for (int t = 0; t < 2_000; t++)
        {
            int digitLen = 1 + rng.Next(77);
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            s.Append((char) ('1' + rng.Next(9)));
            for (int d = 1; d < digitLen; d++)
            {
                s.Append((char) ('0' + rng.Next(10)));
            }
            U256 v = u256Of(s.ToString());
            Check.Equal(digitLen, digitLen_int_256(v.dw0, v.dw1, v.dw2, v.dw3), "s=" + s);
        }
    }

    private static int expectedDigitLen(BigInteger v)
    {
        if (v.Sign == 0)
        {
            return 0;
        }
        return v.ToString().Length;
    }

    [Fact]
    public void bitLen_and_digitLen_128()
    {
        long[] limbs = {0L, 1L, unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL), unchecked((long)0x8000_0000_0000_0000UL),
                0x0123_4567_89AB_CDEFL};
        foreach (long hi in limbs)
        {
            foreach (long lo in limbs)
            {
                BigInteger v = ((u(hi) << 64) | u(lo));
                Check.Equal((int)v.GetBitLength(), bitLen_int_128(lo, hi), "bitLen " + v);
                Check.Equal(expectedDigitLen(v), digitLen_int_128(lo, hi), "digitLen " + v);
            }
        }
    }

    [Fact]
    public void bitLen_and_digitLen_256()
    {
        long M = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);
        long[][] vals = {
                new[] {0L, 0L, 0L, 0L},
                new[] {1L, 0L, 0L, 0L},
                new[] {M, M, 0L, 0L},
                new[] {M, M, M, 0L},
                new[] {M, M, M, M},
                new[] {0x0123_4567_89AB_CDEFL, 0xCAFEL, 0xBEEFL, 0x42L},
                new[] {0L, 0L, 1L, 0L},
                new[] {0L, 0L, 0L, 1L},
        };
        foreach (long[] x in vals)
        {
            BigInteger v = ((((u(x[3]) << 192) | (u(x[2]) << 128)) | (u(x[1]) << 64)) | u(x[0]));
            Check.Equal((int)v.GetBitLength(), bitLen_int_256(x[0], x[1], x[2], x[3]), "bitLen " + v);
            Check.Equal(expectedDigitLen(v), digitLen_int_256(x[0], x[1], x[2], x[3]), "digitLen " + v);
        }
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// The shared power tables (PrimitiveLayer.md §4.5, D16/D53), checked through
// the dword read surface every port exposes (the storage layout is per port).
public class PrimitiveTablesTests
{
    [Fact]
    public void pow10_u128_entriesMatch()
    {
        // Region A: 10^0..10^38.
        for (int p = 0; p <= 38; p++)
        {
            BigInteger v = ((u(pow10_128_dw1(p)) << 64) | u(pow10_128_dw0(p)));
            Check.Equal(BigInteger.Pow(new BigInteger(10), p), v, "10^" + p);
        }
    }

    [Fact]
    public void pow10_256_entriesMatch()
    {
        // Region B: 10^39..10^77, indexed by i = p - 39.
        for (int p = 39; p <= 77; p++)
        {
            int i = p - 39;
            BigInteger v = ((((u(pow10_256_dw3(i)) << 192) | (u(pow10_256_dw2(i)) << 128)) | (u(pow10_256_dw1(i)) << 64)) | u(pow10_256_dw0(i)));
            Check.Equal(BigInteger.Pow(new BigInteger(10), p), v, "10^" + p);
        }
    }

    [Fact]
    public void pow5_64_entriesMatch()
    {
        // 5^0..5^13.
        for (int p = 0; p <= 13; p++)
        {
            Check.Equal(BigInteger.Pow(new BigInteger(5), p), u(pow5_64(p)), "5^" + p);
        }
    }

    [Fact]
    public void recip5_64_entriesMatch()
    {
        // m = ceil(2^(64+s) / 5^k), normalized to [2^63, 2^64), and the quotient it gives
        // for c < 2^64: c / 10^k = ((c >> k) * m) >> 64 >> s, k in [1, 19].
        var rng = new Random(5);
        for (int k = 1; k <= 19; k++)
        {
            BigInteger m = recip5_64_m(k);
            int s = recip5_64_s(k);
            BigInteger p5 = BigInteger.Pow(5, k), p10 = BigInteger.Pow(10, k);
            Check.Equal(((BigInteger.One << (64 + s)) + p5 - 1) / p5, m, "recip5_64_m(" + k + ")");
            Assert.True(m >> 63 == 1, "recip5_64_m(" + k + ") normalized");
            var cs = new List<ulong> { ulong.MaxValue, 0, 1 };
            for (BigInteger t = p10; t <= ulong.MaxValue; t *= 10)
            {
                cs.Add((ulong)(t - 1));
                cs.Add((ulong)t);
                cs.Add((ulong)(t + p10 / 2));
            }
            for (int i = 0; i < 20000; i++)
            {
                cs.Add((ulong)nextLong(rng) >> rng.Next(64));
            }
            foreach (ulong c in cs)
            {
                BigInteger got = ((((BigInteger)(c >> k)) * m) >> 64) >> s;
                if (got != c / p10)
                {
                    Assert.Fail($"k={k} c={c}: {got}, want {c / p10}");
                }
            }
        }
    }
}

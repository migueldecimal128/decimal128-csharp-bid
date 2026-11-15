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
    public void pow10_320_entriesMatch()
    {
        // Region C (D48): 10^78..10^96, indexed by i = p - 78.
        for (int p = 78; p <= 96; p++)
        {
            int i = p - 78;
            BigInteger v = (((((u(pow10_320_dw4(i)) << 256) | (u(pow10_320_dw3(i)) << 192)) | (u(pow10_320_dw2(i)) << 128)) | (u(pow10_320_dw1(i)) << 64)) | u(pow10_320_dw0(i)));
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
}

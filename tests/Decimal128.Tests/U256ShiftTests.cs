// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U256;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

public class U256ShiftTests
{
    private static readonly BigInteger MOD256 = (BigInteger.One << 256);
    private static readonly long MAX = unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL);

    private static readonly U256[] S = {
            new U256(0L, 0L, 0L, 0L),
            new U256(1L, 0L, 0L, 0L),
            new U256(MAX, MAX, MAX, MAX),
            new U256(0x0123_4567_89AB_CDEFL, unchecked((long)0x89AB_CDEF_0123_4567UL), unchecked((long)0xDEAD_BEEF_CAFE_BABEUL), 0x42L),
            new U256(MAX, 0L, MAX, 0L),
    };

    private static BigInteger bi(U256 v)
    {
        return ((((u(v.dw3) << 192) | (u(v.dw2) << 128)) | (u(v.dw1) << 64)) | u(v.dw0));
    }

    [Fact]
    public void shr_acrossAllBoundaries()
    {
        int[] counts = {0, 1, 7, 63, 64, 65, 127, 128, 129, 191, 200, 255};
        foreach (U256 x in S)
        {
            BigInteger bx = bi(x);
            foreach (int n in counts)
            {
                Check.Equal((bx >> n), bi(shr_256_256(x.dw0, x.dw1, x.dw2, x.dw3, n)), "shr " + n);
            }
        }
    }

    [Fact]
    public void shl1_and_shr1()
    {
        foreach (U256 x in S)
        {
            BigInteger bx = bi(x);
            Assert.Equal(mod((bx << 1), MOD256), bi(shl1_256_256(x.dw0, x.dw1, x.dw2, x.dw3)));
            Assert.Equal((bx >> 1), bi(shr1_256_256(x.dw0, x.dw1, x.dw2, x.dw3)));
        }
    }
}

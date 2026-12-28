// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// U128 vocabulary conformance (PrimitiveLayer.md Section 5), cross-checked
// against BigInteger as the unsigned 128-bit oracle. Operand pairs span the
// sign boundary and the carry/borrow boundary, where the synthesized
// 128-bit arithmetic diverges from naive signed `long` work.
public class U128ArithTests
{
    private static readonly BigInteger MOD128 = (BigInteger.One << 128);

    // Representative limbs: zero, one, max, top-bit set, and arbitrary.
    private static readonly long[] LIMBS = {
            0L, 1L, 2L, unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL), unchecked((long)0x8000_0000_0000_0000UL),
            0x7FFF_FFFF_FFFF_FFFFL, 0x0123_4567_89AB_CDEFL, unchecked((long)0xDEAD_BEEF_CAFE_BABEUL)
    };

    private static BigInteger val(long dw0, long dw1)
    {
        return ((u(dw1) << 64) | u(dw0));
    }

    private static BigInteger val(U128 v)
    {
        return val(v.dw0, v.dw1);
    }

    private static U128[] sampleValues()
    {
        U128[] res = new U128[LIMBS.Length * LIMBS.Length];
        int k = 0;
        foreach (long hi in LIMBS)
        {
            foreach (long lo in LIMBS)
            {
                res[k++] = u128Of(lo, hi);
            }
        }
        return res;
    }

    [Fact]
    public void add_sub_mul_wrapMod2pow128()
    {
        foreach (U128 x in sampleValues())
        {
            foreach (U128 y in sampleValues())
            {
                BigInteger bx = val(x);
                BigInteger by = val(y);

                Check.Equal(mod((bx + by), MOD128), val(add_128_128x128(x.dw0, x.dw1, y.dw0, y.dw1)), "add");
                Check.Equal(mod((bx - by), MOD128), val(sub_128_128x128(x.dw0, x.dw1, y.dw0, y.dw1)), "sub");
                Check.Equal(mod((bx * by), MOD128), val(mul_128_128x128(x.dw0, x.dw1, y.dw0, y.dw1)), "mul");
            }
        }
    }

    [Fact]
    public void bitwise_perLimb()
    {
        foreach (U128 x in sampleValues())
        {
            foreach (U128 y in sampleValues())
            {
                BigInteger bx = val(x);
                BigInteger by = val(y);
                Check.Equal((bx & by), val(and_128_128x128(x.dw0, x.dw1, y.dw0, y.dw1)), "and");
                Check.Equal((bx | by), val(or_128_128x128(x.dw0, x.dw1, y.dw0, y.dw1)), "or");
            }
            Check.Equal(((MOD128 - BigInteger.One) ^ val(x)), val(not_128_128(x.dw0, x.dw1)), "not");
        }
    }

    [Fact]
    public void shifts_acrossAllBoundaries()
    {
        int[] counts = {0, 1, 7, 31, 63, 64, 65, 100, 127};
        foreach (U128 x in sampleValues())
        {
            BigInteger bx = val(x);
            foreach (int n in counts)
            {
                Check.Equal(mod((bx << n), MOD128), val(shl_128_128(x.dw0, x.dw1, n)), "shl by " + n);
                Check.Equal((bx >> n), val(shr_128_128(x.dw0, x.dw1, n)), "shr by " + n);
            }
        }
    }

    [Fact]
    public void cmp_isUnsignedMinusOneZeroPlusOne()
    {
        foreach (U128 x in sampleValues())
        {
            foreach (U128 y in sampleValues())
            {
                int expected = val(x).CompareTo(val(y)); // -1/0/1
                Check.Equal(expected, cmp_int_128x128(x.dw0, x.dw1, y.dw0, y.dw1), "cmp " + x + " " + y);
            }
        }
        // Spot-check the sign boundary explicitly: 2^64 vs 1.
        Assert.Equal(1, cmp_int_128x128(0L, 1L, 1L, 0L));
        Assert.Equal(-1, cmp_int_128x128(1L, 0L, 0L, 1L));
    }

    [Fact]
    public void isZero_fromLoHi()
    {
        Assert.True(isZero_bool_128(0L, 0L));
        Assert.False(isZero_bool_128(1L, 0L));
        Assert.False(isZero_bool_128(0L, 1L));
        U128 v = fromLoHi_128_64x64(0xAAAAL, 0xBBBBL);
        Assert.Equal(0xAAAAL, v.dw0);
        Assert.Equal(0xBBBBL, v.dw1);
    }

    [Fact]
    public void mul64x64_isExactFullWidth()
    {
        foreach (long a in LIMBS)
        {
            foreach (long b in LIMBS)
            {
                Check.Equal((u(a) * u(b)), val(mul_128_64x64(a, b)), "mul_128_64x64");
            }
        }
    }

    [Fact]
    public void subAbs_absoluteDifferenceAndSwapFlag()
    {
        foreach (U128 x in sampleValues())
        {
            foreach (U128 y in sampleValues())
            {
                BigInteger bx = val(x);
                BigInteger by = val(y);
                diff128Swap d = subAbs_d128swap_128x128(x.dw0, x.dw1, y.dw0, y.dw1);
                Check.Equal(BigInteger.Abs((bx - by)), val(d.diffDw0, d.diffDw1), "|x-y|");
                Check.Equal(by.CompareTo(bx) > 0, d.swap, "swap == (y > x)");
            }
        }
    }
}

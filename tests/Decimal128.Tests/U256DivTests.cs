// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// u256DivRem128: 256-bit dividend by a 128-bit divisor. Each case checks the
// remainder is below the divisor and the round-trip q * y + r == x. The table
// spans y within 64 bits, x and y both within 128 bits, the Knuth D path
// (y > 2^64, x > 2^128) with messy bit patterns, exact cases, and the
// bitLenDelta = 1 boundary.
public class U256DivTests
{
    private record TC(string name, U256 x, U128 y);

    private static readonly TC[] CASES = {
            new TC("y in 64 bits, small", new U256(unchecked((long)0xdeadbeefcafebabeUL), 0x12345678L, 0x0L, 0x0L), u128Of(0xf4243L, 0x0L)),
            new TC("y=1 (identity)", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(0x1L, 0x0L)),
            new TC("y=UInt64.max, x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(unchecked((long)0xffffffffffffffffUL), 0x0L)),
            new TC("x<y, both 128-bit", new U256(0x23456789abcdef01L, 0x1L, 0x0L, 0x0L), u128Of(0x0L, 0x2L)),
            new TC("x=y, both 128-bit", new U256(0x123456789abcdef0L, unchecked((long)0xdeadbeefcafebabeUL), 0x0L, 0x0L), u128Of(0x123456789abcdef0L, unchecked((long)0xdeadbeefcafebabeUL))),
            new TC("x>y, both 128-bit, exact", new U256(0x0L, 0x5L, 0x0L, 0x0L), u128Of(0x0L, 0x1L)),
            new TC("x>y, both 128-bit, with remainder", new U256(0x7L, 0x100L, 0x0L, 0x0L), u128Of(0x0L, 0x1L)),
            new TC("x=2^128-1, y=2^65", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), 0x0L, 0x0L), u128Of(0x0L, 0x2L)),
            new TC("x=2^128-1, y=2^128-1", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), 0x0L, 0x0L), u128Of(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL))),
            new TC("knuth y=2^65, x=2^200", new U256(0x0L, 0x0L, 0x100L, 0x0L), u128Of(0x0L, 0x2L)),
            new TC("knuth y=2^65+1, x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(0x1L, 0x2L)),
            new TC("knuth y=2^96-1, x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(unchecked((long)0xffffffffffffffffUL), 0xffffffffL)),
            new TC("knuth y=2^96, x=max256 (boundary n=3 vs n=4)", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(0x0L, 0x100000000L)),
            new TC("knuth y=2^96+1, x=max256 (just over n=4 boundary)", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(0x1L, 0x100000000L)),
            new TC("knuth y=2^127 (top bit only), x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(0x0L, unchecked((long)0x8000000000000000UL))),
            new TC("knuth y=UInt128.max, x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL))),
            new TC("knuth y=UInt128.max-1, x=max256", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL)), u128Of(unchecked((long)0xfffffffffffffffeUL), unchecked((long)0xffffffffffffffffUL))),
            new TC("knuth messy n=3", new U256(0xfedcba987654321L, unchecked((long)0xfedcba9876543210UL), 0x123456789abcdef0L, unchecked((long)0xdeadbeefcafebabeUL)), u128Of(unchecked((long)0x9e3779b97f4a7c15UL), 0x100000001L)),
            new TC("knuth messy n=4", new U256(0x6666777788889999L, 0x2222333344445555L, unchecked((long)0xeeeeffff00001111UL), unchecked((long)0xaaaabbbbccccddddUL)), u128Of(unchecked((long)0x9e3779b97f4a7c15UL), unchecked((long)0xdeadbeefcafebabeUL))),
            new TC("knuth y=2^96+3, x=y*7", new U256(0x15L, 0x0L, 0x7L, 0x0L), u128Of(0x3L, 0x100000000L)),
            new TC("knuth y=10^20, x=y*10", new U256(0x35c9adc5dea00000L, 0x36L, 0x0L, 0x0L), u128Of(0x6bc75e2d63100000L, 0x5L)),
            new TC("knuth y=10^25, x=y*7 (exact)", new U256(unchecked((long)0x9a8c08fa06000000UL), 0x39e713L, 0x0L, 0x0L), u128Of(0x161401484a000000L, 0x84595L)),
            new TC("knuth bitLenDelta=1, n=3", new U256(unchecked((long)0xffffffffffffffffUL), unchecked((long)0xffffffffffffffffUL), 0x1L, 0x0L), u128Of(unchecked((long)0x8000000000000000UL), 0x100000000L)),
            new TC("knuth bitLenDelta=1, n=4", new U256(0x0L, 0x0L, 0x0L, unchecked((long)0xffffffffffffffffUL)), u128Of(0x0L, unchecked((long)0x8000000000000000UL))),
    };

    private static bool below(U128 r, U128 y)
    {
        return ((ulong)r.dw1).CompareTo((ulong)y.dw1) < 0
                || (r.dw1 == y.dw1 && ((ulong)r.dw0).CompareTo((ulong)y.dw0) < 0);
    }

    private static void check(U256 x, U128 y, string label)
    {
        quot256Rem128 qr = u256DivRem128(x, y);
        U128 r = u128Of(qr.remDw0, qr.remDw1);
        // Remainder strictly less than divisor.
        Assert.True(below(r, y), "remainder >= divisor for " + label);
        // Round-trip invariant: q * y + r == x.
        U256 product = mul_256_256x128(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3, y.dw0, y.dw1);
        U256 reconstructed = add_256_256x128(product.dw0, product.dw1, product.dw2, product.dw3, r.dw0, r.dw1);
        Check.Equal(x, reconstructed, "round-trip failed for " + label);
    }

    [Fact]
    public void testCase()
    {
        foreach (TC tc in CASES)
        {
            check(tc.x, tc.y, tc.name);
        }
    }

    [Fact]
    public void divRem128_randomized()
    {
        Random rng = new Random();
        for (int i = 0; i < 2_000; i++)
        {
            U256 x = new U256(nextLong(rng), nextLong(rng), nextLong(rng), nextLong(rng));
            // Random y in (1, U128.max]; force at least 2.
            U128 y = u128Of(nextLong(rng), nextLong(rng));
            if (y.dw1 == 0 && ((ulong)y.dw0).CompareTo((ulong)2) < 0)
            {
                y = u128Of(2L, 0L);
            }
            check(x, y, "random x=" + x + " y=" + y);
        }
    }
}

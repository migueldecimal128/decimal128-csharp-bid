// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The U128 core vocabulary (PrimitiveLayer.md Section 5, D5): the uniformly named
// operations through which core code expresses all 128-bit arithmetic. The limb forms
// (xDw0, xDw1, ... -- operand-major, ascending per D23) are the uniform-API
// implementations. Arithmetic is wrapping (bit-bucket semantics), matching the native
// &+ / &- / &* expressions these calls replace in core.
//
// In C#: the bodies use the native UInt128 operators.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.U128;

namespace Decimal128.Internal;

internal static class U128Arith
{
    internal static U128 add_128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return new U128(x + y);
    }

    internal static U128 sub_128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return new U128(x - y);
    }

    internal static U128 mul_128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return new U128(x * y);
    }

    internal static U128 shl_128_128(long xDw0, long xDw1, int n)
    {
        Verify.verify("", n >= 0 && n < 128);
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        return new U128(x << n);
    }

    internal static U128 shr_128_128(long xDw0, long xDw1, int n)
    {
        Verify.verify("", n >= 0 && n < 128);
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        return new U128(x >> n);
    }

    internal static U128 and_128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return new U128(x & y);
    }

    internal static U128 or_128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return new U128(x | y);
    }

    internal static U128 not_128_128(long xDw0, long xDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        return new U128(~x);
    }

    // -1/0/+1 unsigned 128-bit compare: high limb first, the low limb to break a
    // tie.
    internal static int cmp_int_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return x.CompareTo(y);
    }

    internal static bool isZero_bool_128(long xDw0, long xDw1)
    {
        return (xDw0 | xDw1) == 0;
    }

    // Composes a U128 from its low and high dwords (signed dwords, read as
    // unsigned).
    internal static U128 fromLoHi_128_64x64(long dw0, long dw1)
    {
        return new U128(((UInt128)(ulong)dw1 << 64) | (ulong)dw0);
    }

    // Full-width 64*64->128 product (PrimitiveLayer.md Section 4.2).
    internal static U128 mul_128_64x64(long x, long y)
    {
        return new U128((UInt128)(ulong)x * (ulong)y);
    }

    internal static U128 shlU128(U128 x, int n)
    {
        return new U128(x.Value << n);
    }

    internal static U128 shrU128(U128 x, int n)
    {
        return new U128(x.Value >> n);
    }

    internal static U128 orU128(U128 a, U128 b)
    {
        return new U128(a.Value | b.Value);
    }

    internal static (U128, ulong) sub128Borrow(U128 x, U128 y)
    {
        UInt128 diff = x.Value - y.Value;
        ulong borrow = y.Value > x.Value ? 1UL : 0UL;
        return (new U128(diff), borrow);
    }
}

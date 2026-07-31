// The 128-bit divRem family (PrimitiveLayer.md §4.2).
// In C# we use native UInt128 division and remainder operations.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class U128DivRem
{
    // divRem_q128r64_128x64 returns (x / y, x % y) for a 64-bit divisor; y nonzero.
    public static quot128Rem64 divRem_q128r64_128x64(long xDw0, long xDw1, long y)
    {
        Verify.demand("division by zero", y != 0);
        UInt128 x = U128.fromLoHi_128_64x64(xDw0, xDw1).Value;
        ulong d = (ulong)y;
        (UInt128 q, UInt128 r) = UInt128.DivRem(x, (UInt128)d);
        return new quot128Rem64((long)(ulong)q, (long)(ulong)(q >> 64), (long)(ulong)r);
    }

    // divRem_q128r128_128x128 returns (x / y, x % y); y nonzero.
    public static quot128Rem128 divRem_q128r128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128.fromLoHi_128_64x64(yDw0, yDw1).Value;
        Verify.demand("division by zero", y != 0);
        (UInt128 q, UInt128 r) = UInt128.DivRem(x, y);
        return new quot128Rem128((long)(ulong)q, (long)(ulong)(q >> 64), (long)(ulong)r, (long)(ulong)(r >> 64));
    }
}

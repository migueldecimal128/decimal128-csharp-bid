// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// U256 -- a pure 256-bit arithmetic magnitude (PrimitiveLayer.md Section 4.2): four
// signed long dwords, dw0 least significant (D23/D28). The field list (names, types,
// order) is the uniform cross-platform surface.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal readonly struct U256 : IEquatable<U256>, IComparable<U256>
{
    internal readonly long dw0;
    internal readonly long dw1;
    internal readonly long dw2;
    internal readonly long dw3;

    internal U256(long dw0, long dw1, long dw2, long dw3)
    {
        this.dw0 = dw0;
        this.dw1 = dw1;
        this.dw2 = dw2;
        this.dw3 = dw3;
    }

    internal static U256 @new(long dw0, long dw1, long dw2, long dw3)
    {
        return new U256(dw0, dw1, dw2, dw3);
    }

    // UInt128 half view (reconstructed from limbs)
    internal UInt128 lo
    {
        get => U128Arith.fromLoHi_128_64x64(dw0, dw1).Value;
    }

    internal UInt128 hi
    {
        get => U128Arith.fromLoHi_128_64x64(dw2, dw3).Value;
    }

    internal static U256 from_hi_lo(UInt128 hi, UInt128 lo)
    {
        return new U256((long)(ulong)lo, (long)(ulong)(lo >> 64), (long)(ulong)hi, (long)(ulong)(hi >> 64));
    }

    internal static U256 from_lo(UInt128 lo)
    {
        return new U256((long)(ulong)lo, (long)(ulong)(lo >> 64), 0, 0);
    }

    internal static U256 zero()
    {
        return new U256(0, 0, 0, 0);
    }

    internal static U256 one()
    {
        return from_lo(1);
    }

    public bool Equals(U256 other)
    {
        return dw0 == other.dw0 && dw1 == other.dw1 && dw2 == other.dw2 && dw3 == other.dw3;
    }

    public override bool Equals(object? obj)
    {
        return obj is U256 other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(dw0, dw1, dw2, dw3);
    }

    public int CompareTo(U256 other)
    {
        int cmpHi = hi.CompareTo(other.hi);
        if (cmpHi != 0)
        {
            return cmpHi;
        }
        return lo.CompareTo(other.lo);
    }

    public static bool operator ==(U256 left, U256 right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(U256 left, U256 right)
    {
        return !left.Equals(right);
    }

    // Primitive-interior sugar (Section 3.4); internal -- core uses bitLen_int_256.
    internal int bitLen()
    {
        return CalcBitLenDigitLen.bitLen_int_256(dw0, dw1, dw2, dw3);
    }

    // Primitive-interior sugar (Section 3.4); internal -- core uses digitLen_int_256.
    internal int digitLen()
    {
        return CalcBitLenDigitLen.digitLen_int_256(dw0, dw1, dw2, dw3);
    }

    // Returns `x` shifted left by exactly 1 bit.
    internal static U256 shl1_256_256(long xDw0, long xDw1, long xDw2, long xDw3)
    {
        UInt128 lo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 hi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 newHi = (hi << 1) | (lo >> 127);
        UInt128 newLo = lo << 1;
        return U256.from_hi_lo(newHi, newLo);
    }

    // Returns `x` shifted right by exactly 1 bit.
    // The bottom bit of `hi` flows into the top bit of the new `lo`.
    internal static U256 shr1_256_256(long xDw0, long xDw1, long xDw2, long xDw3)
    {
        UInt128 lo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 hi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 newLo = (lo >> 1) | (hi << 127);
        UInt128 newHi = hi >> 1;
        return U256.from_hi_lo(newHi, newLo);
    }

    // Returns `x` shifted right by `n` bits; `n` in `0..<256`.
    internal static U256 shr_256_256(long xDw0, long xDw1, long xDw2, long xDw3, long n)
    {
        Verify.verify("", n >= 0 && n < 256);
        UInt128 lo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 hi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        if (n == 0)
        {
            return U256.from_hi_lo(hi, lo);
        }
        if (n < 128)
        {
            UInt128 newLo = (lo >> (int)n) | (hi << (128 - (int)n));
            UInt128 newHi = hi >> (int)n;
            return U256.from_hi_lo(newHi, newLo);
        }
        // 128 <= n < 256
        return U256.from_hi_lo(0, hi >> ((int)n - 128));
    }

    internal static U256 shr_256_256_typed(U256 x, long n)
    {
        return U256.shr_256_256(x.dw0, x.dw1, x.dw2, x.dw3, n);
    }
}

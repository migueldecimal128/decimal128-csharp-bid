// U192 and U320, written as D48's integer types (nothing in the library outside the U320
// helpers uses them now; U320Tests keeps them checked): U192 holds a 48-digit coefficient
// as a value (< 10^48 < 2^160, three limbs); U320 holds a 96-digit value (< 10^96 <
// 2^320, five limbs). Both mirror U256: signed long limb fields in ascending order (D23),
// with the arithmetic on unsigned 64-bit limbs.
//
// In C#: readonly structs passed and returned by value; U320.swift's functions are
// static methods on U320, as U256's shifts are on U256. Swift's tuple-returning
// limbsDown_320 / limbsUp_320 are spelled as limbAt (one switch per output limb); the
// shifts use the double-shift trick (v >> s | (w << 1) << (63 - s)), which needs no
// s == 0 special case.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal readonly struct U192 : IEquatable<U192>
{
    public readonly long dw0;
    public readonly long dw1;
    public readonly long dw2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U192(long dw0, long dw1, long dw2)
    {
        this.dw0 = dw0;
        this.dw1 = dw1;
        this.dw2 = dw2;
    }

    // The one-limb U192 (Swift U192(dw0:)).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U192(long dw0) : this(dw0, 0L, 0L)
    {
    }

    public static U192 zero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new U192(0L);
    }

    public bool isZero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (dw0 | dw1 | dw2) == 0L;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(U192 other)
    {
        return (dw0 == other.dw0) && (dw1 == other.dw1) && (dw2 == other.dw2);
    }

    public override bool Equals(object? obj)
    {
        return (obj is U192 other) && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(dw0, dw1, dw2);
    }

    public static bool operator ==(U192 left, U192 right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(U192 left, U192 right)
    {
        return !left.Equals(right);
    }

    public override string ToString()
    {
        return "U192(0x" + dw2.ToString("X16") + "_" + dw1.ToString("X16") + "_" + dw0.ToString("X16") + ")";
    }
}

internal readonly struct U320 : IEquatable<U320>
{
    public readonly long dw0;
    public readonly long dw1;
    public readonly long dw2;
    public readonly long dw3;
    public readonly long dw4;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U320(long dw0, long dw1, long dw2, long dw3, long dw4)
    {
        this.dw0 = dw0;
        this.dw1 = dw1;
        this.dw2 = dw2;
        this.dw3 = dw3;
        this.dw4 = dw4;
    }

    // The one-limb U320 (Swift U320(dw0:)).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U320(long dw0) : this(dw0, 0L, 0L, 0L, 0L)
    {
    }

    // Widen a U192 (zero-extended).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U320(U192 x) : this(x.dw0, x.dw1, x.dw2, 0L, 0L)
    {
    }

    public static U320 zero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new U320(0L);
    }

    public bool isZero
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (dw0 | dw1 | dw2 | dw3 | dw4) == 0L;
    }

    // Narrow to a U192; the value must fit (dw3 == dw4 == 0).
    public U192 u192
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            verify("U320 does not fit 192 bits", (dw3 | dw4) == 0L);
            return new U192(dw0, dw1, dw2);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(U320 other)
    {
        return (dw0 == other.dw0) && (dw1 == other.dw1) && (dw2 == other.dw2) && (dw3 == other.dw3) && (dw4 == other.dw4);
    }

    public override bool Equals(object? obj)
    {
        return (obj is U320 other) && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(dw0, dw1, dw2, dw3, dw4);
    }

    public static bool operator ==(U320 left, U320 right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(U320 left, U320 right)
    {
        return !left.Equals(right);
    }

    public override string ToString()
    {
        return "U320(0x" + dw4.ToString("X16") + "_" + dw3.ToString("X16") + "_" + dw2.ToString("X16") + "_" + dw1.ToString("X16") + "_" + dw0.ToString("X16") + ")";
    }

    // ----- Compare, bit length -----

    // -1, 0 or 1 as x <, ==, > y (unsigned).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int cmp_int_320x320(U320 x, U320 y)
    {
        if (x.dw4 != y.dw4) { return ((ulong)x.dw4 < (ulong)y.dw4) ? -1 : 1; }
        if (x.dw3 != y.dw3) { return ((ulong)x.dw3 < (ulong)y.dw3) ? -1 : 1; }
        if (x.dw2 != y.dw2) { return ((ulong)x.dw2 < (ulong)y.dw2) ? -1 : 1; }
        if (x.dw1 != y.dw1) { return ((ulong)x.dw1 < (ulong)y.dw1) ? -1 : 1; }
        if (x.dw0 != y.dw0) { return ((ulong)x.dw0 < (ulong)y.dw0) ? -1 : 1; }
        return 0;
    }

    // Number of significant bits; 0 for x == 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int bitLen_int_320(U320 x)
    {
        if (x.dw4 != 0L) { return 320 - BitOperations.LeadingZeroCount((ulong)x.dw4); }
        if (x.dw3 != 0L) { return 256 - BitOperations.LeadingZeroCount((ulong)x.dw3); }
        if (x.dw2 != 0L) { return 192 - BitOperations.LeadingZeroCount((ulong)x.dw2); }
        if (x.dw1 != 0L) { return 128 - BitOperations.LeadingZeroCount((ulong)x.dw1); }
        return 64 - BitOperations.LeadingZeroCount((ulong)x.dw0);
    }

    // Limb length: 0 for x == 0, else 1 + the index of the top nonzero limb.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int limbLen_320(U320 x)
    {
        if (x.dw4 != 0L) { return 5; }
        if (x.dw3 != 0L) { return 4; }
        if (x.dw2 != 0L) { return 3; }
        if (x.dw1 != 0L) { return 2; }
        return (x.dw0 != 0L) ? 1 : 0;
    }

    // ----- Shifts -----

    // The five limbs of x moved down by q whole limbs (zero-filled).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (ulong, ulong, ulong, ulong, ulong) limbsDown_320(U320 x, int q)
    {
        ulong x0 = (ulong)x.dw0, x1 = (ulong)x.dw1, x2 = (ulong)x.dw2;
        ulong x3 = (ulong)x.dw3, x4 = (ulong)x.dw4;
        if (q == 0)
        {
            return (x0, x1, x2, x3, x4);
        }
        else if (q == 1)
        {
            return (x1, x2, x3, x4, 0);
        }
        else if (q == 2)
        {
            return (x2, x3, x4, 0, 0);
        }
        else if (q == 3)
        {
            return (x3, x4, 0, 0, 0);
        }
        else
        {
            return (x4, 0, 0, 0, 0);
        }
    }

    // The five limbs of x moved up by q whole limbs (zero-filled).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (ulong, ulong, ulong, ulong, ulong) limbsUp_320(U320 x, int q)
    {
        ulong x0 = (ulong)x.dw0, x1 = (ulong)x.dw1, x2 = (ulong)x.dw2;
        ulong x3 = (ulong)x.dw3, x4 = (ulong)x.dw4;
        if (q == 0)
        {
            return (x0, x1, x2, x3, x4);
        }
        else if (q == 1)
        {
            return (0, x0, x1, x2, x3);
        }
        else if (q == 2)
        {
            return (0, 0, x0, x1, x2);
        }
        else if (q == 3)
        {
            return (0, 0, 0, x0, x1);
        }
        else
        {
            return (0, 0, 0, 0, x0);
        }
    }

    // x << n, 0 <= n < 320; bits shifted past 2^320 must be zero.
    public static U320 shl_320_320(U320 x, int n)
    {
        verify("", (n >= 0) && (n < 320));
        verify("shl_320_320 overflow", (n == 0) || (bitLen_int_320(x) + n <= 320));
        var (a0, a1, a2, a3, a4) = limbsUp_320(x, n >> 6);
        int s = n & 63;
        int t = 63 - s;
        return new U320(
            (long)(a0 << s),
            (long)((a1 << s) | ((a0 >> 1) >> t)),
            (long)((a2 << s) | ((a1 >> 1) >> t)),
            (long)((a3 << s) | ((a2 >> 1) >> t)),
            (long)((a4 << s) | ((a3 >> 1) >> t)));
    }

    // x >> n, 0 <= n < 320.
    public static U320 shr_320_320(U320 x, int n)
    {
        verify("", (n >= 0) && (n < 320));
        var (a0, a1, a2, a3, a4) = limbsDown_320(x, n >> 6);
        int s = n & 63;
        int t = 63 - s;
        return new U320(
            (long)((a0 >> s) | ((a1 << 1) << t)),
            (long)((a1 >> s) | ((a2 << 1) << t)),
            (long)((a2 >> s) | ((a3 << 1) << t)),
            (long)((a3 >> s) | ((a4 << 1) << t)),
            (long)(a4 >> s));
    }

    // The low-n-bits mask for limb i (bits 64i .. 64i+63): all ones, partial or
    // none, branch-free.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong lowMaskLimb(int n, int i)
    {
        int m = n - 64 * i;                 // bits of this limb below n
        if (m >= 64) { return ulong.MaxValue; }
        if (m <= 0) { return 0UL; }
        return (1UL << m) - 1UL;
    }

    // True iff any of the low n bits (0 <= n <= 320) of x are set.
    public static bool lowBitsNonZero_320(U320 x, int n)
    {
        verify("", (n >= 0) && (n <= 320));
        return (((ulong)x.dw0 & lowMaskLimb(n, 0)) | ((ulong)x.dw1 & lowMaskLimb(n, 1))
              | ((ulong)x.dw2 & lowMaskLimb(n, 2)) | ((ulong)x.dw3 & lowMaskLimb(n, 3))
              | ((ulong)x.dw4 & lowMaskLimb(n, 4))) != 0UL;
    }

    // ----- Add / sub -----

    // x + y, trapping on 320-bit overflow.
    public static U320 add_320_320x320(U320 x, U320 y)
    {
        ulong x0 = (ulong)x.dw0, x1 = (ulong)x.dw1, x2 = (ulong)x.dw2, x3 = (ulong)x.dw3, x4 = (ulong)x.dw4;
        ulong r0 = x0 + (ulong)y.dw0;
        ulong c = (r0 < x0) ? 1UL : 0UL;
        ulong s1 = x1 + (ulong)y.dw1;
        ulong r1 = s1 + c;
        c = ((s1 < x1) ? 1UL : 0UL) | ((r1 < s1) ? 1UL : 0UL);
        ulong s2 = x2 + (ulong)y.dw2;
        ulong r2 = s2 + c;
        c = ((s2 < x2) ? 1UL : 0UL) | ((r2 < s2) ? 1UL : 0UL);
        ulong s3 = x3 + (ulong)y.dw3;
        ulong r3 = s3 + c;
        c = ((s3 < x3) ? 1UL : 0UL) | ((r3 < s3) ? 1UL : 0UL);
        ulong s4 = x4 + (ulong)y.dw4;
        ulong r4 = s4 + c;
        c = ((s4 < x4) ? 1UL : 0UL) | ((r4 < s4) ? 1UL : 0UL);
        if (c != 0UL)
        {
            impossible("add_320_320x320 overflow");
        }
        return new U320((long)r0, (long)r1, (long)r2, (long)r3, (long)r4);
    }

    // x + y for a one-limb y, trapping on 320-bit overflow.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static U320 add_320_320x64(U320 x, long y)
    {
        return add_320_320x320(x, new U320(y));
    }

    // x - y, trapping on underflow (x < y).
    public static U320 sub_320_320x320(U320 x, U320 y)
    {
        ulong x0 = (ulong)x.dw0, x1 = (ulong)x.dw1, x2 = (ulong)x.dw2, x3 = (ulong)x.dw3, x4 = (ulong)x.dw4;
        ulong y0 = (ulong)y.dw0, y1 = (ulong)y.dw1, y2 = (ulong)y.dw2, y3 = (ulong)y.dw3, y4 = (ulong)y.dw4;
        ulong r0 = x0 - y0;
        ulong b = (x0 < y0) ? 1UL : 0UL;
        ulong s1 = x1 - y1;
        ulong r1 = s1 - b;
        b = ((x1 < y1) ? 1UL : 0UL) | ((s1 < b) ? 1UL : 0UL);
        ulong s2 = x2 - y2;
        ulong r2 = s2 - b;
        b = ((x2 < y2) ? 1UL : 0UL) | ((s2 < b) ? 1UL : 0UL);
        ulong s3 = x3 - y3;
        ulong r3 = s3 - b;
        b = ((x3 < y3) ? 1UL : 0UL) | ((s3 < b) ? 1UL : 0UL);
        ulong s4 = x4 - y4;
        ulong r4 = s4 - b;
        b = ((x4 < y4) ? 1UL : 0UL) | ((s4 < b) ? 1UL : 0UL);
        if (b != 0UL)
        {
            impossible("sub_320_320x320 underflow");
        }
        return new U320((long)r0, (long)r1, (long)r2, (long)r3, (long)r4);
    }
}

// The full 640-bit product of mulWide_640_320x320 as its (lo, hi) U320 halves (Swift
// returns the tuple (lo:, hi:)). For the tests and any non-hot caller: the recipmul
// kernel carries its 5x5 comba inline.
internal readonly struct U640
{
    public readonly U320 lo;
    public readonly U320 hi;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public U640(U320 lo, U320 hi)
    {
        this.lo = lo;
        this.hi = hi;
    }
}

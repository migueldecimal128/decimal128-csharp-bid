// Tier 0: the irreducible scalar operations.
// These map to standard C# operations or optimized .NET BitOperations / Math intrinsics.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class Tier0
{
    // umulHi_64_64x64 returns the high 64 bits of the unsigned 64x64 product.
    public static long umulHi_64_64x64(long a, long b)
    {
        return (long)Math.BigMul((ulong)a, (ulong)b, out _);
    }

    // udiv_64_64x64 returns the unsigned 64/64 quotient.
    public static long udiv_64_64x64(long a, long b)
    {
        return (long)((ulong)a / (ulong)b);
    }

    // urem_64_64x64 returns the unsigned 64/64 remainder.
    public static long urem_64_64x64(long a, long b)
    {
        return (long)((ulong)a % (ulong)b);
    }

    // ucmp_int_64x64 returns -1/0/+1 from an unsigned compare.
    public static int ucmp_int_64x64(long a, long b)
    {
        ulong ua = (ulong)a;
        ulong ub = (ulong)b;
        if (ua < ub)
        {
            return -1;
        }
        if (ua == ub)
        {
            return 0;
        }
        return 1;
    }

    // clz_int_64 returns the leading-zero count; clz_int_64(0) == 64.
    public static int clz_int_64(long a)
    {
        return BitOperations.LeadingZeroCount((ulong)a);
    }

    // ushr_64_64 is a logical right shift; n in 0..<64.
    public static long ushr_64_64(long a, int n)
    {
        Verify.verify("", n >= 0 && n < 64);
        return (long)((ulong)a >> n);
    }

    // hi32_64 returns the high 32 bits of a dword, zero-extended.
    public static long hi32_64(long dw)
    {
        return (long)((ulong)dw >> 32);
    }

    // lo32_64 returns the low 32 bits of a dword, zero-extended.
    public static long lo32_64(long dw)
    {
        return (long)((ulong)dw & 0xFFFF_FFFFUL);
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Tier 0 (PrimitiveLayer.md Section 3.2): the irreducible scalar operations. Dword
// operands cross the uniform API as signed long (the JVM's 64-bit contract); the u op
// prefix marks the unsigned semantics the bodies apply via bit-pattern
// reinterpretation (D11).
//
// In C#: the ops map to standard C# operations or the .NET BitOperations / Math intrinsics.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class Tier0
{
    // High 64 bits of the unsigned 64*64 product.
    internal static long umulHi_64_64x64(long a, long b)
    {
        return (long)Math.BigMul((ulong)a, (ulong)b, out _);
    }

    // Unsigned 64/64 quotient.
    internal static long udiv_64_64x64(long a, long b)
    {
        return (long)((ulong)a / (ulong)b);
    }

    // Unsigned 64/64 remainder.
    internal static long urem_64_64x64(long a, long b)
    {
        return (long)((ulong)a % (ulong)b);
    }

    // -1/0/+1 unsigned compare.
    internal static int ucmp_int_64x64(long a, long b)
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

    // Leading zero count; `clz_int_64(0) == 64`.
    internal static int clz_int_64(long a)
    {
        return BitOperations.LeadingZeroCount((ulong)a);
    }

    // Logical right shift; `n` in `0..<64`.
    internal static long ushr_64_64(long a, int n)
    {
        Verify.verify("", n >= 0 && n < 64);
        return (long)((ulong)a >> n);
    }

    // High 32 bits of a dword, zero-extended (the value occupies bits 0..<32).
    internal static long hi32_64(long dw)
    {
        return (long)((ulong)dw >> 32);
    }

    // Low 32 bits of a dword, zero-extended.
    internal static long lo32_64(long dw)
    {
        return (long)((ulong)dw & 0xFFFF_FFFFUL);
    }
}

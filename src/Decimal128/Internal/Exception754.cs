// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The five IEEE 754-2019 exceptions that may be signaled by decimal floating-point
// operations. Each one's value is a fixed bit position in the Flags word. The values
// are part of the on-the-wire flag encoding (CrossPlatformArchitecture.md Section 6.4);
// do not reorder.

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal enum Exception754 : int
{
    EXC754_INVALID_OPERATION = 0,
    EXC754_DIVISION_BY_ZERO  = 1,
    EXC754_OVERFLOW          = 2,
    EXC754_UNDERFLOW         = 3,
    EXC754_INEXACT           = 4
}

// A C# enum holds no methods, so Exception754.mask() is an extension in a companion
// class (as Round.cs's RoundOps).
internal static class Exception754Ops
{
    /// The bit mask for this exception within an `Int64` flag word.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long mask(this Exception754 x)
    {
        return 1L << (int)x;
    }
}

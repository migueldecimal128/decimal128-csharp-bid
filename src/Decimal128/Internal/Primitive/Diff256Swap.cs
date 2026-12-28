// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// Result aggregate for the 256-bit subAbs family (PrimitiveLayer.md D2): the
// absolute difference |x - y| paired with a flag reporting whether the
// operands were swapped (i.e. y > x).
//
// Stored as dword limbs (PrimitiveLayer.md D23): the field list -- names,
// types, declaration order (role-major, ascending; non-limb scalars
// last) -- is the uniform cross-platform surface; constructors and typed
// accessors are platform-local spellings.
//
// Cross-platform shape (CrossPlatformArchitecture.md Section 5): Swift and C
// return this struct by value; Java and Kotlin value-return under
// verified escape analysis, with measured fallback to fill-in.
internal readonly struct diff256Swap
{
    internal readonly long diffDw0;
    internal readonly long diffDw1;
    internal readonly long diffDw2;
    internal readonly long diffDw3;
    internal readonly bool swap;

    internal diff256Swap(long diffDw0, long diffDw1, long diffDw2, long diffDw3, bool swap)
    {
        this.diffDw0 = diffDw0;
        this.diffDw1 = diffDw1;
        this.diffDw2 = diffDw2;
        this.diffDw3 = diffDw3;
        this.swap = swap;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// Result aggregate for trailing-zero-digit stripping (D18): the stripped
// 128-bit magnitude paired with the number of zero digits removed.
//
// Stored as dword limbs (PrimitiveLayer.md D23): the field list -- names,
// types, declaration order (role-major, ascending; non-limb scalars
// last) -- is the uniform cross-platform surface; constructors and typed
// accessors are platform-local spellings.
//
// Cross-platform shape (CrossPlatformArchitecture.md Section 5): Swift and C
// return this struct by value; Java and Kotlin value-return under
// verified escape analysis, with measured fallback to fill-in.
internal readonly struct stripped128StripCount
{
    internal readonly long strippedDw0;
    internal readonly long strippedDw1;
    internal readonly long stripCount;

    internal stripped128StripCount(long strippedDw0, long strippedDw1, long stripCount)
    {
        this.strippedDw0 = strippedDw0;
        this.strippedDw1 = strippedDw1;
        this.stripCount = stripCount;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// Division result aggregate: quotient magnitude paired with remainder.
//
// Stored as dword limbs (PrimitiveLayer.md D23): the field list -- names,
// types, declaration order (role-major, ascending) -- is the uniform
// cross-platform surface; constructors and typed accessors are
// platform-local spellings.
//
// Cross-platform shape (CrossPlatformArchitecture.md Section 5): Swift and C
// return this struct by value; Java and Kotlin value-return an immutable
// instance.
internal readonly struct quot256Rem128
{
    internal readonly long quotDw0;
    internal readonly long quotDw1;
    internal readonly long quotDw2;
    internal readonly long quotDw3;
    internal readonly long remDw0;
    internal readonly long remDw1;

    internal quot256Rem128(long quotDw0, long quotDw1, long quotDw2, long quotDw3, long remDw0, long remDw1)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
    }
}

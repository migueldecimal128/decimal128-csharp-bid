// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// Division result aggregate: 64-bit quotient paired with 128-bit remainder.
//
// Produced by the Moller-Granlund DIV3BY2 step
// (`divRem_q64r128_192x128x64_v_mg`): one quotient word, a < d remainder that
// can occupy the full 128 bits of the two-limb divisor.
//
// Stored as dword limbs (PrimitiveLayer.md D23): the field list -- names,
// types, declaration order (role-major, ascending) -- is the uniform
// cross-platform surface; constructors and typed accessors are
// platform-local spellings.
//
// Cross-platform shape (CrossPlatformArchitecture.md Section 5): Swift and C
// return this struct by value; Java and Kotlin fill a caller-supplied mutable
// instance (fill-in, PrimitiveLayer.md Section 6.4).
internal readonly struct quot64Rem128
{
    internal readonly long quotDw0;
    internal readonly long remDw0;
    internal readonly long remDw1;

    internal quot64Rem128(long quotDw0, long remDw0, long remDw1)
    {
        this.quotDw0 = quotDw0;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
    }
}

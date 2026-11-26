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
internal readonly struct quot128Rem128
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long remDw0;
    public readonly long remDw1;

    public quot128Rem128(long quotDw0, long quotDw1, long remDw0, long remDw1)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
    }
}

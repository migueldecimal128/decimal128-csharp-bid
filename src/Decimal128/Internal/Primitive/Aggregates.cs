// The small result-aggregate types (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal readonly struct quot64Rem64
{
    public readonly long quotDw0;
    public readonly long remDw0;

    public quot64Rem64(long quotDw0, long remDw0)
    {
        this.quotDw0 = quotDw0;
        this.remDw0 = remDw0;
    }
}

internal readonly struct quot64Rem128
{
    public readonly long quotDw0;
    public readonly long remDw0;
    public readonly long remDw1;

    public quot64Rem128(long quotDw0, long remDw0, long remDw1)
    {
        this.quotDw0 = quotDw0;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
    }
}

internal readonly struct quot128Rem64
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long remDw0;

    public quot128Rem64(long quotDw0, long quotDw1, long remDw0)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.remDw0 = remDw0;
    }
}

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

internal readonly struct quot128Residue
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly Residue residue;

    public quot128Residue(long quotDw0, long quotDw1, Residue residue)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.residue = residue;
    }
}

internal readonly struct quot256Rem64
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long quotDw2;
    public readonly long quotDw3;
    public readonly long remDw0;

    public quot256Rem64(long quotDw0, long quotDw1, long quotDw2, long quotDw3, long remDw0)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.remDw0 = remDw0;
    }
}

internal readonly struct quot256Rem128
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long quotDw2;
    public readonly long quotDw3;
    public readonly long remDw0;
    public readonly long remDw1;

    public quot256Rem128(long quotDw0, long quotDw1, long quotDw2, long quotDw3, long remDw0, long remDw1)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
    }
}

internal readonly struct quot256Residue
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long quotDw2;
    public readonly long quotDw3;
    public readonly Residue residue;

    public quot256Residue(long quotDw0, long quotDw1, long quotDw2, long quotDw3, Residue residue)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.residue = residue;
    }
}

internal readonly struct diff128Swap
{
    public readonly long diffDw0;
    public readonly long diffDw1;
    public readonly bool swap;

    public diff128Swap(long diffDw0, long diffDw1, bool swap)
    {
        this.diffDw0 = diffDw0;
        this.diffDw1 = diffDw1;
        this.swap = swap;
    }
}

internal readonly struct diff256Swap
{
    public readonly long diffDw0;
    public readonly long diffDw1;
    public readonly long diffDw2;
    public readonly long diffDw3;
    public readonly bool swap;

    public diff256Swap(long diffDw0, long diffDw1, long diffDw2, long diffDw3, bool swap)
    {
        this.diffDw0 = diffDw0;
        this.diffDw1 = diffDw1;
        this.diffDw2 = diffDw2;
        this.diffDw3 = diffDw3;
        this.swap = swap;
    }
}

internal readonly struct stripped128StripCount
{
    public readonly long strippedDw0;
    public readonly long strippedDw1;
    public readonly long stripCount;

    public stripped128StripCount(long strippedDw0, long strippedDw1, long stripCount)
    {
        this.strippedDw0 = strippedDw0;
        this.strippedDw1 = strippedDw1;
        this.stripCount = stripCount;
    }
}

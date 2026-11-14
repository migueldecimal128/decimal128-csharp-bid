// The quot128Residue result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

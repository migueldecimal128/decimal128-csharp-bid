// The quot128Rem64 result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

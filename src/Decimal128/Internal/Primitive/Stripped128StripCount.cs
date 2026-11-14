// The stripped128StripCount result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

// The diff128Swap result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

// The diff256Swap result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

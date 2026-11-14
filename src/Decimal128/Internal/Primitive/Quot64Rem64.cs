// The quot64Rem64 result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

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

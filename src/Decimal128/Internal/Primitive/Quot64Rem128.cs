// The quot64Rem128 result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

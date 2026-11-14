// The quot256Rem128 result aggregate (CrossPlatformArchitecture.md §5, §4.8; PrimitiveLayer.md §4.2).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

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

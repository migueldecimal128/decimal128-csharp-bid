// The sign representations (CrossPlatformArchitecture.md §4.5): signFlag (bool),
// signBit (0/1 int), signMask (0/-1 int), with named conversions.
// The bare term `sign` is not used.

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class Sign
{
    public static int signBitOf(bool signFlag)
    {
        return signFlag ? 1 : 0;
    }

    public static bool signFlagOf(int signBit)
    {
        return signBit != 0;
    }

    public static int signMaskOf(int signBit)
    {
        return -signBit;
    }

    // boolToInt64 is the int64 spelling of signBitOf, used when packing a sign into a dword field.
    public static long boolToInt64(bool b)
    {
        return b ? 1L : 0L;
    }
}

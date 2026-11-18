using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// Exception754 is the five IEEE 754-2019 exceptions (§6.4).
// The integer values are load-bearing bit positions in the accumulated status-flag word.
internal enum Exception754 : int
{
    INVALID_OPERATION = 0,
    DIVISION_BY_ZERO  = 1,
    OVERFLOW          = 2,
    UNDERFLOW         = 3,
    INEXACT           = 4
}

// A C# enum holds no methods, so Exception754.mask() is an extension in a companion
// class (as Round.cs's RoundOps).
internal static class Exception754Ops
{
    /// The bit mask for this exception within an `Int64` flag word.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long mask(this Exception754 x)
    {
        return 1L << (int)x;
    }
}

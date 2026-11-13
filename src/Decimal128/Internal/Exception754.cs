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

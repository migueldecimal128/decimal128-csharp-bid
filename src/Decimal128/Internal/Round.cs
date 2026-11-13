namespace Decimal128.Internal;

// Round enumerates the five IEEE 754-2019 rounding directions in the core.
// Internal tables depend on this exact ordering (§6.4).
internal enum Round : int
{
    ROUND_TIES_TO_EVEN    = 0,
    ROUND_TIES_TO_AWAY    = 1,
    ROUND_TOWARD_ZERO     = 2,
    ROUND_TOWARD_POSITIVE = 3,
    ROUND_TOWARD_NEGATIVE = 4
}

// Core internal enumerations (CrossPlatformArchitecture.md §6).
// These are not exposed to the public API wrapper but are used across the core engine.

namespace Decimal128.Internal;

// Residue is a 2-bit value defined at the primitive layer (D17/§6.4).
// Bit 1 is the rounding bit, and Bit 0 is the sticky bit.
internal enum Residue : int
{
    EXACT   = 0, // 0b00
    LT_HALF = 1, // 0b01
    HALF    = 2, // 0b10
    GT_HALF = 3  // 0b11
}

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

// FormatStyle is the textual-rendering style representation used by core finalize/print.
internal enum FormatStyle : int
{
    AUTO             = 0,
    EXPONENTIAL      = 1,
    ENGINEERING      = 2,
    COEFFICIENT_QEXP = 3
}

// ParseStatus tags the internal parse outcome.
internal enum ParseStatus : int
{
    PS_EMPTY_STRING = 0,
    PS_FAILURE_PARSING_INFINITY,
    PS_FAILURE_PARSING_NAN,
    PS_DOUBLE_DOT,
    PS_NO_COEFFICIENT_DIGIT,
    PS_NO_EXPONENT_DIGIT,
    PS_UNEXPECTED_CHAR,
    PS_INVALID_UNDERSCORE_LOCATION,
    PS_INVALID_FORMAT,
    PS_SUCCESS
}

// InvalidCause tags the specific invalid-operation signal (diagnostic; not load-bearing).
internal enum InvalidCause : int
{
    CAUSE_PARSE_MALFORMED = 0,
    CAUSE_NAN_OPERAND,
    CAUSE_SNAN_OPERAND,
    CAUSE_MAGNITUDE_SUBTRACTION_OF_INFINITIES,
    CAUSE_MUL_ZERO_BY_INFINITY,
    CAUSE_DIV_ZERO_BY_ZERO,
    CAUSE_DIV_INF_BY_INF,
    CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP,
    CAUSE_INF_NUMERATOR_IN_REMAINDER_OP,
    CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT,
    CAUSE_CONVERT_NON_FINITE_TO_INTEGER,
    CAUSE_SQUARE_ROOT_OF_NEG_FINITE_NON_ZERO,
    CAUSE_SQUARE_ROOT_OF_NEG_INFINITY,
    CAUSE_QUANTIZE_EXACTLY_ONE_OPERAND_IS_INFINITE,
    CAUSE_QUANTIZE_RESULT_WOULD_EXCEED_PRECISION,
    CAUSE_QUANTUM_OF_NON_FINITE,
    CAUSE_LOG_OF_NEG_NUMBER,
    CAUSE_POWER_OF_NEG_BASE_NON_INTEGER_EXPONENT,
    CAUSE_ROOTN_BAD_ARGS,
    CAUSE_COMPOUND_X_LT_NEG_ONE,
    CAUSE_OTHER
}

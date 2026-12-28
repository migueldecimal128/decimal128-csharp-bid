// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The cause carried with a signaled INVALID_OPERATION: a diagnostic tag that lets
// callers (and the test harness) tell causes apart. The engine sets the
// INVALID_OPERATION flag regardless of the cause; the integer values are not
// load-bearing (no wire or bit encoding depends on them).

namespace Decimal128.Internal;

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
    CAUSE_OUTSIDE_DOMAIN, // e.g. acosh(0.5), atanh(2)
    CAUSE_OTHER
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Internal status returned by the numeric parser, mapped to an InvalidCause / result
// by the caller. A diagnostic tag only; the integer values are not load-bearing.

namespace Decimal128.Internal;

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

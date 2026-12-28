// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Internal status returned by the numeric parser, mapped to an InvalidCause / result
// by the caller. A diagnostic tag only; the integer values are not load-bearing.

namespace Decimal128.Internal;

internal enum ParseStatus : int
{
    PARSE_STATUS_EMPTY_STRING = 0,
    PARSE_STATUS_FAILURE_PARSING_INFINITY,
    PARSE_STATUS_FAILURE_PARSING_NAN,
    PARSE_STATUS_DOUBLE_DOT,
    PARSE_STATUS_NO_COEFFICIENT_DIGIT,
    PARSE_STATUS_NO_EXPONENT_DIGIT,
    PARSE_STATUS_UNEXPECTED_CHAR,
    PARSE_STATUS_INVALID_UNDERSCORE_LOCATION,
    PARSE_STATUS_INVALID_FORMAT,
    PARSE_STATUS_SUCCESS
}

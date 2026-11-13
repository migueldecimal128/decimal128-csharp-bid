namespace Decimal128.Internal;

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

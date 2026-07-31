// Public enumerations for the Decimal128 library (CrossPlatformArchitecture.md §6).
// These define the public API contracts and conform to C# naming guidelines.

namespace Decimal128;

/// <summary>
/// Specifies the rounding direction for inexact results, per IEEE 754-2019.
/// </summary>
public enum Rounding : int
{
    /// <summary>
    /// Round to nearest, ties to even.
    /// </summary>
    TiesToEven = 0,

    /// <summary>
    /// Round to nearest, ties away from zero.
    /// </summary>
    TiesToAway = 1,

    /// <summary>
    /// Round toward zero (truncate).
    /// </summary>
    TowardZero = 2,

    /// <summary>
    /// Round toward positive infinity (ceiling).
    /// </summary>
    TowardPositive = 3,

    /// <summary>
    /// Round toward negative infinity (floor).
    /// </summary>
    TowardNegative = 4
}

/// <summary>
/// Specifies the IEEE 754-2019 §5.7.2 class of a Decimal128 value.
/// </summary>
public enum DecimalClass : int
{
    SignalingNaN = 0,
    QuietNaN = 1,
    NegativeInfinity = 2,
    NegativeNormal = 3,
    NegativeSubnormal = 4,
    NegativeZero = 5,
    PositiveZero = 6,
    PositiveSubnormal = 7,
    PositiveNormal = 8,
    PositiveInfinity = 9
}

/// <summary>
/// Specifies the textual rendering style for formatting Decimal128 values.
/// </summary>
public enum DecimalStyle : int
{
    /// <summary>
    /// Plain decimal when the adjusted exponent allows, scientific notation otherwise.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// Always use exponential notation.
    /// </summary>
    Exponential = 1,

    /// <summary>
    /// Use engineering notation (exponent is constrained to a multiple of 3).
    /// </summary>
    Engineering = 2,

    /// <summary>
    /// Raw cohort form: coefficient × 10^qExp, preserving exact internal state.
    /// </summary>
    CoefficientExponent = 3
}

/// <summary>
/// The set of IEEE 754-2019 exceptions raised by an operation.
/// </summary>
[System.Flags]
public enum DecimalFlags : int
{
    None = 0,

    /// <summary>
    /// An operand or operation was mathematically undefined (e.g. 0/0, infinity - infinity).
    /// </summary>
    InvalidOperation = 1 << 0,

    /// <summary>
    /// A finite nonzero value was divided by zero.
    /// </summary>
    DivisionByZero = 1 << 1,

    /// <summary>
    /// The result's magnitude exceeded the largest representable finite value.
    /// </summary>
    Overflow = 1 << 2,

    /// <summary>
    /// The result was tiny and lost precision to subnormal form.
    /// </summary>
    Underflow = 1 << 3,

    /// <summary>
    /// The result had to be rounded and is not exactly the true mathematical value.
    /// </summary>
    Inexact = 1 << 4
}

/// <summary>
/// Specifies the outcome of comparing two Decimal128 values.
/// </summary>
public enum DecimalComparison : int
{
    /// <summary>
    /// The receiver is less than the operand.
    /// </summary>
    Less = 0,

    /// <summary>
    /// The two values are equal.
    /// </summary>
    Equal = 1,

    /// <summary>
    /// The receiver is greater than the operand.
    /// </summary>
    Greater = 2,

    /// <summary>
    /// At least one operand is NaN, so they are numerically unordered.
    /// </summary>
    Unordered = 3
}


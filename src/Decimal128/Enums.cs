// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Public enumerations for the Decimal128 library (CrossPlatformArchitecture.md §6).
// These define the public API contracts and conform to C# naming guidelines.

namespace Decimal128;

/// <summary>
/// A rounding direction for inexact results: the five IEEE 754-2019 directions plus two from
/// the General Decimal Arithmetic Specification (GDAS), round-up (<c>AwayFromZero</c>) and
/// round-05up (<c>Round05Up</c>).
/// <para>The wrapper face of the core's <c>Round</c> codes (CrossPlatformArchitecture.md Section
/// 6.4); the raw values mirror the core ordering exactly.</para>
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
    TowardNegative = 4,

    /// <summary>
    /// Round away from zero whenever any discarded digit is nonzero (GDAS round-up).
    /// </summary>
    AwayFromZero = 5,

    /// <summary>
    /// Round away from zero only when the kept last digit is 0 or 5, otherwise truncate (GDAS
    /// round-05up). Rounding at a longer precision this way and then rounding again to a shorter
    /// one gives the same result as rounding once, without double rounding.
    /// </summary>
    Round05Up = 6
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
/// A textual-rendering style for <c>Decimal128.ToString</c>.
/// <para>The wrapper face of the core's <c>FORMAT_*</c> codes (CrossPlatformArchitecture.md Section
/// 6.4, where the concept is named <c>FormatStyle</c>); the raw values mirror the core
/// ordering.</para>
/// </summary>
public enum DecimalStyle : int
{
    /// <summary>
    /// GDAS "to-scientific-string": plain decimal when the adjusted exponent allows, scientific
    /// otherwise. This is what <c>ToString</c> uses.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// Always exponential notation.
    /// </summary>
    Exponential = 1,

    /// <summary>
    /// GDAS "to-engineering-string": exponent constrained to a multiple of 3.
    /// </summary>
    Engineering = 2,

    /// <summary>
    /// Raw cohort form, <c>coefficient * 10^qExp</c> -- preserves exact internal state.
    /// </summary>
    CoefficientExponent = 3,

    /// <summary>
    /// The text of Intel libbid's <c>bid128_to_string</c>: the raw cohort form with a sign always
    /// (<c>+1500E+0</c>, <c>-50E-3</c>), and <c>+Inf</c>, <c>-Inf</c>, <c>+NaN</c>, <c>-NaN</c>,
    /// <c>+SNaN</c>, <c>-SNaN</c> with no NaN payload.
    /// </summary>
    IntelLibbid = 4
}

/// <summary>
/// The set of IEEE 754-2019 exceptions raised by an operation.
/// <para>A value-type snapshot read from a <c>Context</c>. The bit positions are identical to the
/// core's <c>Exception754</c> ordering, so a snapshot crosses the wrapper/core boundary as a
/// single integer with no translation (CrossPlatformArchitecture.md Section 6.4).</para>
/// </summary>
[System.Flags]
public enum DecimalFlags : int
{
    None = 0,

    /// <summary>
    /// An operand or operation was mathematically undefined (e.g. <c>0/0</c>, <c>inf - inf</c>,
    /// a signaling NaN operand).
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
    /// The result was tiny and lost precision to subnormal representation.
    /// </summary>
    Underflow = 1 << 3,

    /// <summary>
    /// The result had to be rounded; it is not exactly the true value.
    /// </summary>
    Inexact = 1 << 4
}

/// <summary>
/// The outcome of an IEEE 754 comparison of two <c>Decimal128</c> values.
/// <para><c>Unordered</c> arises only from the quiet/signaling numeric comparisons when an operand is
/// NaN; the total-order comparisons never produce it.</para>
/// </summary>
public enum DecimalComparison : int
{
    /// <summary>
    /// The receiver is less than the operand.
    /// </summary>
    Less = 0,

    /// <summary>
    /// The two compare equal (numerically, or -- for total order -- identically).
    /// </summary>
    Equal = 1,

    /// <summary>
    /// The receiver is greater than the operand.
    /// </summary>
    Greater = 2,

    /// <summary>
    /// At least one operand is NaN, so the two are not numerically ordered.
    /// </summary>
    Unordered = 3
}


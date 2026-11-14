// The public user-facing Decimal128 value type (CrossPlatformArchitecture.md §4.1).
// This is an immutable value-type struct wrapping the core's internal d128 representation.

using System;
using System.Runtime.CompilerServices;
using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// Represents an IEEE 754-2019 decimal128 floating-point value.
/// </summary>
public readonly struct Decimal128 : IEquatable<Decimal128>, IComparable<Decimal128>, IFormattable
{
    internal readonly d128 core;

    internal Decimal128(d128 core)
    {
        this.core = core;
    }

    // MARK: - Construction

    /// <summary>
    /// Creates a value exactly equal to the given 32-bit signed integer.
    /// </summary>
    public Decimal128(int value)
    {
        this.core = d128.d128_fromInt64(value);
    }

    /// <summary>
    /// Creates a value exactly equal to the given 32-bit unsigned integer.
    /// </summary>
    public Decimal128(uint value)
    {
        this.core = d128.d128_fromUInt64(value);
    }

    /// <summary>
    /// Creates a value exactly equal to the given 64-bit signed integer.
    /// </summary>
    public Decimal128(long value)
    {
        this.core = d128.d128_fromInt64(value);
    }

    /// <summary>
    /// Creates a value exactly equal to the given 64-bit unsigned integer.
    /// </summary>
    public Decimal128(ulong value)
    {
        this.core = d128.d128_fromUInt64(value);
    }

    // MARK: - Parsing

    /// <summary>
    /// Parses a decimal string (e.g. "3.14", "-1E+10", "Infinity", "NaN").
    /// Throws a FormatException if the text is not a valid decimal128 string.
    /// </summary>
    public static Decimal128 Parse(string text)
    {
        var (parsed, ok) = D128Parse.d128_parse(text);
        if (ok)
        {
            return new Decimal128(parsed);
        }
        throw new FormatException($"Input string '{text}' was not in a correct format.");
    }

    /// <summary>
    /// Attempts to parse a decimal string. Returns true if successful.
    /// </summary>
    public static bool TryParse(string text, out Decimal128 result)
    {
        var (parsed, ok) = D128Parse.d128_parse(text);
        if (ok)
        {
            result = new Decimal128(parsed);
            return true;
        }
        result = default;
        return false;
    }

    /// <summary>
    /// Parses a decimal string, returning a quiet NaN instead of throwing an exception.
    /// </summary>
    public static Decimal128 ParseOrNaN(string text)
    {
        return new Decimal128(D128Parse.d128_parseOrNaN(text));
    }

    // MARK: - Well-known values

    /// <summary>
    /// Positive zero with a quantum exponent of 0.
    /// </summary>
    public static Decimal128 Zero => new Decimal128(d128.d128_zero(false, 0));

    /// <summary>
    /// Negative zero with a quantum exponent of 0.
    /// </summary>
    public static Decimal128 MinusZero => new Decimal128(d128.d128_zero(true, 0));

    /// <summary>
    /// The value one, with a quantum exponent of 0.
    /// </summary>
    public static Decimal128 One => new Decimal128(d128.d128_fromInt64(1));

    /// <summary>
    /// The value ten, with a quantum exponent of 0.
    /// </summary>
    public static Decimal128 Ten => new Decimal128(d128.d128_fromInt64(10));

    /// <summary>
    /// A quiet NaN with no payload.
    /// </summary>
    public static Decimal128 NaN => new Decimal128(d128.D128_QNAN0);

    /// <summary>
    /// A signaling NaN with no payload.
    /// </summary>
    public static Decimal128 SignalingNaN => new Decimal128(d128.D128_SNAN0);

    /// <summary>
    /// Positive infinity.
    /// </summary>
    public static Decimal128 Infinity => new Decimal128(d128.D128_POS_INFINITY);

    /// <summary>
    /// Negative infinity.
    /// </summary>
    public static Decimal128 NegativeInfinity => new Decimal128(d128.D128_NEG_INFINITY);

    // MARK: - Classification

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is NaN (quiet or signaling).
    /// </summary>
    public bool IsNaN => d128.d128_isNAN(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is a signaling NaN.
    /// </summary>
    public bool IsSignalingNaN => d128.d128_isSNAN(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is finite (neither NaN nor infinite).
    /// </summary>
    public bool IsFinite => d128.d128_isFinite(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is infinite.
    /// </summary>
    public bool IsInfinity => d128.d128_isINF(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is zero.
    /// </summary>
    public bool IsZero => d128.d128_isZER(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value carries a negative sign.
    /// </summary>
    public bool IsNegative => d128.d128_isNegative(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is canonical.
    /// (All Decimal128 encodings produced by this library are canonical.)
    /// </summary>
    public bool IsCanonical => d128.d128_isCanonical(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is normal
    /// (finite, non-zero, and with a magnitude at or above the smallest normal).
    /// </summary>
    public bool IsNormal => d128.d128_isNormal(core);

    /// <summary>
    /// Gets a value indicating whether this Decimal128 value is subnormal
    /// (finite, non-zero, and with a magnitude below the smallest normal).
    /// </summary>
    public bool IsSubnormal => d128.d128_isSubnormal(core);

    /// <summary>
    /// Gets the IEEE 754 class of this Decimal128 value.
    /// </summary>
    public DecimalClass DecimalClass => (DecimalClass)d128.d128_ieeeClass(core);

    // MARK: - Formatting & ToString

    /// <summary>
    /// Renders the GDAS "to-scientific-string" format of this Decimal128.
    /// </summary>
    public override string ToString()
    {
        return D128Print.d128_format(core, D128Print.FORMAT_AUTO);
    }

    /// <summary>
    /// Formats the value using the specified style format.
    /// Supported formats: "g" or "auto" for automatic, "e" or "exp" for exponential, "eng" for engineering, "r" or "raw" for coefficient/quantum.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        if (string.IsNullOrEmpty(format))
        {
            return ToString();
        }
        int style = format.ToLower() switch
        {
            "g" or "auto" => D128Print.FORMAT_AUTO,
            "e" or "exp" => D128Print.FORMAT_EXPONENTIAL,
            "eng" => D128Print.FORMAT_ENGINEERING,
            "r" or "raw" => D128Print.FORMAT_COEFFICIENT_QEXP,
            _ => throw new FormatException($"The format string '{format}' is not supported.")
        };
        return D128Print.d128_format(core, style);
    }

    // MARK: - Equatable & Comparable

    /// <summary>
    /// Compares two Decimal128 values for numeric equality under IEEE 754 rules.
    /// </summary>
    public bool Equals(Decimal128 other)
    {
        if (d128.d128_isNAN(core) && d128.d128_isNAN(other.core))
        {
            return true;
        }
        return D128ArithCompare.d128_isEqual(core, other.core);
    }

    public override bool Equals(object? obj)
    {
        return obj is Decimal128 other && Equals(other);
    }

    public override int GetHashCode()
    {
        if (d128.d128_isNAN(core))
        {
            return 0x7F800000;
        }
        if (d128.d128_isZER(core))
        {
            return 0;
        }
        if (d128.d128_isINF(core))
        {
            return d128.d128_signFlag(core) ? -1 : 1;
        }
        // Normalize distinct cohorts (e.g. 1.0 vs 1.00) before hashing
        d128 canonical = D128StripTrailingZeros.d128_stripTrailingZeros(core, 6176);
        return d128.d128_rawLo64(canonical).GetHashCode() ^ d128.d128_rawHi64(canonical).GetHashCode();
    }

    /// <summary>
    /// Performs standard .NET IComparable comparison, treating NaN as less than any other value.
    /// </summary>
    public int CompareTo(Decimal128 other)
    {
        int code = D128ArithCompare.d128_comparePartial(core, other.core);
        if (code == Comparison754.CMP754_UNORDERED)
        {
            bool thisNaN = d128.d128_isNAN(core);
            bool otherNaN = d128.d128_isNAN(other.core);
            if (thisNaN && otherNaN)
            {
                return 0;
            }
            return thisNaN ? -1 : 1;
        }
        return code - 1; // LT -> -1, EQ -> 0, GT -> 1
    }

    // MARK: - Conversions

    public static implicit operator Decimal128(int value) => new Decimal128(value);
    public static implicit operator Decimal128(uint value) => new Decimal128(value);
    public static implicit operator Decimal128(long value) => new Decimal128(value);
    public static implicit operator Decimal128(ulong value) => new Decimal128(value);

    // No explicit `(long)`/`(int)`/`(uint)` cast operators: those were silent
    // truncating conversions with the sentinel-on-overflow hazard WrapperLayer.md
    // §4.8 removes. Use the range guard `FitsInt64`/`FitsUInt64`, the fallible-exact
    // `ToInt64Exact()`/`ToUInt64Exact()`, or a directed `Context.ToInt64(x)` form.

    // MARK: - Arithmetic Operators

    public static Decimal128 operator +(Decimal128 a, Decimal128 b) => a.Add(b);
    public static Decimal128 operator -(Decimal128 a, Decimal128 b) => a.Subtract(b);
    public static Decimal128 operator *(Decimal128 a, Decimal128 b) => a.Multiply(b);
    public static Decimal128 operator /(Decimal128 a, Decimal128 b) => a.Divide(b);
    public static Decimal128 operator %(Decimal128 a, Decimal128 b) => a.RemainderTrunc(b);
    public static Decimal128 operator -(Decimal128 a) => a.Negate();
    public static Decimal128 operator +(Decimal128 a) => a;

    public static bool operator ==(Decimal128 a, Decimal128 b) => a.Equal(b);
    public static bool operator !=(Decimal128 a, Decimal128 b) => !a.Equal(b);
    public static bool operator <(Decimal128 a, Decimal128 b) => a.Less(b);
    public static bool operator >(Decimal128 a, Decimal128 b) => b.Less(a);
    public static bool operator <=(Decimal128 a, Decimal128 b) => a.LessOrEqual(b);
    public static bool operator >=(Decimal128 a, Decimal128 b) => b.LessOrEqual(a);

    // MARK: - Quiet IEEE Predicates

    public bool Equal(Decimal128 other) => D128ArithCompare.d128_isEqual(core, other.core);
    public bool NotEqual(Decimal128 other) => D128ArithCompare.d128_isNotEqual(core, other.core);
    public bool Less(Decimal128 other) => D128ArithCompare.d128_isLess(core, other.core);
    public bool LessOrEqual(Decimal128 other) => D128ArithCompare.d128_isLessEqual(core, other.core);
    public bool Greater(Decimal128 other) => D128ArithCompare.d128_isGreater(core, other.core);
    public bool GreaterOrEqual(Decimal128 other) => D128ArithCompare.d128_isGreaterEqual(core, other.core);
    public bool IsUnordered(Decimal128 other) => D128ArithCompare.d128_isUnordered(core, other.core);
    public bool NotGreater(Decimal128 other) => D128ArithCompare.d128_isNotGreater(core, other.core);
    public bool NotLess(Decimal128 other) => D128ArithCompare.d128_isNotLess(core, other.core);
    public bool IsOrdered(Decimal128 other) => D128ArithCompare.d128_isOrdered(core, other.core);
    public bool GreaterUnordered(Decimal128 other) => D128ArithCompare.d128_isGreaterUnordered(core, other.core);
    public bool LessUnordered(Decimal128 other) => D128ArithCompare.d128_isLessUnordered(core, other.core);

    /// <summary>IEEE 754-2019 compareQuiet: three-way partial comparison of this
    /// value against <paramref name="other"/>. Returns Unordered when either
    /// operand is NaN (a quiet NaN does not raise the invalid flag).</summary>
    public DecimalComparison ComparePartial(Decimal128 other)
    {
        // DecimalComparison values match the CMP754_* codes 1:1 (LT=0/EQ=1/GT=2/UNORDERED=3).
        return (DecimalComparison)D128ArithCompare.d128_comparePartial(core, other.core);
    }

    /// <summary>IEEE 754-2019 minimum(x, y): the lesser numeric value; on a
    /// numeric-value tie between distinct cohorts or signed zeros, totalOrder
    /// breaks the tie. NaN propagates.</summary>
    public static Decimal128 Minimum(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimum(x.core, y.core));

    /// <summary>IEEE 754-2019 maximum(x, y): the greater numeric value; on a
    /// numeric-value tie between distinct cohorts or signed zeros, totalOrder
    /// breaks the tie. NaN propagates.</summary>
    public static Decimal128 Maximum(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximum(x.core, y.core));

    /// <summary>IEEE 754-2019 minimumMagnitude(x, y): the operand with the lesser
    /// magnitude; on a magnitude tie, minimum(x, y) breaks the tie. NaN propagates.</summary>
    public static Decimal128 MinimumMagnitude(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumMagnitude(x.core, y.core));

    /// <summary>IEEE 754-2019 maximumMagnitude(x, y): the operand with the greater
    /// magnitude; on a magnitude tie, maximum(x, y) breaks the tie. NaN propagates.</summary>
    public static Decimal128 MaximumMagnitude(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumMagnitude(x.core, y.core));

    /// <summary>IEEE 754-2019 minimumNumber(x, y): like minimum, but a quiet NaN
    /// operand is ignored in favor of the numeric operand.</summary>
    public static Decimal128 MinimumNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumNumber(x.core, y.core));

    /// <summary>IEEE 754-2019 maximumNumber(x, y): like maximum, but a quiet NaN
    /// operand is ignored in favor of the numeric operand.</summary>
    public static Decimal128 MaximumNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumNumber(x.core, y.core));

    /// <summary>IEEE 754-2019 minimumMagnitudeNumber(x, y): like minimumMagnitude,
    /// but a quiet NaN operand is ignored in favor of the numeric operand.</summary>
    public static Decimal128 MinimumMagnitudeNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumMagnitudeNumber(x.core, y.core));

    /// <summary>IEEE 754-2019 maximumMagnitudeNumber(x, y): like maximumMagnitude,
    /// but a quiet NaN operand is ignored in favor of the numeric operand.</summary>
    public static Decimal128 MaximumMagnitudeNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumMagnitudeNumber(x.core, y.core));

    // MARK: - Total-Order Comparison

    public DecimalComparison TotalOrdering(Decimal128 other)
    {
        return totalThreeWay(IsTotallyOrdered(other), other.IsTotallyOrdered(this));
    }

    public DecimalComparison TotalMagnitudeOrdering(Decimal128 other)
    {
        return totalThreeWay(IsTotallyOrderedByMagnitude(other), other.IsTotallyOrderedByMagnitude(this));
    }

    public bool IsTotallyOrdered(Decimal128 other)
    {
        return D128TotalOrder.d128_isTotallyOrdered(core, other.core);
    }

    public bool IsTotallyOrderedByMagnitude(Decimal128 other)
    {
        return D128TotalOrder.d128_isTotallyOrderedMag(core, other.core);
    }

    private static DecimalComparison totalThreeWay(bool leftBelowEqual, bool rightBelowEqual)
    {
        if (leftBelowEqual && rightBelowEqual)
        {
            return DecimalComparison.Equal;
        }
        return leftBelowEqual ? DecimalComparison.Less : DecimalComparison.Greater;
    }

    // MARK: - Computational Math Methods (ties-to-even, quiet)

    public Decimal128 Add(Decimal128 other) => new Decimal128(D128ArithAdd.d128_add_tte(core, other.core));
    public Decimal128 Subtract(Decimal128 other) => new Decimal128(D128ArithSub.d128_subtract_tte(core, other.core));
    public Decimal128 Multiply(Decimal128 other) => new Decimal128(D128ArithMul.d128_multiply_tte(core, other.core));
    public Decimal128 Divide(Decimal128 other) => new Decimal128(D128ArithDiv.d128_divide_tte(core, other.core));
    public Decimal128 Negate() => new Decimal128(D128NonComputational.d128_negate(core));
    public Decimal128 Abs() => new Decimal128(D128NonComputational.d128_abs(core));

    /// <summary>IEEE 754-2019 copySign: returns a value with the magnitude of
    /// <paramref name="value"/> and the sign of <paramref name="sign"/>.
    /// (Matches <c>IFloatingPointIeee754&lt;T&gt;.CopySign</c>.)</summary>
    public static Decimal128 CopySign(Decimal128 value, Decimal128 sign) => new Decimal128(D128NonComputational.d128_copySign(value.core, sign.core));
    public Decimal128 Sqrt() => new Decimal128(D128Sqrt.d128_sqrt_tte(core));
    public Decimal128 Square() => new Decimal128(D128ArithMul.d128_square_tte(core));
    public Decimal128 FusedMultiplyAdd(Decimal128 a, Decimal128 b) => new Decimal128(D128ArithFma.d128_fma_tte(a.core, b.core, core));
    /// <summary>e raised to this value (<c>e^x</c>), rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Exp() => new Decimal128(D128Exp.d128_exp_tte(core));
    /// <summary>10 raised to this value (<c>10^x</c>), rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Exp10() => new Decimal128(D128Exp.d128_exp10_tte(core));
    /// <summary>The natural logarithm (<c>ln x</c>), rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Ln() => new Decimal128(D128Log.d128_ln_tte(core));
    /// <summary>The base-10 logarithm (<c>log10 x</c>), rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Log10() => new Decimal128(D128Log.d128_log10_tte(core));
    /// <summary>The natural logarithm of one plus this value (<c>ln(1 + x)</c>), accurate for x near 0 (IEEE 754 <c>logp1</c>), rounded ties-to-even.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 LnP1() => new Decimal128(D128LogP1ExpM1.d128_lnp1_tte(core));
    /// <summary>The base-2 logarithm of one plus this value (<c>log2(1 + x)</c>) (IEEE 754 <c>log2p1</c>), rounded ties-to-even.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Log2P1() => new Decimal128(D128LogP1ExpM1.d128_log2p1_tte(core));
    /// <summary>The base-10 logarithm of one plus this value (<c>log10(1 + x)</c>) (IEEE 754 <c>log10p1</c>), rounded ties-to-even.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Log10P1() => new Decimal128(D128LogP1ExpM1.d128_log10p1_tte(core));
    /// <summary><c>e</c> raised to this value, minus one (<c>e^x − 1</c>), accurate for x near 0 (IEEE 754 <c>expm1</c>), rounded ties-to-even.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 ExpM1() => new Decimal128(D128LogP1ExpM1.d128_expm1_tte(core));
    /// <summary>10 raised to this value, minus one (<c>10^x − 1</c>) (IEEE 754 <c>exp10m1</c>), rounded ties-to-even.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Exp10M1() => new Decimal128(D128LogP1ExpM1.d128_exp10m1_tte(core));
    /// <summary>This value raised to the decimal power <paramref name="exponent"/>, rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Pow(Decimal128 exponent) => new Decimal128(D128Pow.d128_pow_tte(core, exponent.core));
    /// <summary>This value raised to the integer power <paramref name="n"/>, rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Pow(int n) => new Decimal128(D128Pown.d128_pown_tte(core, n));
    /// <summary>The <paramref name="n"/>th root of this value, rounded ties-to-even.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 RootN(int n) => new Decimal128(D128Rootn.d128_rootn_tte(core, n));
    public Decimal128 Compound(int n) => new Decimal128(D128Compound.d128_compound_tte(core, n));
    public Decimal128 RemainderTrunc(Decimal128 other) => new Decimal128(D128ArithDiv.d128_remainderTrunc(core, other.core));
    public Decimal128 RemainderNear(Decimal128 other) => new Decimal128(D128ArithDiv.d128_remainderNear(core, other.core));
    public Decimal128 IntegerDivide(Decimal128 other) => new Decimal128(D128ArithDiv.d128_divideInteger(core, other.core));
    public Decimal128 ILogB() => new Decimal128(D128LogBScaleB.d128_logB_ctxnull(core, null));

    // MARK: - Quantum & Rounding Methods

    public Decimal128 RoundToIntegral() => new Decimal128(D128ToIntegral.d128_roundToIntegral(core));
    public Decimal128 NextUp() => new Decimal128(D128NextUpDown.d128_nextUp_ctxnull(core, null));
    public Decimal128 NextDown() => new Decimal128(D128NextUpDown.d128_nextDown_ctxnull(core, null));
    public Decimal128 ScaleB(int n) => new Decimal128(D128LogBScaleB.d128_scaleB_ctxnull(core, n, null));
    public Decimal128 Quantize(Decimal128 other) => new Decimal128(D128LogBScaleB.d128_quantize_tte(core, other.core));
    public bool SameQuantum(Decimal128 other) => D128LogBScaleB.d128_isSameQuantum(core, other.core);
    public int QuantumExponent() => D128LogBScaleB.d128_quantumInt_ctxnull(core, null);
    public Decimal128 StripTrailingZeros() => new Decimal128(D128StripTrailingZeros.d128_stripTrailingZeros(core, 99));

    // MARK: - Integer Conversion (WrapperLayer.md §4.8)
    //
    // Three separable concerns, kept distinct — and, unlike the old model, with no
    // *silent* conversion:
    //   (a) Range guard — `FitsInt64` / `FitsUInt64`: true iff finite and within the
    //       closed integer range under *any* rounding direction (rounding-independent,
    //       a range test only — it does not check integrality, so 3.7 "fits").
    //   (b) Fallible-exact — `ToInt64Exact()` / `ToUInt64Exact()`: yields the integer
    //       only when the value is an exact integer in range, else throws
    //       OverflowException. There is no truncating or clamping value-level form.
    //   (c) Directed / flag-tracking — the `Context.ToInt64(x)` receiver forms
    //       (unchanged); they round a fraction and track flags in the context.

    /// <summary>true iff this value is finite and lies in <c>[long.MinValue, long.MaxValue]</c>
    /// — the rounding-independent guarantee that a <c>long</c> conversion under any direction
    /// cannot overflow. A range test only; it does not check integrality (3.7 fits). NaN and
    /// infinity are false.</summary>
    public bool FitsInt64 => D128ToIntegral.d128_fitsInt64(core);

    /// <summary>true iff this value is finite, non-negative in value, and lies in
    /// <c>[0, ulong.MaxValue]</c>. <c>-0</c> fits (it converts to 0); a negative nonzero value
    /// does not. Like <see cref="FitsInt64"/>, a range test only — it does not check
    /// integrality. NaN and infinity are false.</summary>
    public bool FitsUInt64 => D128ToIntegral.d128_fitsUInt64(core);

    /// <summary>Converts to <c>long</c> only when this value is an <em>exact integer</em> in
    /// range; otherwise throws <see cref="OverflowException"/>. A fractional part, NaN, infinity,
    /// or out-of-range magnitude all throw — there is no truncation or clamping. To round a
    /// fraction, use a directed <c>Context.ToInt64(x)</c> form; to test range only, use
    /// <see cref="FitsInt64"/>.</summary>
    /// <exception cref="OverflowException">The value is not an exact integer in <c>long</c> range.</exception>
    public long ToInt64Exact()
    {
        // Integrality: x equals its own truncation. False for any fraction and for NaN;
        // infinity passes here but is rejected by the range guard.
        if ((!D128ArithCompare.d128_isEqual(core, D128ToIntegral.d128_roundToIntegralTowardZero(core))) || (!D128ToIntegral.d128_fitsInt64(core)))
        {
            throw new OverflowException("Decimal128 value is not an exact integer in Int64 range.");
        }
        // Integral and in range -> toward-zero extraction is exact.
        return D128ToIntegral.d128_toInt64TowardZero_ctxnull(core, null);
    }

    /// <summary>Converts to <c>ulong</c> only when this value is an <em>exact integer</em> in
    /// range; otherwise throws <see cref="OverflowException"/>. A fractional part, negative
    /// nonzero value, NaN, infinity, or out-of-range magnitude all throw — no truncation or
    /// clamping. <c>-0</c> converts to 0. To test range only, use <see cref="FitsUInt64"/>.</summary>
    /// <exception cref="OverflowException">The value is not an exact integer in <c>ulong</c> range.</exception>
    public ulong ToUInt64Exact()
    {
        if ((!D128ArithCompare.d128_isEqual(core, D128ToIntegral.d128_roundToIntegralTowardZero(core))) || (!D128ToIntegral.d128_fitsUInt64(core)))
        {
            throw new OverflowException("Decimal128 value is not an exact integer in UInt64 range.");
        }
        return D128ToIntegral.d128_toUInt64TowardZero_ctxnull(core, null);
    }

    // MARK: - Interchange Encodings (BID / DPD)

    /// <summary>This value's BID128 interchange encoding (128-bit IEEE 754).</summary>
    public UInt128 ToBid128() => D128CodecBid.d128_to_bid128(core).Value;

    /// <summary>Decodes a value from its BID128 interchange encoding (128-bit IEEE 754).</summary>
    public static Decimal128 FromBid128(UInt128 bid128) => new Decimal128(D128CodecBid.d128_from_bid128(new U128(bid128)));

    /// <summary>Decodes a value from its BID64 interchange encoding (64-bit IEEE 754
    /// decimal64). Every decimal64 value is a subset of decimal128, so this widening
    /// decode is exact — never rounding or signaling.</summary>
    public static Decimal128 FromBid64(ulong bid64) => new Decimal128(D128CodecBid.d128_from_bid64(bid64));

    /// <summary>This value's DPD128 interchange encoding (128-bit IEEE 754).</summary>
    public UInt128 ToDpd128() => D128CodecDpd.d128_to_dpd128(core).Value;

    /// <summary>Decodes a value from its DPD128 interchange encoding (128-bit IEEE 754).</summary>
    public static Decimal128 FromDpd128(UInt128 dpd128) => new Decimal128(D128CodecDpd.d128_from_dpd128(new U128(dpd128)));

    /// <summary>Decodes a value from its DPD64 interchange encoding (64-bit IEEE 754
    /// decimal64). Every decimal64 value is a subset of decimal128, so this widening
    /// decode is exact — never rounding or signaling.</summary>
    public static Decimal128 FromDpd64(ulong dpd64) => new Decimal128(D128CodecDpd.d128_from_dpd64(dpd64));
}

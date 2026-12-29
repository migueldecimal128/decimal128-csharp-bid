// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The public user-facing Decimal128 value type (CrossPlatformArchitecture.md §4.1).
// This is an immutable value-type struct wrapping the core's internal d128 representation.

using System;
using System.Runtime.CompilerServices;
using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// An IEEE 754-2019 decimal128 floating-point value.
/// <para><c>Decimal128</c> is the public face of the library: it wraps the internal engine value and
/// adapts it to the language's conventions.</para>
/// <para>The bare arithmetic operations (<c>+ - * /</c>) round ties-to-even with no flag tracking.
/// For an explicit rounding direction use the <c>Rounding</c> methods; to also record IEEE 754
/// exception flags use the <c>Context</c> methods.</para>
/// </summary>
public readonly struct Decimal128 : IEquatable<Decimal128>, IComparable<Decimal128>, IFormattable,
    ISpanFormattable, IUtf8SpanFormattable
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
    /// Creates a value exactly equal to the given integer.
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

    /// <summary>
    /// <c>n * 10^qExp</c>, with <c>n</c> the signed coefficient and <c>qExp</c> the quantum
    /// exponent: <c>FromInt64QExp(1234, -2)</c> is 12.34 with quantum 0.01. A
    /// <c>DECIMAL(p, s)</c> column gives <c>qExp = -s</c>. For a <c>qExp</c> in -6176..6111 the
    /// result is exact and keeps <c>qExp</c> as its quantum; outside that range it is
    /// <c>ScaleB</c> of <c>n</c>, ties to even, with no flag tracking. A zero <c>n</c> gives +0.
    /// For flag tracking and other rounding directions use <c>Context.FromInt64QExp</c>.
    /// </summary>
    public static Decimal128 FromInt64QExp(long n, int qExp) => new Decimal128(D128LogBScaleB.d128_fromInt64QExp_ctxnull(n, qExp, null));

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
    /// Parses a decimal string, returning a quiet NaN instead of throwing a
    /// <c>FormatException</c> when the text is not a valid decimal128 string. Rounds
    /// ties-to-even and raises no flags -- the only difference from <c>Parse</c> is that
    /// failure is reported in-band as a NaN rather than as a <c>FormatException</c>. For
    /// IEEE/GDAS parse semantics (rounding + flags) use <c>Context.ParseOrNaN</c>.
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
    /// <c>true</c> if this value is a quiet or signaling NaN.
    /// </summary>
    public bool IsNaN => d128.d128_isNaN(core);

    /// <summary>
    /// <c>true</c> if this value is a signaling NaN.
    /// </summary>
    public bool IsSignalingNaN => d128.d128_isSignaling(core);

    /// <summary>
    /// <c>true</c> if this value is finite (neither infinite nor NaN).
    /// </summary>
    public bool IsFinite => d128.d128_isFinite(core);

    /// <summary>
    /// <c>true</c> if this value is positive or negative infinity.
    /// </summary>
    public bool IsInfinity => d128.d128_isInfinite(core);

    /// <summary>
    /// <c>true</c> if this value is positive or negative zero.
    /// </summary>
    public bool IsZero => d128.d128_isZero(core);

    /// <summary>
    /// <c>true</c> if the sign of this value is negative. NaN and zero carry a sign like any other value.
    /// </summary>
    public bool IsNegative => d128.d128_isSignMinus(core);

    /// <summary>
    /// <c>true</c> if this value is in canonical encoding (always <c>true</c> for the library's
    /// internal representation).
    /// </summary>
    public bool IsCanonical => d128.d128_isCanonical(core);

    /// <summary>
    /// <c>true</c> if this value is finite, nonzero, and not subnormal.
    /// </summary>
    public bool IsNormal => d128.d128_isNormal(core);

    /// <summary>
    /// <c>true</c> if this value is finite, nonzero, and below the normal range (reduced
    /// precision).
    /// </summary>
    public bool IsSubnormal => d128.d128_isSubnormal(core);

    /// <summary>
    /// The IEEE 754 class of this value.
    /// </summary>
    public DecimalClass DecimalClass => (DecimalClass)d128.d128_ieeeClass(core);

    // MARK: - Formatting & ToString

    /// <summary>
    /// The GDAS "to-scientific-string" rendering (plain when the adjusted exponent allows,
    /// scientific otherwise) -- the form <c>BigDecimal.toString</c> and Python's
    /// <c>decimal.Decimal</c> produce.
    /// </summary>
    public override string ToString()
    {
        return D128Print.d128_format(core, D128Print.FORMAT_AUTO);
    }

    /// <summary>
    /// Renders this value in the given style.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        if (string.IsNullOrEmpty(format))
        {
            return ToString();
        }
        return D128Print.d128_format(core, formatStyle(format));
    }

    /// <summary>
    /// Writes the text <c>ToString(format)</c> returns into <paramref name="utf8Destination"/> as
    /// UTF-8 (ASCII) bytes, without allocating. Returns <c>false</c>, with
    /// <paramref name="bytesWritten"/> 0, when the text does not fit. The format strings are those of
    /// <c>ToString(string)</c>; <paramref name="provider"/> is ignored.
    /// </summary>
    [System.Runtime.CompilerServices.SkipLocalsInit]
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        // The text is rendered as UTF-16 (D128Print) and narrowed: it is all ASCII.
        Span<char> scratch = stackalloc char[D128Print.FORMAT_INTO_ROOM];
        int n = D128Print.d128_formatInto(scratch, core, formatStyle(format));
        if (n > utf8Destination.Length)
        {
            bytesWritten = 0;
            return false;
        }
        System.Text.Ascii.FromUtf16(scratch.Slice(0, n), utf8Destination, out bytesWritten);
        return true;
    }

    /// <summary>
    /// Writes the text <c>ToString(format)</c> returns into <paramref name="destination"/>, without
    /// allocating. Returns <c>false</c>, with <paramref name="charsWritten"/> 0, when the text does
    /// not fit. The format strings are those of <c>ToString(string)</c>;
    /// <paramref name="provider"/> is ignored.
    /// </summary>
    [System.Runtime.CompilerServices.SkipLocalsInit]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        int style = formatStyle(format);
        if (destination.Length >= D128Print.FORMAT_INTO_ROOM)
        {
            charsWritten = D128Print.d128_formatInto(destination, core, style);
            return true;
        }
        Span<char> scratch = stackalloc char[D128Print.FORMAT_INTO_ROOM];
        int n = D128Print.d128_formatInto(scratch, core, style);
        if (n > destination.Length)
        {
            charsWritten = 0;
            return false;
        }
        scratch.Slice(0, n).CopyTo(destination);
        charsWritten = n;
        return true;
    }

    // The FORMAT_* style a format string names (case-insensitive): empty, "g" or "auto";
    // "e" or "exp"; "eng"; "r" or "raw"; "IntelLibbid". Anything else throws FormatException.
    private static int formatStyle(ReadOnlySpan<char> format)
    {
        if (format.IsEmpty
            || format.Equals("g", StringComparison.OrdinalIgnoreCase)
            || format.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return D128Print.FORMAT_AUTO;
        }
        if (format.Equals("e", StringComparison.OrdinalIgnoreCase)
            || format.Equals("exp", StringComparison.OrdinalIgnoreCase))
        {
            return D128Print.FORMAT_EXPONENTIAL;
        }
        if (format.Equals("eng", StringComparison.OrdinalIgnoreCase))
        {
            return D128Print.FORMAT_ENGINEERING;
        }
        if (format.Equals("r", StringComparison.OrdinalIgnoreCase)
            || format.Equals("raw", StringComparison.OrdinalIgnoreCase))
        {
            return D128Print.FORMAT_COEFFICIENT_QEXP;
        }
        if (format.Equals("IntelLibbid", StringComparison.OrdinalIgnoreCase))
        {
            return D128Print.FORMAT_INTEL_LIBBID;
        }
        throw new FormatException($"The format string '{format.ToString()}' is not supported.");
    }

    // MARK: - Equatable & Comparable

    /// <summary>
    /// Key equality (WrapperLayer.md Section 4.2): <c>true</c> if the values are equal under IEEE
    /// rules, or if both are NaN. Every member of a cohort (<c>1.0</c>, <c>1.00</c>, <c>100E-2</c>)
    /// and both zeros are equal; every NaN, whatever its sign, payload or signaling bit, equals
    /// every NaN. Unlike <c>==</c>, this is reflexive, as <c>double.Equals</c> is; it differs from
    /// <c>==</c> on NaN alone.
    /// </summary>
    public bool Equals(Decimal128 other)
    {
        return D128ArithCompare.d128_isEqual(core, other.core)
            || (d128.d128_isNaN(core) && d128.d128_isNaN(other.core));
    }

    public override bool Equals(object? obj)
    {
        return obj is Decimal128 other && Equals(other);
    }

    /// <summary>
    /// A hash consistent with key equality: every member of a cohort (<c>1.0</c>, <c>1.00</c>,
    /// <c>100E-2</c>) and both zeros hash alike, and every NaN, whatever its sign, payload or
    /// signaling bit, hashes alike. The hash is over the canonical key (WrapperLayer.md Section
    /// 4.2), never over the stored words, and is a fixed function of the value, the same in every
    /// process.
    /// </summary>
    public override int GetHashCode()
    {
        ulong h = D128HashKey.d128_hash64(core);
        return (int)(h ^ (h >> 32));
    }

    /// <summary>
    /// Performs standard .NET IComparable comparison, treating NaN as less than any other value.
    /// </summary>
    public int CompareTo(Decimal128 other)
    {
        int code = D128ArithCompare.d128_cmp754Quiet(core, other.core);
        if (code == Comparison754.CMP754_UNORDERED)
        {
            bool thisNaN = d128.d128_isNaN(core);
            bool otherNaN = d128.d128_isNaN(other.core);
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

    /// <summary>
    /// The sum of the operands, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public static Decimal128 operator +(Decimal128 a, Decimal128 b) => a.Add(b);
    /// <summary>
    /// The difference of the operands, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public static Decimal128 operator -(Decimal128 a, Decimal128 b) => a.Subtract(b);
    /// <summary>
    /// The product of the operands, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public static Decimal128 operator *(Decimal128 a, Decimal128 b) => a.Multiply(b);
    /// <summary>
    /// The quotient of the operands, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public static Decimal128 operator /(Decimal128 a, Decimal128 b) => a.Divide(b);
    /// <summary>
    /// The truncating remainder of <c>a / b</c> -- quotient truncated toward zero (<c>RemainderTrunc</c>).
    /// </summary>
    public static Decimal128 operator %(Decimal128 a, Decimal128 b) => a.RemainderTrunc(b);
    /// <summary>
    /// Bit-level negation: the operand with its sign flipped. Never rounds and raises no flags.
    /// </summary>
    public static Decimal128 operator -(Decimal128 a) => a.Negate();
    /// <summary>
    /// The operand unchanged. Never rounds and raises no flags.
    /// </summary>
    public static Decimal128 operator +(Decimal128 a) => a;

    /// <summary>
    /// IEEE 754 equality: <c>+0 == -0</c>, and NaN compares unequal to everything, itself
    /// included. For an ordering that includes NaN and distinguishes cohorts, use
    /// <c>TotalOrdering</c>.
    /// </summary>
    public static bool operator ==(Decimal128 a, Decimal128 b) => a.Equal(b);
    public static bool operator !=(Decimal128 a, Decimal128 b) => !a.Equal(b);
    /// <summary>
    /// IEEE 754 less-than: <c>false</c> if either operand is NaN.
    /// </summary>
    public static bool operator <(Decimal128 a, Decimal128 b) => a.Less(b);
    public static bool operator >(Decimal128 a, Decimal128 b) => b.Less(a);
    public static bool operator <=(Decimal128 a, Decimal128 b) => a.LessOrEqual(b);
    public static bool operator >=(Decimal128 a, Decimal128 b) => b.LessOrEqual(a);

    // MARK: - Quiet IEEE Predicates

    /// <summary>
    /// <c>true</c> if <c>this == other</c> under IEEE rules (<c>+0 == -0</c>, NaN compares
    /// unequal).
    /// </summary>
    public bool Equal(Decimal128 other) => D128ArithCompare.d128_isEqual(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this != other</c> under IEEE rules (<c>true</c> if either operand is
    /// NaN).
    /// </summary>
    public bool NotEqual(Decimal128 other) => D128ArithCompare.d128_isNotEqual(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &lt; other</c> under IEEE rules (false if either is NaN).
    /// </summary>
    public bool Less(Decimal128 other) => D128ArithCompare.d128_isLess(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &lt;= other</c> under IEEE rules (false if either is NaN).
    /// </summary>
    public bool LessOrEqual(Decimal128 other) => D128ArithCompare.d128_isLessEqual(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &gt; other</c> under IEEE rules (false if either is NaN).
    /// </summary>
    public bool Greater(Decimal128 other) => D128ArithCompare.d128_isGreater(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &gt;= other</c> under IEEE rules (false if either is NaN).
    /// </summary>
    public bool GreaterOrEqual(Decimal128 other) => D128ArithCompare.d128_isGreaterEqual(core, other.core);
    /// <summary>
    /// <c>true</c> if either operand is NaN (so the two are not ordered).
    /// </summary>
    public bool IsUnordered(Decimal128 other) => D128ArithCompare.d128_isUnordered(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>NOT(this &gt; other)</c>: <c>this &lt;= other</c> or the two are
    /// unordered.
    /// </summary>
    public bool NotGreater(Decimal128 other) => D128ArithCompare.d128_isNotGreater(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>NOT(this &lt; other)</c>: <c>this &gt;= other</c> or the two are
    /// unordered.
    /// </summary>
    public bool NotLess(Decimal128 other) => D128ArithCompare.d128_isNotLess(core, other.core);
    /// <summary>
    /// <c>true</c> if neither operand is NaN (the two are ordered).
    /// </summary>
    public bool IsOrdered(Decimal128 other) => D128ArithCompare.d128_isOrdered(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &gt; other</c> or the two are unordered.
    /// </summary>
    public bool GreaterUnordered(Decimal128 other) => D128ArithCompare.d128_isGreaterUnordered(core, other.core);
    /// <summary>
    /// <c>true</c> if <c>this &lt; other</c> or the two are unordered.
    /// </summary>
    public bool LessUnordered(Decimal128 other) => D128ArithCompare.d128_isLessUnordered(core, other.core);

    /// <summary>
    /// The quiet IEEE 754 partial comparison of <c>this</c> to <c>other</c>. NaN operands yield
    /// <c>Unordered</c>; a signaling-NaN operand additionally raises <c>InvalidOperation</c> --
    /// use <c>Context.ComparePartial</c> to capture that flag.
    /// </summary>
    public DecimalComparison ComparePartial(Decimal128 other)
    {
        // DecimalComparison values match the CMP754_* codes 1:1 (LT=0/EQ=1/GT=2/UNORDERED=3).
        return (DecimalComparison)D128ArithCompare.d128_cmp754Quiet(core, other.core);
    }

    /// <summary>
    /// The lesser of <c>x</c> and <c>y</c>; NaN if either is NaN.
    /// </summary>
    public static Decimal128 Minimum(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimum(x.core, y.core));

    /// <summary>
    /// The greater of <c>x</c> and <c>y</c>; NaN if either is NaN.
    /// </summary>
    public static Decimal128 Maximum(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximum(x.core, y.core));

    /// <summary>
    /// The operand with the lesser magnitude (NaN if either is NaN).
    /// </summary>
    public static Decimal128 MinimumMagnitude(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumMagnitude(x.core, y.core));

    /// <summary>
    /// The operand with the greater magnitude (NaN if either is NaN).
    /// </summary>
    public static Decimal128 MaximumMagnitude(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumMagnitude(x.core, y.core));

    /// <summary>
    /// The lesser of <c>x</c> and <c>y</c>, ignoring a single NaN operand.
    /// </summary>
    public static Decimal128 MinimumNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumNumber(x.core, y.core));

    /// <summary>
    /// The greater of <c>x</c> and <c>y</c>, ignoring a single NaN operand.
    /// </summary>
    public static Decimal128 MaximumNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumNumber(x.core, y.core));

    /// <summary>
    /// The lesser-magnitude operand, ignoring a single NaN operand.
    /// </summary>
    public static Decimal128 MinimumMagnitudeNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_minimumMagnitudeNumber(x.core, y.core));

    /// <summary>
    /// The greater-magnitude operand, ignoring a single NaN operand.
    /// </summary>
    public static Decimal128 MaximumMagnitudeNumber(Decimal128 x, Decimal128 y) => new Decimal128(D128MinMax.d128_maximumMagnitudeNumber(x.core, y.core));

    // MARK: - Total-Order Comparison

    /// <summary>
    /// The IEEE 754 total-ordering comparison: a reflexive ordering over *all* values -- NaNs,
    /// signed zeros, and distinct cohorts included -- so it never returns <c>Unordered</c>.
    /// </summary>
    public DecimalComparison TotalOrdering(Decimal128 other)
    {
        return totalThreeWay(IsTotallyOrdered(other), other.IsTotallyOrdered(this));
    }

    /// <summary>
    /// Total ordering of magnitudes (signs ignored). Never <c>Unordered</c>.
    /// </summary>
    public DecimalComparison TotalMagnitudeOrdering(Decimal128 other)
    {
        return totalThreeWay(IsTotallyOrderedByMagnitude(other), other.IsTotallyOrderedByMagnitude(this));
    }

    /// <summary>
    /// The IEEE 754 total-ordering predicate: a single, reflexive ordering over *all* values
    /// including NaNs, signed zeros, and cohort members. Unlike <c>&lt;</c>, this never returns
    /// "unordered".
    /// </summary>
    public bool IsTotallyOrdered(Decimal128 other)
    {
        return D128TotalOrder.d128_isTotallyOrdered(core, other.core);
    }

    /// <summary>
    /// The magnitude form of <c>IsTotallyOrdered</c> (signs ignored).
    /// </summary>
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

    /// <summary>
    /// <c>this + other</c>, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public Decimal128 Add(Decimal128 other) => new Decimal128(D128ArithAdd.d128_add_tte(core, other.core));
    /// <summary>
    /// <c>this - other</c>, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public Decimal128 Subtract(Decimal128 other) => new Decimal128(D128ArithSub.d128_subtract_tte(core, other.core));
    /// <summary>
    /// <c>this * other</c>, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public Decimal128 Multiply(Decimal128 other) => new Decimal128(D128ArithMul.d128_multiply_tte(core, other.core));
    /// <summary>
    /// <c>this / other</c>, rounded ties-to-even, with no flag tracking.
    /// </summary>
    public Decimal128 Divide(Decimal128 other) => new Decimal128(D128ArithDiv.d128_divide_tte(core, other.core));
    /// <summary>
    /// Flips the sign of this value in place (bit-level negation).
    /// </summary>
    public Decimal128 Negate() => new Decimal128(D128NonComputational.d128_negate(core));
    /// <summary>
    /// The magnitude (absolute value).
    /// </summary>
    public Decimal128 Abs() => new Decimal128(D128NonComputational.d128_abs(core));

    /// <summary>
    /// A value with the magnitude of <c>value</c> and the sign of <c>sign</c> (IEEE <c>copySign</c>).
    /// </summary>
    public static Decimal128 CopySign(Decimal128 value, Decimal128 sign) =>
        // Matches IFloatingPointIeee754<T>.CopySign.
        new Decimal128(D128NonComputational.d128_copySign(value.core, sign.core));
    /// <summary>
    /// The square root, rounded ties-to-even.
    /// </summary>
    public Decimal128 Sqrt() => new Decimal128(D128Sqrt.d128_sqrt_tte(core));
    /// <summary>
    /// The reciprocal of the square root (<c>1/sqrt(x)</c>), rounded ties-to-even (IEEE 754
    /// <c>rSqrt</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 RSqrt() => new Decimal128(D128RSqrt.d128_rSqrt_tte(core));
    /// <summary>
    /// <c>sqrt(this^2 + y^2)</c> without intermediate overflow or underflow, rounded ties-to-even
    /// (IEEE 754 <c>hypot</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Hypot(Decimal128 y) => new Decimal128(D128Hypot.d128_hypot_tte(core, y.core));
    /// <summary>
    /// This value squared (<c>this * this</c>), rounded ties-to-even.
    /// </summary>
    public Decimal128 Square() => new Decimal128(D128ArithMul.d128_square_tte(core));
    /// <summary>
    /// <c>this + (a * b)</c> computed with a single rounding (ties-to-even).
    /// </summary>
    public Decimal128 FusedMultiplyAdd(Decimal128 a, Decimal128 b) => new Decimal128(D128ArithFma.d128_fma_tte(a.core, b.core, core));
    /// <summary>
    /// e raised to this value (<c>e^x</c>), rounded ties-to-even. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Exp() => new Decimal128(D128Exp.d128_exp_tte(core));
    /// <summary>
    /// 10 raised to this value (<c>10^x</c>), rounded ties-to-even. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Exp10() => new Decimal128(D128Exp.d128_exp10_tte(core));
    /// <summary>
    /// 2 raised to this value (<c>2^x</c>), rounded ties-to-even (IEEE 754 <c>exp2</c>). Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public Decimal128 Exp2() => new Decimal128(D128Exp.d128_exp2_tte(core));
    /// <summary>
    /// The natural logarithm (<c>ln x</c>), rounded ties-to-even. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Log() => new Decimal128(D128Log.d128_log_tte(core));
    /// <summary>
    /// The base-10 logarithm (<c>log10 x</c>), rounded ties-to-even. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Log10() => new Decimal128(D128Log.d128_log10_tte(core));
    /// <summary>
    /// The base-2 logarithm (<c>log2 x</c>), rounded ties-to-even (IEEE 754 <c>log2</c>). Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public Decimal128 Log2() => new Decimal128(D128Log.d128_log2_tte(core));
    /// <summary>
    /// The natural logarithm of one plus this value (<c>ln(1 + x)</c>), accurate for x near 0 where
    /// computing <c>Log</c> of <c>1 + x</c> would lose digits, rounded ties-to-even (IEEE 754
    /// <c>logp1</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Logp1() => new Decimal128(D128LogP1ExpM1.d128_logp1_tte(core));
    /// <summary>
    /// The base-2 logarithm of one plus this value (<c>log2(1 + x)</c>), rounded ties-to-even (IEEE
    /// 754 <c>log2p1</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Log2p1() => new Decimal128(D128LogP1ExpM1.d128_log2p1_tte(core));
    /// <summary>
    /// The base-10 logarithm of one plus this value (<c>log10(1 + x)</c>), rounded ties-to-even
    /// (IEEE 754 <c>log10p1</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Log10p1() => new Decimal128(D128LogP1ExpM1.d128_log10p1_tte(core));
    /// <summary>
    /// <c>e</c> raised to this value, minus one (<c>e^x - 1</c>), accurate for x near 0 where
    /// computing <c>exp(x) - 1</c> would cancel, rounded ties-to-even (IEEE 754 <c>expm1</c>).
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Expm1() => new Decimal128(D128LogP1ExpM1.d128_expm1_tte(core));
    /// <summary>
    /// 10 raised to this value, minus one (<c>10^x - 1</c>), rounded ties-to-even (IEEE 754
    /// <c>exp10m1</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Exp10m1() => new Decimal128(D128LogP1ExpM1.d128_exp10m1_tte(core));
    /// <summary>
    /// 2 raised to this value, minus one (<c>2^x - 1</c>), rounded ties-to-even (IEEE 754
    /// <c>exp2m1</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Exp2m1() => new Decimal128(D128LogP1ExpM1.d128_exp2m1_tte(core));
    /// <summary>
    /// This value raised to the decimal power <c>exponent</c> (<c>this^exponent</c>), rounded
    /// ties-to-even (IEEE 754 <c>pow</c>). A negative base with a non-integer exponent yields NaN
    /// (<c>InvalidOperation</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Pow(Decimal128 exponent) => new Decimal128(D128Pow.d128_pow_tte(core, exponent.core));
    /// <summary>
    /// This value raised to the decimal power <c>exponent</c> as <c>exp(exponent * log(this))</c>,
    /// rounded ties-to-even (IEEE 754 <c>powr</c>). A negative base, <c>powr(0, 0)</c>,
    /// <c>powr(inf, 0)</c> and <c>powr(1, inf)</c> yield NaN (<c>InvalidOperation</c>). Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public Decimal128 Powr(Decimal128 exponent) => new Decimal128(D128Powr.d128_powr_tte(core, exponent.core));
    /// <summary>
    /// This value raised to the integer power <c>n</c> (<c>this^n</c>), rounded ties-to-even (IEEE
    /// 754 <c>pown</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Pown(int n) => new Decimal128(D128Pown.d128_pown_tte(core, n));
    /// <summary>
    /// The <c>n</c>th root of this value (<c>this^(1/n)</c>), rounded ties-to-even (IEEE 754
    /// <c>rootn</c>). An even-degree root of a negative value yields NaN (<c>InvalidOperation</c>);
    /// <c>n</c> must be non-zero. Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Rootn(int n) => new Decimal128(D128Rootn.d128_rootn_tte(core, n));
    /// <summary>
    /// <c>(1 + this)</c> raised to the integer power <c>n</c> (IEEE 754 <c>compound</c>),
    /// rounded ties-to-even -- the compound growth of a rate <c>this</c> over <c>n</c> periods.
    /// <c>this</c> must be &gt;= -1 (else NaN, <c>InvalidOperation</c>).
    /// </summary>
    public Decimal128 Compound(int n) => new Decimal128(D128Compound.d128_compound_tte(core, n));
    /// <summary>
    /// The hyperbolic sine of this value (<c>sinh x</c>), rounded ties-to-even (IEEE 754
    /// <c>sinh</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Sinh() => new Decimal128(D128Hyperbolic.d128_sinh_tte(core));
    /// <summary>
    /// The hyperbolic cosine of this value (<c>cosh x</c>), rounded ties-to-even (IEEE 754
    /// <c>cosh</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Cosh() => new Decimal128(D128Hyperbolic.d128_cosh_tte(core));
    /// <summary>
    /// The hyperbolic tangent of this value (<c>tanh x</c>), rounded ties-to-even (IEEE 754
    /// <c>tanh</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Tanh() => new Decimal128(D128Hyperbolic.d128_tanh_tte(core));
    /// <summary>
    /// The inverse hyperbolic sine of this value (<c>asinh x</c>), rounded ties-to-even (IEEE 754
    /// <c>asinh</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Asinh() => new Decimal128(D128Hyperbolic.d128_asinh_tte(core));
    /// <summary>
    /// The inverse hyperbolic cosine of this value (<c>acosh x</c>), rounded ties-to-even (IEEE 754
    /// <c>acosh</c>). An argument below 1 yields NaN (<c>InvalidOperation</c>). Correctly rounded
    /// in every rounding direction.
    /// </summary>
    public Decimal128 Acosh() => new Decimal128(D128Hyperbolic.d128_acosh_tte(core));
    /// <summary>
    /// The inverse hyperbolic tangent of this value (<c>atanh x</c>), rounded ties-to-even (IEEE
    /// 754 <c>atanh</c>). An argument of magnitude above 1 yields NaN (<c>InvalidOperation</c>);
    /// <c>atanh(+-1)</c> is <c>+-inf</c> (<c>DivisionByZero</c>). Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Atanh() => new Decimal128(D128Hyperbolic.d128_atanh_tte(core));
    /// <summary>
    /// The sine of this value in radians (<c>sin x</c>), rounded ties-to-even (IEEE 754
    /// <c>sin</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Sin() => new Decimal128(D128Trig.d128_sin_tte(core));
    /// <summary>
    /// The cosine of this value in radians (<c>cos x</c>), rounded ties-to-even (IEEE 754
    /// <c>cos</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Cos() => new Decimal128(D128Trig.d128_cos_tte(core));
    /// <summary>
    /// The tangent of this value in radians (<c>tan x</c>), rounded ties-to-even (IEEE 754
    /// <c>tan</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Tan() => new Decimal128(D128Trig.d128_tan_tte(core));
    /// <summary>
    /// The sine of pi times this value (<c>sin(pi x)</c>), rounded ties-to-even (IEEE 754
    /// <c>sinPi</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 SinPi() => new Decimal128(D128TrigPi.d128_sinPi_tte(core));
    /// <summary>
    /// The cosine of pi times this value (<c>cos(pi x)</c>), rounded ties-to-even (IEEE 754
    /// <c>cosPi</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 CosPi() => new Decimal128(D128TrigPi.d128_cosPi_tte(core));
    /// <summary>
    /// The tangent of pi times this value (<c>tan(pi x)</c>), rounded ties-to-even (IEEE 754
    /// <c>tanPi</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 TanPi() => new Decimal128(D128TrigPi.d128_tanPi_tte(core));
    /// <summary>
    /// The arcsine of this value in radians (<c>asin x</c>), rounded ties-to-even (IEEE 754
    /// <c>asin</c>). An argument of magnitude above 1 yields NaN (<c>InvalidOperation</c>).
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Asin() => new Decimal128(D128InverseTrig.d128_asin_tte(core));
    /// <summary>
    /// The arccosine of this value in radians (<c>acos x</c>), rounded ties-to-even (IEEE 754
    /// <c>acos</c>). An argument of magnitude above 1 yields NaN (<c>InvalidOperation</c>).
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Acos() => new Decimal128(D128InverseTrig.d128_acos_tte(core));
    /// <summary>
    /// The arctangent of this value in radians (<c>atan x</c>), rounded ties-to-even (IEEE 754
    /// <c>atan</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Atan() => new Decimal128(D128InverseTrig.d128_atan_tte(core));
    /// <summary>
    /// The arcsine of this value in half-revolutions (<c>asin(x) / pi</c>), rounded ties-to-even
    /// (IEEE 754 <c>asinPi</c>). An argument of magnitude above 1 yields NaN
    /// (<c>InvalidOperation</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 AsinPi() => new Decimal128(D128InverseTrig.d128_asinPi_tte(core));
    /// <summary>
    /// The arccosine of this value in half-revolutions (<c>acos(x) / pi</c>), rounded ties-to-even
    /// (IEEE 754 <c>acosPi</c>). An argument of magnitude above 1 yields NaN
    /// (<c>InvalidOperation</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 AcosPi() => new Decimal128(D128InverseTrig.d128_acosPi_tte(core));
    /// <summary>
    /// The arctangent of this value in half-revolutions (<c>atan(x) / pi</c>), rounded ties-to-even
    /// (IEEE 754 <c>atanPi</c>). Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 AtanPi() => new Decimal128(D128InverseTrig.d128_atanPi_tte(core));
    /// <summary>
    /// The angle of the point (<paramref name="x"/>, this value) in radians (<c>atan2(y, x)</c>, y
    /// being this value), rounded ties-to-even (IEEE 754 <c>atan2</c>). Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Atan2(Decimal128 x) => new Decimal128(D128InverseTrig.d128_atan2_tte(core, x.core));
    /// <summary>
    /// The angle of the point (<paramref name="x"/>, this value) in half-revolutions (<c>atan2(y,
    /// x) / pi</c>, y being this value), rounded ties-to-even (IEEE 754 <c>atan2Pi</c>). Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public Decimal128 Atan2Pi(Decimal128 x) => new Decimal128(D128InverseTrig.d128_atan2Pi_tte(core, x.core));
    /// <summary>
    /// The truncating remainder of <c>this / other</c> -- quotient truncated toward zero (fmod
    /// / C <c>%</c> semantics).
    /// </summary>
    public Decimal128 RemainderTrunc(Decimal128 other) => new Decimal128(D128ArithDiv.d128_remainderTrunc(core, other.core));
    /// <summary>
    /// The IEEE 754 near remainder of <c>this / other</c> -- quotient rounded to nearest, ties
    /// to even.
    /// </summary>
    public Decimal128 RemainderNear(Decimal128 other) => new Decimal128(D128ArithDiv.d128_remainderNear(core, other.core));
    /// <summary>
    /// The integer part of <c>this / other</c>, truncated toward zero (IEEE 754
    /// <c>divideInteger</c> / GDAS divide-integer), rounded ties-to-even.
    /// </summary>
    public Decimal128 IntegerDivide(Decimal128 other) => new Decimal128(D128ArithDiv.d128_divideInteger(core, other.core));
    /// <summary>
    /// The adjusted (scientific) exponent of this value as a <c>Decimal128</c> (IEEE 754
    /// <c>logB</c>): <c>floor(log10|this|)</c> for finite nonzero values, <c>-inf</c> for zero,
    /// <c>+inf</c> for infinity, NaN for NaN.
    /// </summary>
    public Decimal128 ILogB() => new Decimal128(D128LogBScaleB.d128_logB_ctxnull(core, null));

    // MARK: - Quantum & Rounding Methods

    /// <summary>
    /// This value rounded to an integral (no fractional digits), ties-to-even, quiet -- raises
    /// no flags. For a different direction use a <c>Rounding</c> value's
    /// <c>RoundToIntegral</c>; for flag tracking use <c>Context.RoundToIntegral</c>.
    /// </summary>
    public Decimal128 RoundToIntegral() => new Decimal128(D128ToIntegral.d128_roundToIntegral(core));
    /// <summary>
    /// The least representable value greater than this one (IEEE <c>nextUp</c>).
    /// </summary>
    public Decimal128 NextUp() => new Decimal128(D128NextUpDown.d128_nextUp_ctxnull(core, null));
    /// <summary>
    /// The greatest representable value less than this one (IEEE <c>nextDown</c>).
    /// </summary>
    public Decimal128 NextDown() => new Decimal128(D128NextUpDown.d128_nextDown_ctxnull(core, null));
    /// <summary>
    /// This value multiplied by <c>10^n</c> by adjusting the exponent (IEEE <c>scaleB</c>),
    /// without changing the coefficient when it stays in range.
    /// </summary>
    public Decimal128 ScaleB(int n) => new Decimal128(D128LogBScaleB.d128_scaleB_ctxnull(core, n, null));
    /// <summary>
    /// This value re-expressed to have the same quantum (exponent) as <c>other</c>, rounding
    /// the coefficient as needed (IEEE <c>quantize</c>).
    /// </summary>
    public Decimal128 Quantize(Decimal128 other) => new Decimal128(D128LogBScaleB.d128_quantize_tte(core, other.core));
    /// <summary>
    /// <c>true</c> if this value and <c>other</c> already share the same quantum (exponent).
    /// </summary>
    public bool SameQuantum(Decimal128 other) => D128LogBScaleB.d128_isSameQuantum(core, other.core);
    /// <summary>
    /// This value's quantum exponent <c>q</c> (its quantum is <c>1 * 10^q</c>), with no flag
    /// tracking. NaN/infinite operands return an unspecified sentinel; use
    /// <c>Context.QuantumExponent</c> to capture <c>InvalidOperation</c>.
    /// </summary>
    public int QuantumExponent() => D128LogBScaleB.d128_quantumInt_ctxnull(core, null);
    /// <summary>
    /// This value with all trailing decimal zeros removed from the coefficient (exponent raised
    /// to match), preserving the numeric value (IEEE 754 <c>stripTrailingZeros</c>). Zeros
    /// collapse to canonical <c>0E+0</c>.
    /// </summary>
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

    /// <summary>
    /// <c>true</c> if this value is finite and lies in <c>long.MinValue...long.MaxValue</c> --
    /// the rounding-independent guarantee that an <c>long</c> conversion under any direction
    /// cannot overflow. This is a *range* test only; it does not check integrality (<c>3.7</c>
    /// fits). NaN and infinity are <c>false</c>.
    /// </summary>
    public bool FitsInt64 => D128ToIntegral.d128_fitsInt64(core);

    /// <summary>
    /// <c>true</c> if this value is finite, non-negative in value, and lies in
    /// <c>0...ulong.MaxValue</c>. <c>-0</c> fits (it converts to <c>0</c>); a negative nonzero
    /// value does not. Like <c>FitsInt64</c>, a range test only -- it does not check
    /// integrality. NaN and infinity are <c>false</c>.
    /// </summary>
    public bool FitsUInt64 => D128ToIntegral.d128_fitsUInt64(core);

    /// <summary>
    /// Converts the value to <c>long</c> only when it is an *exact integer* in range, throwing
    /// an <c>OverflowException</c> otherwise. A fractional part, NaN, infinity, or out-of-range
    /// magnitude all throw an <c>OverflowException</c> -- there is no truncation or clamping.
    /// To round a fraction, use a directed <c>Rounding</c>/<c>Context</c> form; to test range
    /// only, use <c>FitsInt64</c>.
    /// </summary>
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

    /// <summary>
    /// Converts the value to <c>ulong</c> only when it is an *exact integer* in range, throwing
    /// an <c>OverflowException</c> otherwise. A fractional part, negative nonzero value, NaN,
    /// infinity, or out-of-range magnitude all throw an <c>OverflowException</c> -- no
    /// truncation or clamping. <c>-0</c> converts to <c>0</c>. To test range only, use
    /// <c>FitsUInt64</c>.
    /// </summary>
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

    /// <summary>
    /// Decodes a value from its BID64 interchange encoding (64-bit IEEE 754 decimal64). Every
    /// decimal64 value is a subset of decimal128, so this widening decode is exact -- never
    /// rounding or signaling.
    /// </summary>
    public static Decimal128 FromBid64(ulong bid64) => new Decimal128(D128CodecBid.d128_from_bid64(bid64));

    /// <summary>This value's DPD128 interchange encoding (128-bit IEEE 754).</summary>
    public UInt128 ToDpd128() => D128CodecDpd.d128_to_dpd128(core).Value;

    /// <summary>Decodes a value from its DPD128 interchange encoding (128-bit IEEE 754).</summary>
    public static Decimal128 FromDpd128(UInt128 dpd128) => new Decimal128(D128CodecDpd.d128_from_dpd128(new U128(dpd128)));

    /// <summary>
    /// Decodes a value from its DPD64 interchange encoding (64-bit IEEE 754 decimal64). Every
    /// decimal64 value is a subset of decimal128, so this widening decode is exact -- never
    /// rounding or signaling.
    /// </summary>
    public static Decimal128 FromDpd64(ulong dpd64) => new Decimal128(D128CodecDpd.d128_from_dpd64(dpd64));
}

// The public user-facing IEEE 754 arithmetic context: a rounding direction
// plus an accumulating set of raised exception flags.

using System;
using System.Runtime.CompilerServices;
using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// Represents an IEEE 754 arithmetic context.
/// </summary>
public class Context
{
    private Rounding rounding;
    internal readonly context core;

    /// <summary>
    /// Initializes a new context rounding ties-to-even with an empty flag set.
    /// </summary>
    public Context() : this(Rounding.TiesToEven)
    {
    }

    /// <summary>
    /// Initializes a new context with the given rounding direction and an empty flag set.
    /// </summary>
    public Context(Rounding r)
    {
        this.rounding = r;
        this.core = context.newContextRound((Round)r);
    }

    /// <summary>
    /// Gets or sets the context's current rounding direction.
    /// </summary>
    public Rounding Rounding
    {
        get => rounding;
        set
        {
            rounding = value;
            // shares the underlying flags reference across rounding changes
            core.withRounding((Round)value);
        }
    }

    /// <summary>
    /// Gets the exception flags raised so far through this context.
    /// </summary>
    public DecimalFlags RaisedFlags => (DecimalFlags)core.exceptionFlagsInt();

    /// <summary>
    /// Resets the accumulated flags to empty, keeping the current rounding direction.
    /// </summary>
    public void ClearFlags()
    {
        core.flags.clearAll();
    }

    /// <summary>
    /// Parses a decimal string the IEEE 754 / GDAS way.
    /// </summary>
    public Decimal128 ParseOrNaN(string text)
    {
        var (d, ok) = D128Parse.d128_parse_ctx(text, core);
        if (ok)
        {
            return new Decimal128(d);
        }
        return Decimal128.NaN;
    }

    // --- arithmetic on the context (modifier-as-receiver) ---

    public Decimal128 Add(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithAdd.d128_add_ctx(a.core, b.core, core));
    }

    public Decimal128 Subtract(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithSub.d128_subtract_ctx(a.core, b.core, core));
    }

    public Decimal128 Multiply(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithMul.d128_multiply_ctx(a.core, b.core, core));
    }

    public Decimal128 Divide(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_divide_ctx(a.core, b.core, core));
    }

    public Decimal128 Sqrt(Decimal128 x)
    {
        return new Decimal128(D128Sqrt.d128_sqrt_ctx(x.core, core));
    }

    /// <summary>x squared (x * x), flag-tracked through this context.</summary>
    public Decimal128 Square(Decimal128 x)
    {
        return new Decimal128(D128ArithMul.d128_square_ctx(x.core, core));
    }

    /// <summary>x raised to a decimal power y (IEEE 754-2019 §9.2 pow).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Pow(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Pow.d128_pow_ctx(x.core, y.core, core));
    }

    /// <summary>x raised to a signed integer power n (IEEE 754-2019 §9.2 pown).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Pow(Decimal128 x, int n)
    {
        return new Decimal128(D128Pown.d128_pown_ctx(x.core, n, core));
    }

    /// <summary>The n-th root x^(1/n) for integer n != 0 (IEEE 754-2019 §9.2 rootn).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 RootN(Decimal128 x, int n)
    {
        return new Decimal128(D128Rootn.d128_rootn_ctx(x.core, n, core));
    }

    /// <summary>(1 + x) raised to the integer power n (IEEE 754-2019 §9.2 compound).</summary>
    public Decimal128 Compound(Decimal128 x, int n)
    {
        return new Decimal128(D128Compound.d128_compound_ctx(x.core, n, core));
    }

    /// <summary>e raised to x (IEEE 754-2019 §9 exp).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Exp(Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp_ctx(x.core, core));
    }

    /// <summary>10 raised to x (IEEE 754-2019 §9 exp10).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Exp10(Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp10_ctx(x.core, core));
    }

    /// <summary>Natural log of x (IEEE 754-2019 §9 log).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Ln(Decimal128 x)
    {
        return new Decimal128(D128Log.d128_ln_ctx(x.core, core));
    }

    /// <summary>Base-10 log of x (IEEE 754-2019 §9 log10).
    /// Correctly rounded, except that for arguments very close to 1 (for <c>exp</c>
    /// and <c>exp10</c>, very close to 0) the result can be 1 ulp off, almost always in
    /// a directed rounding mode (CrossPlatformArchitecture.md, “Transcendental
    /// accuracy”).</summary>
    public Decimal128 Log10(Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log10_ctx(x.core, core));
    }

    /// <summary><c>ln(1 + x)</c>, flag-tracked through this context.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 LnP1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_lnp1_ctx(x.core, core));
    }

    /// <summary><c>log2(1 + x)</c>, flag-tracked through this context.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Log2P1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log2p1_ctx(x.core, core));
    }

    /// <summary><c>log10(1 + x)</c>, flag-tracked through this context.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Log10P1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log10p1_ctx(x.core, core));
    }

    /// <summary><c>e^x − 1</c>, flag-tracked through this context.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 ExpM1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_expm1_ctx(x.core, core));
    }

    /// <summary><c>10^x − 1</c>, flag-tracked through this context.
    /// Correctly rounded, except that a result very close to a rounding boundary
    /// can be 1 ulp off in a directed rounding mode (CrossPlatformArchitecture.md,
    /// “Transcendental accuracy”).</summary>
    public Decimal128 Exp10M1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp10m1_ctx(x.core, core));
    }

    public Decimal128 FusedMultiplyAdd(Decimal128 a, Decimal128 b, Decimal128 addend)
    {
        return new Decimal128(D128ArithFma.d128_fma_ctx(a.core, b.core, addend.core, core));
    }

    public Decimal128 RoundToIntegral(Decimal128 x)
    {
        return new Decimal128(D128ToIntegral.d128_roundToIntegralSignalInexact(x.core, core));
    }

    public Decimal128 ScaleB(Decimal128 x, int n)
    {
        return new Decimal128(D128LogBScaleB.d128_scaleB_ctxnull(x.core, n, core));
    }

    public Decimal128 Quantize(Decimal128 x, Decimal128 other)
    {
        return new Decimal128(D128LogBScaleB.d128_quantize_ctx(x.core, other.core, core));
    }

    public int QuantumExponent(Decimal128 x)
    {
        return D128LogBScaleB.d128_quantumInt_ctxnull(x.core, core);
    }

    public Decimal128 StripTrailingZeros(Decimal128 x)
    {
        return new Decimal128(D128StripTrailingZeros.d128_stripTrailingZeros_ctx(x.core, 99, core));
    }

    public Decimal128 RemainderTrunc(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_remainderTrunc_ctx(a.core, b.core, core));
    }

    public Decimal128 RemainderNear(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_remainderNear_ctx(a.core, b.core, core));
    }

    public Decimal128 IntegerDivide(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_divideInteger_ctx(a.core, b.core, core));
    }

    public Decimal128 ILogB(Decimal128 x)
    {
        return new Decimal128(D128LogBScaleB.d128_logB_ctxnull(x.core, core));
    }

    // --- minimum / maximum "number" forms (flag-raising on signaling NaN) ---

    public Decimal128 MinimumNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumNumber_ctx(x.core, y.core, core));
    }

    public Decimal128 MaximumNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximumNumber_ctx(x.core, y.core, core));
    }

    public Decimal128 MinimumMagnitudeNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumMagnitudeNumber_ctx(x.core, y.core, core));
    }

    public Decimal128 MaximumMagnitudeNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximumMagnitudeNumber_ctx(x.core, y.core, core));
    }

    // --- minimum / maximum propagating forms (flag-tracking) ---
    //
    // These are the flag-tracking propagating forms. On a signaling NaN they
    // raise invalidOperation into this context and return a quieted NaN,
    // identically to the "Number" forms above; the two families differ only in
    // QUIET-NaN handling (propagate the NaN vs. return the other operand). The
    // flag-free static forms live on Decimal128 (Decimal128.Minimum, etc.), so
    // these instance methods on Context do not collide with them.

    public Decimal128 Minimum(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimum_ctx(x.core, y.core, core));
    }

    public Decimal128 Maximum(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximum_ctx(x.core, y.core, core));
    }

    public Decimal128 MinimumMagnitude(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumMagnitude_ctx(x.core, y.core, core));
    }

    public Decimal128 MaximumMagnitude(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximumMagnitude_ctx(x.core, y.core, core));
    }

    // --- comparisons and conversions ---

    public DecimalComparison ComparePartial(Decimal128 a, Decimal128 b)
    {
        int code = D128ArithCompare.d128_comparePartial_ctx(a.core, b.core, core);
        return comparisonFromCode(code);
    }

    public DecimalComparison ComparePartialSignaling(Decimal128 a, Decimal128 b)
    {
        int code = D128ArithCompare.d128_comparePartialSignaling_ctx(a.core, b.core, core);
        return comparisonFromCode(code);
    }

    public bool EqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isEqualSignaling_ctx(a.core, b.core, core);
    public bool NotEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotEqualSignaling_ctx(a.core, b.core, core);
    public bool LessSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessSignaling_ctx(a.core, b.core, core);
    public bool LessOrEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessEqualSignaling_ctx(a.core, b.core, core);
    public bool GreaterSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterSignaling_ctx(a.core, b.core, core);
    public bool GreaterOrEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterEqualSignaling_ctx(a.core, b.core, core);
    public bool IsUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isUnorderedSignaling_ctx(a.core, b.core, core);
    public bool NotGreaterSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotGreaterSignaling_ctx(a.core, b.core, core);
    public bool NotLessSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotLessSignaling_ctx(a.core, b.core, core);
    public bool IsOrderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isOrderedSignaling_ctx(a.core, b.core, core);
    public bool GreaterUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterUnorderedSignaling_ctx(a.core, b.core, core);
    public bool LessUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessUnorderedSignaling_ctx(a.core, b.core, core);

    private static DecimalComparison comparisonFromCode(int code)
    {
        // DecimalComparison values match the CMP754_* codes 1:1 (LT=0/EQ=1/GT=2/UNORDERED=3).
        return (DecimalComparison)code;
    }

    public long ToInt64(Decimal128 x)
    {
        return toInt64Mode_ctxnull(x, Rounding, core, false);
    }

    public long ToInt64Exact(Decimal128 x)
    {
        return toInt64Mode_ctxnull(x, Rounding, core, true);
    }

    private static long toInt64Mode_ctxnull(Decimal128 x, Rounding r, context ctx, bool exact)
    {
        if (exact)
        {
            return r switch
            {
                Rounding.TiesToEven => D128ToIntegral.d128_toInt64TiesToEvenSignalInexact_ctxnull(x.core, ctx),
                Rounding.TiesToAway => D128ToIntegral.d128_toInt64TiesToAwaySignalInexact_ctxnull(x.core, ctx),
                Rounding.TowardZero => D128ToIntegral.d128_toInt64TowardZeroSignalInexact_ctxnull(x.core, ctx),
                Rounding.TowardPositive => D128ToIntegral.d128_toInt64TowardPositiveSignalInexact_ctxnull(x.core, ctx),
                _ => D128ToIntegral.d128_toInt64TowardNegativeSignalInexact_ctxnull(x.core, ctx)
            };
        }
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toInt64TiesToEven_ctxnull(x.core, ctx),
            Rounding.TiesToAway => D128ToIntegral.d128_toInt64TiesToAway_ctxnull(x.core, ctx),
            Rounding.TowardZero => D128ToIntegral.d128_toInt64TowardZero_ctxnull(x.core, ctx),
            Rounding.TowardPositive => D128ToIntegral.d128_toInt64TowardPositive_ctxnull(x.core, ctx),
            _ => D128ToIntegral.d128_toInt64TowardNegative_ctxnull(x.core, ctx)
        };
    }

    public ulong ToUInt64(Decimal128 x)
    {
        return toUInt64Mode_ctxnull(x, Rounding, core, false);
    }

    public ulong ToUInt64Exact(Decimal128 x)
    {
        return toUInt64Mode_ctxnull(x, Rounding, core, true);
    }

    private static ulong toUInt64Mode_ctxnull(Decimal128 x, Rounding r, context ctx, bool exact)
    {
        if (exact)
        {
            return r switch
            {
                Rounding.TiesToEven => D128ToIntegral.d128_toUInt64TiesToEvenSignalInexact_ctxnull(x.core, ctx),
                Rounding.TiesToAway => D128ToIntegral.d128_toUInt64TiesToAwaySignalInexact_ctxnull(x.core, ctx),
                Rounding.TowardZero => D128ToIntegral.d128_toUInt64TowardZeroSignalInexact_ctxnull(x.core, ctx),
                Rounding.TowardPositive => D128ToIntegral.d128_toUInt64TowardPositiveSignalInexact_ctxnull(x.core, ctx),
                _ => D128ToIntegral.d128_toUInt64TowardNegativeSignalInexact_ctxnull(x.core, ctx)
            };
        }
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toUInt64TiesToEven_ctxnull(x.core, ctx),
            Rounding.TiesToAway => D128ToIntegral.d128_toUInt64TiesToAway_ctxnull(x.core, ctx),
            Rounding.TowardZero => D128ToIntegral.d128_toUInt64TowardZero_ctxnull(x.core, ctx),
            Rounding.TowardPositive => D128ToIntegral.d128_toUInt64TowardPositive_ctxnull(x.core, ctx),
            _ => D128ToIntegral.d128_toUInt64TowardNegative_ctxnull(x.core, ctx)
        };
    }
}

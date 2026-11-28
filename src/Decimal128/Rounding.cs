// Extension methods for the public Rounding enum to support modifier-as-receiver arithmetic.

using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// The members of <see cref="Rounding"/>: a C# enum cannot declare methods, so its
/// modifier-as-receiver arithmetic lives here as extension methods.
/// </summary>
public static class RoundingExtensions
{
    internal static Round Core(this Rounding r) => (Round)r;

    /// <summary>
    /// <c>a + b</c>, rounded in this direction.
    /// </summary>
    public static Decimal128 Add(this Rounding r, Decimal128 a, Decimal128 b)
    {
        return new Decimal128(d128.d128_add_rnd(a.core, b.core, r.Core()));
    }

    /// <summary>
    /// <c>a - b</c>, rounded in this direction.
    /// </summary>
    public static Decimal128 Subtract(this Rounding r, Decimal128 a, Decimal128 b)
    {
        return new Decimal128(d128.d128_subtract_rnd(a.core, b.core, r.Core()));
    }

    /// <summary>
    /// <c>a * b</c>, rounded in this direction.
    /// </summary>
    public static Decimal128 Multiply(this Rounding r, Decimal128 a, Decimal128 b)
    {
        return new Decimal128(d128.d128_multiply_rnd(a.core, b.core, r.Core()));
    }

    /// <summary>
    /// <c>a / b</c>, rounded in this direction.
    /// </summary>
    public static Decimal128 Divide(this Rounding r, Decimal128 a, Decimal128 b)
    {
        return new Decimal128(d128.d128_divide_rnd(a.core, b.core, r.Core()));
    }

    /// <summary>
    /// <c>x</c> re-expressed to share <c>other</c>'s quantum (IEEE <c>quantize</c>), rounding
    /// the coefficient in this direction. Quiet -- raises no flags.
    /// </summary>
    public static Decimal128 Quantize(this Rounding r, Decimal128 x, Decimal128 other)
    {
        return new Decimal128(D128LogBScaleB.d128_quantize_rnd(x.core, other.core, r.Core()));
    }

    /// <summary>
    /// <c>x</c> rounded to an integral (no fractional digits) in this direction. Quiet --
    /// raises no flags.
    /// </summary>
    public static Decimal128 RoundToIntegral(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128ToIntegral.d128_roundToIntegral_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// Converts <c>x</c> to <c>long</c>, discarding any fraction in this direction, with no
    /// flag tracking. A NaN/infinite/out-of-range operand returns an unspecified sentinel.
    /// </summary>
    public static long ToInt64(this Rounding r, Decimal128 x)
    {
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toInt64TiesToEven_ctxnull(x.core, null),
            Rounding.TiesToAway => D128ToIntegral.d128_toInt64TiesToAway_ctxnull(x.core, null),
            Rounding.TowardZero => D128ToIntegral.d128_toInt64TowardZero_ctxnull(x.core, null),
            Rounding.TowardPositive => D128ToIntegral.d128_toInt64TowardPositive_ctxnull(x.core, null),
            Rounding.TowardNegative => D128ToIntegral.d128_toInt64TowardNegative_ctxnull(x.core, null),
            _ => D128ToIntegral.d128_toInt64_rnd_ctxnull(x.core, r.Core(), null)
        };
    }

    /// <summary>
    /// Like <c>ToInt64</c>, but the signaling form (IEEE convertToIntegerExact). Without a
    /// context there is no sink, so the <c>Inexact</c> signal is dropped; use
    /// <c>Context.ToInt64Exact</c> to capture it.
    /// </summary>
    public static long ToInt64SignalingInexact(this Rounding r, Decimal128 x)
    {
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toInt64TiesToEvenSignalInexact_ctxnull(x.core, null),
            Rounding.TiesToAway => D128ToIntegral.d128_toInt64TiesToAwaySignalInexact_ctxnull(x.core, null),
            Rounding.TowardZero => D128ToIntegral.d128_toInt64TowardZeroSignalInexact_ctxnull(x.core, null),
            Rounding.TowardPositive => D128ToIntegral.d128_toInt64TowardPositiveSignalInexact_ctxnull(x.core, null),
            Rounding.TowardNegative => D128ToIntegral.d128_toInt64TowardNegativeSignalInexact_ctxnull(x.core, null),
            _ => D128ToIntegral.d128_toInt64SignalInexact_rnd_ctxnull(x.core, r.Core(), null)
        };
    }

    /// <summary>
    /// Converts <c>x</c> to <c>ulong</c>, discarding any fraction in this direction, with no
    /// flag tracking. A NaN/infinite/negative/out-of-range operand returns an unspecified
    /// sentinel (<c>0</c>); guard with <c>x.FitsUInt64</c> if that matters.
    /// </summary>
    public static ulong ToUInt64(this Rounding r, Decimal128 x)
    {
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toUInt64TiesToEven_ctxnull(x.core, null),
            Rounding.TiesToAway => D128ToIntegral.d128_toUInt64TiesToAway_ctxnull(x.core, null),
            Rounding.TowardZero => D128ToIntegral.d128_toUInt64TowardZero_ctxnull(x.core, null),
            Rounding.TowardPositive => D128ToIntegral.d128_toUInt64TowardPositive_ctxnull(x.core, null),
            Rounding.TowardNegative => D128ToIntegral.d128_toUInt64TowardNegative_ctxnull(x.core, null),
            _ => D128ToIntegral.d128_toUInt64_rnd_ctxnull(x.core, r.Core(), null)
        };
    }

    /// <summary>
    /// Like <c>ToUInt64</c>, but the signaling form (IEEE convertToIntegerExact). Without a
    /// context there is no sink, so the <c>Inexact</c> signal is dropped; use
    /// <c>Context.ToUInt64Exact</c> to capture it.
    /// </summary>
    public static ulong ToUInt64SignalingInexact(this Rounding r, Decimal128 x)
    {
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toUInt64TiesToEvenSignalInexact_ctxnull(x.core, null),
            Rounding.TiesToAway => D128ToIntegral.d128_toUInt64TiesToAwaySignalInexact_ctxnull(x.core, null),
            Rounding.TowardZero => D128ToIntegral.d128_toUInt64TowardZeroSignalInexact_ctxnull(x.core, null),
            Rounding.TowardPositive => D128ToIntegral.d128_toUInt64TowardPositiveSignalInexact_ctxnull(x.core, null),
            Rounding.TowardNegative => D128ToIntegral.d128_toUInt64TowardNegativeSignalInexact_ctxnull(x.core, null),
            _ => D128ToIntegral.d128_toUInt64SignalInexact_rnd_ctxnull(x.core, r.Core(), null)
        };
    }

    // MARK: - Math family on the rounding direction (flag-free)

    /// <summary>
    /// The square root of <c>x</c>, rounded in this direction.
    /// </summary>
    public static Decimal128 Sqrt(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Sqrt.d128_sqrt_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>a * b + c</c> (fused multiply-add) with a single rounding in this direction.
    /// </summary>
    public static Decimal128 FusedMultiplyAdd(this Rounding r, Decimal128 a, Decimal128 b, Decimal128 addend)
    {
        return new Decimal128(D128ArithFma.d128_fma_rnd(a.core, b.core, addend.core, r.Core()));
    }

    /// <summary>
    /// <c>x^2</c> (<c>x * x</c>), rounded in this direction.
    /// </summary>
    public static Decimal128 Square(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128ArithMul.d128_square_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>e^x</c>, rounded in this direction. Correctly rounded, except that for arguments very
    /// close to 1 (for <c>Exp</c> and <c>Exp10</c>, very close to 0) the result can be 1 ulp
    /// off, almost always in a directed rounding mode (CrossPlatformArchitecture.md,
    /// "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Exp(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>10^x</c>, rounded in this direction. Correctly rounded, except that for arguments
    /// very close to 1 (for <c>Exp</c> and <c>Exp10</c>, very close to 0) the result can be 1
    /// ulp off, almost always in a directed rounding mode (CrossPlatformArchitecture.md,
    /// "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Exp10(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp10_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>ln x</c>, rounded in this direction. Correctly rounded, except that for arguments
    /// very close to 1 (for <c>Exp</c> and <c>Exp10</c>, very close to 0) the result can be 1
    /// ulp off, almost always in a directed rounding mode (CrossPlatformArchitecture.md,
    /// "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Ln(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Log.d128_ln_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log10 x</c>, rounded in this direction. Correctly rounded, except that for arguments
    /// very close to 1 (for <c>Exp</c> and <c>Exp10</c>, very close to 0) the result can be 1
    /// ulp off, almost always in a directed rounding mode (CrossPlatformArchitecture.md,
    /// "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Log10(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log10_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>ln(1 + x)</c>, rounded in this direction. Correctly rounded, except that a result
    /// very close to a rounding boundary can be 1 ulp off in a directed rounding mode
    /// (CrossPlatformArchitecture.md, "Transcendental accuracy"; LogP1ExpM1WorkOrder.md).
    /// </summary>
    public static Decimal128 LnP1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_lnp1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log2(1 + x)</c>, rounded in this direction. Correctly rounded, except that a result
    /// very close to a rounding boundary can be 1 ulp off in a directed rounding mode
    /// (CrossPlatformArchitecture.md, "Transcendental accuracy"; LogP1ExpM1WorkOrder.md).
    /// </summary>
    public static Decimal128 Log2P1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log2p1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log10(1 + x)</c>, rounded in this direction. Correctly rounded, except that a result
    /// very close to a rounding boundary can be 1 ulp off in a directed rounding mode
    /// (CrossPlatformArchitecture.md, "Transcendental accuracy"; LogP1ExpM1WorkOrder.md).
    /// </summary>
    public static Decimal128 Log10P1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log10p1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>e^x - 1</c>, rounded in this direction. Correctly rounded, except that a result very
    /// close to a rounding boundary can be 1 ulp off in a directed rounding mode
    /// (CrossPlatformArchitecture.md, "Transcendental accuracy"; LogP1ExpM1WorkOrder.md).
    /// </summary>
    public static Decimal128 ExpM1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_expm1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>10^x - 1</c>, rounded in this direction. Correctly rounded, except that a result very
    /// close to a rounding boundary can be 1 ulp off in a directed rounding mode
    /// (CrossPlatformArchitecture.md, "Transcendental accuracy"; LogP1ExpM1WorkOrder.md).
    /// </summary>
    public static Decimal128 Exp10M1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp10m1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>x^exponent</c> for a decimal power <c>exponent</c> (IEEE 754 <c>pow</c>), rounded in
    /// this direction. Correctly rounded, except that for arguments very close to 1 (for
    /// <c>Exp</c> and <c>Exp10</c>, very close to 0) the result can be 1 ulp off, almost always
    /// in a directed rounding mode (CrossPlatformArchitecture.md, "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Pow(this Rounding r, Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Pow.d128_pow_rnd(x.core, y.core, r.Core()));
    }

    /// <summary>
    /// <c>x^n</c> for an integer power <c>n</c> (IEEE 754 <c>pown</c>), rounded in this
    /// direction. Correctly rounded, except that for arguments very close to 1 (for <c>Exp</c>
    /// and <c>Exp10</c>, very close to 0) the result can be 1 ulp off, almost always in a
    /// directed rounding mode (CrossPlatformArchitecture.md, "Transcendental accuracy").
    /// </summary>
    public static Decimal128 Pow(this Rounding r, Decimal128 x, int n)
    {
        return new Decimal128(D128Pown.d128_pown_rnd(x.core, n, r.Core()));
    }

    /// <summary>
    /// The <c>n</c>th root of <c>x</c> (IEEE 754 <c>rootn</c>), rounded in this direction.
    /// Correctly rounded, except that for arguments very close to 1 (for <c>Exp</c> and
    /// <c>Exp10</c>, very close to 0) the result can be 1 ulp off, almost always in a directed
    /// rounding mode (CrossPlatformArchitecture.md, "Transcendental accuracy").
    /// </summary>
    public static Decimal128 RootN(this Rounding r, Decimal128 x, int n)
    {
        return new Decimal128(D128Rootn.d128_rootn_rnd(x.core, n, r.Core()));
    }

    /// <summary>
    /// <c>(1 + x)^n</c> (IEEE 754 <c>compound</c>), rounded in this direction.
    /// </summary>
    public static Decimal128 Compound(this Rounding r, Decimal128 x, int n)
    {
        return new Decimal128(D128Compound.d128_compound_rnd(x.core, n, r.Core()));
    }
}

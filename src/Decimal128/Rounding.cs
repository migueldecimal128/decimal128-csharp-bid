// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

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
    /// <c>1/sqrt(x)</c> (IEEE 754 <c>rSqrt</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 RSqrt(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128RSqrt.d128_rSqrt_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>sqrt(x^2 + y^2)</c> (IEEE 754 <c>hypot</c>), rounded in this direction. Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Hypot(this Rounding r, Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Hypot.d128_hypot_rnd(x.core, y.core, r.Core()));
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
    /// <c>e^x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Exp(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>10^x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Exp10(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp10_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>2^x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Exp2(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp2_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>ln x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Log(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log10 x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Log10(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log10_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log2 x</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Log2(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log2_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>ln(1 + x)</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Logp1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_logp1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log2(1 + x)</c>, rounded in this direction. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public static Decimal128 Log2p1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log2p1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>log10(1 + x)</c>, rounded in this direction. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public static Decimal128 Log10p1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log10p1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>e^x - 1</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Expm1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_expm1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>10^x - 1</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Exp10m1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp10m1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>2^x - 1</c>, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Exp2m1(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp2m1_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>x^exponent</c> for a decimal power <c>exponent</c> (IEEE 754 <c>pow</c>), rounded in this
    /// direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Pow(this Rounding r, Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Pow.d128_pow_rnd(x.core, y.core, r.Core()));
    }

    /// <summary>
    /// <c>x^y</c> as <c>exp(y log(x))</c> (IEEE 754 <c>powr</c>), rounded in this direction.
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Powr(this Rounding r, Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Powr.d128_powr_rnd(x.core, y.core, r.Core()));
    }

    /// <summary>
    /// <c>x^n</c> for an integer power <c>n</c> (IEEE 754 <c>pown</c>), rounded in this direction.
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Pown(this Rounding r, Decimal128 x, int n)
    {
        return new Decimal128(D128Pown.d128_pown_rnd(x.core, n, r.Core()));
    }

    /// <summary>
    /// The <c>n</c>th root of <c>x</c> (IEEE 754 <c>rootn</c>), rounded in this direction.
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Rootn(this Rounding r, Decimal128 x, int n)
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

    /// <summary>
    /// <c>sinh x</c> (IEEE 754 <c>sinh</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Sinh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_sinh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>cosh x</c> (IEEE 754 <c>cosh</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Cosh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_cosh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>tanh x</c> (IEEE 754 <c>tanh</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Tanh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_tanh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>asinh x</c> (IEEE 754 <c>asinh</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 Asinh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_asinh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>acosh x</c> (IEEE 754 <c>acosh</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 Acosh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_acosh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>atanh x</c> (IEEE 754 <c>atanh</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 Atanh(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_atanh_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>sin x</c> (IEEE 754 <c>sin</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Sin(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_sin_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>cos x</c> (IEEE 754 <c>cos</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Cos(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_cos_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>tan x</c> (IEEE 754 <c>tan</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Tan(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_tan_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>sin(pi x)</c> (IEEE 754 <c>sinPi</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 SinPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_sinPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>cos(pi x)</c> (IEEE 754 <c>cosPi</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 CosPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_cosPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>tan(pi x)</c> (IEEE 754 <c>tanPi</c>), rounded in this direction. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public static Decimal128 TanPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_tanPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>asin x</c> (IEEE 754 <c>asin</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Asin(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_asin_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>acos x</c> (IEEE 754 <c>acos</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Acos(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_acos_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>atan x</c> (IEEE 754 <c>atan</c>), rounded in this direction. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public static Decimal128 Atan(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>asin(x) / pi</c> (IEEE 754 <c>asinPi</c>), rounded in this direction. Correctly rounded
    /// in every rounding direction.
    /// </summary>
    public static Decimal128 AsinPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_asinPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>acos(x) / pi</c> (IEEE 754 <c>acosPi</c>), rounded in this direction. Correctly rounded
    /// in every rounding direction.
    /// </summary>
    public static Decimal128 AcosPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_acosPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>atan(x) / pi</c> (IEEE 754 <c>atanPi</c>), rounded in this direction. Correctly rounded
    /// in every rounding direction.
    /// </summary>
    public static Decimal128 AtanPi(this Rounding r, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atanPi_rnd(x.core, r.Core()));
    }

    /// <summary>
    /// <c>atan2(y, x)</c> (IEEE 754 <c>atan2</c>), the angle of the point (x, y) in radians,
    /// rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Atan2(this Rounding r, Decimal128 y, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan2_rnd(y.core, x.core, r.Core()));
    }

    /// <summary>
    /// <c>atan2(y, x) / pi</c> (IEEE 754 <c>atan2Pi</c>), the angle of the point (x, y) in
    /// half-revolutions, rounded in this direction. Correctly rounded in every rounding direction.
    /// </summary>
    public static Decimal128 Atan2Pi(this Rounding r, Decimal128 y, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan2Pi_rnd(y.core, x.core, r.Core()));
    }
}

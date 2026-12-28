// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The public user-facing IEEE 754 arithmetic context: a rounding direction
// plus an accumulating set of raised exception flags.

using System;
using System.Runtime.CompilerServices;
using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// An IEEE 754 arithmetic context: a rounding direction plus an accumulating sink of raised
/// exception flags.
/// <para>An operation called on a context (a) rounds by the context's <c>Rounding</c> and (b) records
/// any IEEE exceptions into <c>RaisedFlags</c>. Flags accumulate across operations until
/// <c>ClearFlags</c>.</para>
/// <para>A <c>Context</c> is a mutable reference type and is not thread-safe: it is for use within a
/// single task, matching the core's contract. <c>Decimal128</c> values themselves are immutable
/// and safe to share; only the flag-tracking context is not. Use one context per task and read
/// <c>RaisedFlags</c> (a value snapshot) when done.</para>
/// </summary>
public class Context
{
    private Rounding rounding;
    internal readonly context core;

    /// <summary>
    /// Creates a context with the given rounding (default ties-to-even) and an empty flag sink.
    /// </summary>
    public Context(Rounding r = Rounding.TiesToEven)
    {
        this.rounding = r;
        this.core = context.newContextRound((Round)r);
    }

    /// <summary>
    /// The rounding direction applied to inexact results.
    /// <para>Setting it preserves any flags already accumulated (the underlying sink is shared across
    /// the rounding change).</para>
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
    /// A snapshot of the exception flags raised so far through this context.
    /// </summary>
    public DecimalFlags RaisedFlags => (DecimalFlags)core.exceptionFlagsInt();

    /// <summary>
    /// Resets the accumulated flags to empty, keeping the rounding direction.
    /// </summary>
    public void ClearFlags()
    {
        core.flags.clearAll();
    }

    /// <summary>
    /// Parses a decimal string the IEEE 754 / GDAS way: an over-precision literal is rounded to
    /// 34 digits by this context's <c>Rounding</c> (raising <c>Inexact</c>), and a malformed
    /// string yields a quiet NaN with <c>InvalidOperation</c> raised -- never a trap or a
    /// <c>FormatException</c>. Flags accumulate into this context.
    /// <para>Contrast <c>Parse</c>, which is context-free and reports unparseable input as a failure
    /// rather than a NaN. Use <c>ParseOrNaN</c> when you want IEEE conversion semantics and
    /// flag visibility.</para>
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

    /// <summary>
    /// <c>n * 10^qExp</c>, with <c>n</c> the signed coefficient and <c>qExp</c> the quantum
    /// exponent, as <c>Decimal128.FromInt64QExp</c> gives it. A <c>qExp</c> outside -6176..6111 is
    /// <c>ScaleB</c> of <c>n</c>: rounded by this context's direction, with <c>Overflow</c>,
    /// <c>Underflow</c> and <c>Inexact</c> recorded into this context as <c>ScaleB</c> records
    /// them. In range nothing is recorded.
    /// </summary>
    public Decimal128 FromInt64QExp(long n, int qExp)
    {
        return new Decimal128(D128LogBScaleB.d128_fromInt64QExp_ctxnull(n, qExp, core));
    }

    // --- arithmetic on the context (modifier-as-receiver) ---

    /// <summary>
    /// <c>a + b</c>, rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Add(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithAdd.d128_add_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// <c>a - b</c>, rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Subtract(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithSub.d128_subtract_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// <c>a * b</c>, rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Multiply(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithMul.d128_multiply_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// <c>a / b</c>, rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Divide(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_divide_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// The square root of <c>x</c>, rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Sqrt(Decimal128 x)
    {
        return new Decimal128(D128Sqrt.d128_sqrt_ctx(x.core, core));
    }

    /// <summary>
    /// <c>1/sqrt(x)</c> (IEEE 754 <c>rSqrt</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 RSqrt(Decimal128 x)
    {
        return new Decimal128(D128RSqrt.d128_rSqrt_ctx(x.core, core));
    }

    /// <summary>
    /// <c>sqrt(x^2 + y^2)</c> (IEEE 754 <c>hypot</c>), flag-tracked. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 Hypot(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Hypot.d128_hypot_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// <c>x^2</c> (<c>x * x</c>), rounded and flag-tracked through this context.
    /// </summary>
    public Decimal128 Square(Decimal128 x)
    {
        return new Decimal128(D128ArithMul.d128_square_ctx(x.core, core));
    }

    /// <summary>
    /// <c>x^exponent</c> for a decimal power <c>exponent</c> (IEEE 754 <c>pow</c>), flag-tracked.
    /// Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Pow(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Pow.d128_pow_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// <c>x^y</c> as <c>exp(y log(x))</c> (IEEE 754 <c>powr</c>), flag-tracked. Correctly rounded
    /// in every rounding direction.
    /// </summary>
    public Decimal128 Powr(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128Powr.d128_powr_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// <c>x^n</c> for an integer power <c>n</c> (IEEE 754 <c>pown</c>), flag-tracked. Correctly
    /// rounded in every rounding direction.
    /// </summary>
    public Decimal128 Pown(Decimal128 x, int n)
    {
        return new Decimal128(D128Pown.d128_pown_ctx(x.core, n, core));
    }

    /// <summary>
    /// The <c>n</c>th root of <c>x</c> (IEEE 754 <c>rootn</c>), flag-tracked. Correctly rounded in
    /// every rounding direction.
    /// </summary>
    public Decimal128 Rootn(Decimal128 x, int n)
    {
        return new Decimal128(D128Rootn.d128_rootn_ctx(x.core, n, core));
    }

    /// <summary>
    /// <c>(1 + x)^n</c> (IEEE 754 <c>compound</c>), flag-tracked.
    /// </summary>
    public Decimal128 Compound(Decimal128 x, int n)
    {
        return new Decimal128(D128Compound.d128_compound_ctx(x.core, n, core));
    }

    /// <summary>
    /// <c>sinh x</c> (IEEE 754 <c>sinh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Sinh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_sinh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>cosh x</c> (IEEE 754 <c>cosh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Cosh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_cosh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>tanh x</c> (IEEE 754 <c>tanh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Tanh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_tanh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>asinh x</c> (IEEE 754 <c>asinh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Asinh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_asinh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>acosh x</c> (IEEE 754 <c>acosh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Acosh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_acosh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>atanh x</c> (IEEE 754 <c>atanh</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Atanh(Decimal128 x)
    {
        return new Decimal128(D128Hyperbolic.d128_atanh_ctx(x.core, core));
    }

    /// <summary>
    /// <c>sin x</c> (IEEE 754 <c>sin</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Sin(Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_sin_ctx(x.core, core));
    }

    /// <summary>
    /// <c>cos x</c> (IEEE 754 <c>cos</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Cos(Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_cos_ctx(x.core, core));
    }

    /// <summary>
    /// <c>tan x</c> (IEEE 754 <c>tan</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Tan(Decimal128 x)
    {
        return new Decimal128(D128Trig.d128_tan_ctx(x.core, core));
    }

    /// <summary>
    /// <c>sin(pi x)</c> (IEEE 754 <c>sinPi</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 SinPi(Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_sinPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>cos(pi x)</c> (IEEE 754 <c>cosPi</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 CosPi(Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_cosPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>tan(pi x)</c> (IEEE 754 <c>tanPi</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 TanPi(Decimal128 x)
    {
        return new Decimal128(D128TrigPi.d128_tanPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>asin x</c> (IEEE 754 <c>asin</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Asin(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_asin_ctx(x.core, core));
    }

    /// <summary>
    /// <c>acos x</c> (IEEE 754 <c>acos</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Acos(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_acos_ctx(x.core, core));
    }

    /// <summary>
    /// <c>atan x</c> (IEEE 754 <c>atan</c>), flag-tracked. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Atan(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan_ctx(x.core, core));
    }

    /// <summary>
    /// <c>asin(x) / pi</c> (IEEE 754 <c>asinPi</c>), flag-tracked. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 AsinPi(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_asinPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>acos(x) / pi</c> (IEEE 754 <c>acosPi</c>), flag-tracked. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 AcosPi(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_acosPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>atan(x) / pi</c> (IEEE 754 <c>atanPi</c>), flag-tracked. Correctly rounded in every
    /// rounding direction.
    /// </summary>
    public Decimal128 AtanPi(Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atanPi_ctx(x.core, core));
    }

    /// <summary>
    /// <c>atan2(y, x)</c> (IEEE 754 <c>atan2</c>), the angle of the point (x, y) in radians,
    /// flag-tracked. Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Atan2(Decimal128 y, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan2_ctx(y.core, x.core, core));
    }

    /// <summary>
    /// <c>atan2(y, x) / pi</c> (IEEE 754 <c>atan2Pi</c>), the angle of the point (x, y) in
    /// half-revolutions, flag-tracked. Correctly rounded in every rounding direction.
    /// </summary>
    public Decimal128 Atan2Pi(Decimal128 y, Decimal128 x)
    {
        return new Decimal128(D128InverseTrig.d128_atan2Pi_ctx(y.core, x.core, core));
    }

    /// <summary>
    /// <c>e^x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Exp(Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp_ctx(x.core, core));
    }

    /// <summary>
    /// <c>10^x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Exp10(Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp10_ctx(x.core, core));
    }

    /// <summary>
    /// <c>2^x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Exp2(Decimal128 x)
    {
        return new Decimal128(D128Exp.d128_exp2_ctx(x.core, core));
    }

    /// <summary>
    /// <c>ln x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Log(Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log_ctx(x.core, core));
    }

    /// <summary>
    /// <c>log10 x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Log10(Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log10_ctx(x.core, core));
    }

    /// <summary>
    /// <c>log2 x</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Log2(Decimal128 x)
    {
        return new Decimal128(D128Log.d128_log2_ctx(x.core, core));
    }

    /// <summary>
    /// <c>ln(1 + x)</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Logp1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_logp1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>log2(1 + x)</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Log2p1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log2p1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>log10(1 + x)</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Log10p1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_log10p1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>e^x - 1</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Expm1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_expm1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>10^x - 1</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Exp10m1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp10m1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>2^x - 1</c>, flag-tracked through this context. Correctly rounded in every rounding
    /// direction.
    /// </summary>
    public Decimal128 Exp2m1(Decimal128 x)
    {
        return new Decimal128(D128LogP1ExpM1.d128_exp2m1_ctx(x.core, core));
    }

    /// <summary>
    /// <c>a * b + c</c> (fused multiply-add) with a single rounding, flag-tracked through this
    /// context. Matches Python <c>decimal.Context.fma</c> / GDAS <c>fusedMultiplyAdd</c>.
    /// </summary>
    public Decimal128 FusedMultiplyAdd(Decimal128 a, Decimal128 b, Decimal128 addend)
    {
        return new Decimal128(D128ArithFma.d128_fma_ctx(a.core, b.core, addend.core, core));
    }

    /// <summary>
    /// <c>x</c> rounded to an integral by this context's direction, recording <c>Inexact</c>
    /// into the context if rounding discarded a fraction.
    /// </summary>
    public Decimal128 RoundToIntegral(Decimal128 x)
    {
        return new Decimal128(D128ToIntegral.d128_roundToIntegralSignalInexact(x.core, core));
    }

    /// <summary>
    /// <c>x</c> multiplied by <c>10^n</c> (IEEE <c>scaleB</c>), flag-tracked through this
    /// context.
    /// </summary>
    public Decimal128 ScaleB(Decimal128 x, int n)
    {
        return new Decimal128(D128LogBScaleB.d128_scaleB_ctxnull(x.core, n, core));
    }

    /// <summary>
    /// <c>x</c> re-expressed to share <c>other</c>'s quantum (IEEE <c>quantize</c>),
    /// flag-tracked through this context.
    /// </summary>
    public Decimal128 Quantize(Decimal128 x, Decimal128 other)
    {
        return new Decimal128(D128LogBScaleB.d128_quantize_ctx(x.core, other.core, core));
    }

    /// <summary>
    /// <c>x</c>'s quantum exponent <c>q</c> (its quantum is <c>1 * 10^q</c>). NaN/infinite
    /// operands raise <c>InvalidOperation</c> into this context and return an unspecified
    /// sentinel.
    /// </summary>
    public int QuantumExponent(Decimal128 x)
    {
        return D128LogBScaleB.d128_quantumInt_ctxnull(x.core, core);
    }

    /// <summary>
    /// <c>x</c> with trailing zeros stripped (IEEE <c>stripTrailingZeros</c>), flag-tracked
    /// through this context.
    /// </summary>
    public Decimal128 StripTrailingZeros(Decimal128 x)
    {
        return new Decimal128(D128StripTrailingZeros.d128_stripTrailingZeros_ctx(x.core, 99, core));
    }

    /// <summary>
    /// The remainder of <c>a / b</c> with the quotient truncated toward zero, flag-tracked
    /// (e.g. <c>InvalidOperation</c> for a zero divisor).
    /// </summary>
    public Decimal128 RemainderTrunc(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_remainderTrunc_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// The IEEE 754 remainder of <c>a / b</c> (quotient to nearest, ties to even),
    /// flag-tracked.
    /// </summary>
    public Decimal128 RemainderNear(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_remainderNear_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// The integer part of <c>a / b</c>, truncated toward zero (IEEE 754 <c>divideInteger</c>),
    /// flag-tracked.
    /// </summary>
    public Decimal128 IntegerDivide(Decimal128 a, Decimal128 b)
    {
        return new Decimal128(D128ArithDiv.d128_divideInteger_ctx(a.core, b.core, core));
    }

    /// <summary>
    /// The adjusted (scientific) exponent of <c>x</c> as a <c>Decimal128</c> (IEEE 754
    /// <c>logB</c>), flag-tracked (<c>DivisionByZero</c> for a zero operand,
    /// <c>InvalidOperation</c> for a signaling NaN).
    /// </summary>
    public Decimal128 ILogB(Decimal128 x)
    {
        return new Decimal128(D128LogBScaleB.d128_logB_ctxnull(x.core, core));
    }

    // --- minimum / maximum "number" forms (flag-raising on signaling NaN) ---

    /// <summary>
    /// The lesser of <c>x</c> and <c>y</c>, ignoring a single NaN operand; flag-tracked.
    /// </summary>
    public Decimal128 MinimumNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumNumber_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The greater of <c>x</c> and <c>y</c>, ignoring a single NaN operand; flag-tracked.
    /// </summary>
    public Decimal128 MaximumNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximumNumber_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The lesser-magnitude operand, ignoring a single NaN operand; flag-tracked.
    /// </summary>
    public Decimal128 MinimumMagnitudeNumber(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumMagnitudeNumber_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The greater-magnitude operand, ignoring a single NaN operand; flag-tracked.
    /// </summary>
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

    /// <summary>
    /// The lesser of <c>x</c> and <c>y</c>; NaN if either is NaN. Flag-tracked (a signaling NaN
    /// raises <c>InvalidOperation</c>).
    /// </summary>
    public Decimal128 Minimum(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimum_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The greater of <c>x</c> and <c>y</c>; NaN if either is NaN. Flag-tracked.
    /// </summary>
    public Decimal128 Maximum(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximum_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The lesser-magnitude operand; NaN if either is NaN. Flag-tracked.
    /// </summary>
    public Decimal128 MinimumMagnitude(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_minimumMagnitude_ctx(x.core, y.core, core));
    }

    /// <summary>
    /// The greater-magnitude operand; NaN if either is NaN. Flag-tracked.
    /// </summary>
    public Decimal128 MaximumMagnitude(Decimal128 x, Decimal128 y)
    {
        return new Decimal128(D128CtxMinMax.d128_maximumMagnitude_ctx(x.core, y.core, core));
    }

    // --- comparisons and conversions ---

    /// <summary>
    /// The quiet IEEE 754 comparison of <c>a</c> to <c>b</c>, recording any raised flag
    /// (<c>InvalidOperation</c> on a signaling-NaN operand) into this context. NaN operands
    /// yield <c>Unordered</c>.
    /// </summary>
    public DecimalComparison ComparePartial(Decimal128 a, Decimal128 b)
    {
        int code = D128ArithCompare.d128_cmp754Quiet_ctx(a.core, b.core, core);
        return comparisonFromCode(code);
    }

    /// <summary>
    /// The signaling IEEE 754 comparison of <c>a</c> to <c>b</c>: *any* NaN operand (quiet or
    /// signaling) raises <c>InvalidOperation</c> into this context. Returns <c>Unordered</c>
    /// for NaN.
    /// </summary>
    public DecimalComparison ComparePartialSignaling(Decimal128 a, Decimal128 b)
    {
        int code = D128ArithCompare.d128_cmp754Signaling_ctx(a.core, b.core, core);
        return comparisonFromCode(code);
    }

    /// <summary>
    /// <c>true</c> if <c>a == b</c>; any NaN operand raises <c>InvalidOperation</c> into this
    /// context.
    /// </summary>
    public bool EqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isEqualSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a != b</c>; any NaN operand raises <c>InvalidOperation</c> into this
    /// context.
    /// </summary>
    public bool NotEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotEqualSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &lt; b</c>; any NaN operand raises <c>InvalidOperation</c> into this
    /// context.
    /// </summary>
    public bool LessSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &lt;= b</c>; any NaN operand raises <c>InvalidOperation</c> into
    /// this context.
    /// </summary>
    public bool LessOrEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessEqualSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &gt; b</c>; any NaN operand raises <c>InvalidOperation</c> into this
    /// context.
    /// </summary>
    public bool GreaterSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &gt;= b</c>; any NaN operand raises <c>InvalidOperation</c> into
    /// this context.
    /// </summary>
    public bool GreaterOrEqualSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterEqualSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if either operand is NaN; any NaN operand raises <c>InvalidOperation</c>
    /// into this context.
    /// </summary>
    public bool IsUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isUnorderedSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if NOT(<c>a &gt; b</c>); any NaN operand raises <c>InvalidOperation</c> into
    /// this context.
    /// </summary>
    public bool NotGreaterSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotGreaterSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if NOT(<c>a &lt; b</c>); any NaN operand raises <c>InvalidOperation</c> into
    /// this context.
    /// </summary>
    public bool NotLessSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isNotLessSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if neither operand is NaN; any NaN operand raises <c>InvalidOperation</c>
    /// into this context.
    /// </summary>
    public bool IsOrderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isOrderedSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &gt; b</c> or unordered; any NaN operand raises
    /// <c>InvalidOperation</c> into this context.
    /// </summary>
    public bool GreaterUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isGreaterUnorderedSignaling_ctx(a.core, b.core, core);
    /// <summary>
    /// <c>true</c> if <c>a &lt; b</c> or unordered; any NaN operand raises
    /// <c>InvalidOperation</c> into this context.
    /// </summary>
    public bool LessUnorderedSignaling(Decimal128 a, Decimal128 b) => D128ArithCompare.d128_isLessUnorderedSignaling_ctx(a.core, b.core, core);

    private static DecimalComparison comparisonFromCode(int code)
    {
        // DecimalComparison values match the CMP754_* codes 1:1 (LT=0/EQ=1/GT=2/UNORDERED=3).
        return (DecimalComparison)code;
    }

    /// <summary>
    /// Converts <c>x</c> to <c>long</c>, discarding any fraction by this context's
    /// <c>Rounding</c>. Raises <c>InvalidOperation</c> into the context for a
    /// NaN/infinite/out-of-range operand; does not raise <c>Inexact</c> for a discarded
    /// fraction -- use <c>ToInt64Exact</c> for that.
    /// </summary>
    public long ToInt64(Decimal128 x)
    {
        return toInt64Mode_ctxnull(x, Rounding, core, false);
    }

    /// <summary>
    /// Like <c>ToInt64</c>, but additionally raises <c>Inexact</c> into the context when a
    /// fractional part is discarded (IEEE convertToIntegerExact).
    /// </summary>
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
                Rounding.TowardNegative => D128ToIntegral.d128_toInt64TowardNegativeSignalInexact_ctxnull(x.core, ctx),
                _ => D128ToIntegral.d128_toInt64SignalInexact_rnd_ctxnull(x.core, r.Core(), ctx)
            };
        }
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toInt64TiesToEven_ctxnull(x.core, ctx),
            Rounding.TiesToAway => D128ToIntegral.d128_toInt64TiesToAway_ctxnull(x.core, ctx),
            Rounding.TowardZero => D128ToIntegral.d128_toInt64TowardZero_ctxnull(x.core, ctx),
            Rounding.TowardPositive => D128ToIntegral.d128_toInt64TowardPositive_ctxnull(x.core, ctx),
            Rounding.TowardNegative => D128ToIntegral.d128_toInt64TowardNegative_ctxnull(x.core, ctx),
            _ => D128ToIntegral.d128_toInt64_rnd_ctxnull(x.core, r.Core(), ctx)
        };
    }

    /// <summary>
    /// Converts <c>x</c> to <c>ulong</c>, discarding any fraction by this context's
    /// <c>Rounding</c>. Raises <c>InvalidOperation</c> into the context for a
    /// NaN/infinite/negative/out-of-range operand; does not raise <c>Inexact</c> for a
    /// discarded fraction -- use <c>ToUInt64Exact</c> for that.
    /// </summary>
    public ulong ToUInt64(Decimal128 x)
    {
        return toUInt64Mode_ctxnull(x, Rounding, core, false);
    }

    /// <summary>
    /// Like <c>ToUInt64</c>, but additionally raises <c>Inexact</c> into the context when a
    /// fractional part is discarded (IEEE convertToIntegerExact).
    /// </summary>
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
                Rounding.TowardNegative => D128ToIntegral.d128_toUInt64TowardNegativeSignalInexact_ctxnull(x.core, ctx),
                _ => D128ToIntegral.d128_toUInt64SignalInexact_rnd_ctxnull(x.core, r.Core(), ctx)
            };
        }
        return r switch
        {
            Rounding.TiesToEven => D128ToIntegral.d128_toUInt64TiesToEven_ctxnull(x.core, ctx),
            Rounding.TiesToAway => D128ToIntegral.d128_toUInt64TiesToAway_ctxnull(x.core, ctx),
            Rounding.TowardZero => D128ToIntegral.d128_toUInt64TowardZero_ctxnull(x.core, ctx),
            Rounding.TowardPositive => D128ToIntegral.d128_toUInt64TowardPositive_ctxnull(x.core, ctx),
            Rounding.TowardNegative => D128ToIntegral.d128_toUInt64TowardNegative_ctxnull(x.core, ctx),
            _ => D128ToIntegral.d128_toUInt64_rnd_ctxnull(x.core, r.Core(), ctx)
        };
    }
}

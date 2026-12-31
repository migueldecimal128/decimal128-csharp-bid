// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 sinh, cosh, tanh, asinh, acosh and atanh, correctly rounded in every
// rounding direction. Each result is inexact except at the 9.2.1 values (0, 1, infinities); an
// exact zero takes the preferred exponent 0 (9.2.2).
//
// Ported from decimal128-c (core/src/D128Hyperbolic.c), which ported it from decimal128-c-libbid
// 648b420 (src/bid128_trig.c, hyper): the special values of IEEE 754-2019 9.2.1; for |x| below
// 10^-20, x (or 1 for cosh) nudged by the next term of the series; tanh of |x| from 100 up, 1
// nudged down; sinh and cosh of |x| from 10^5 up, overflow; the rest in fixed point
// (FixedPointHyperbolic.cs) or, when its error bound does not decide the rounding, in the
// base-2 float kernel (Base2FloatKernel.cs): correctly rounded. None of these values is
// exact: a function of a nonzero algebraic number with a transcendental value
// (Lindemann-Weierstrass).
//
// In C#: C's unsigned __int128 is UInt128; C's HYPERBOLIC_ENTRIES macro is written out for each
// function. The entries canonicalize their operand first, as the others do.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.FixedPointHyperbolic;
using static Decimal128.Internal.Base2FloatKernel;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Hyperbolic
{
    private static d128 hyperbolicImpl(HyperbolicFunction fn, d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = hyperbolicImpl(fn, x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return hyperbolicImpl(fn, x, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        bool neg = d128.d128_signFlag(x);
        if (d128.d128_isInfinite(x))
        {
            if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH)
                || ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH) && neg))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_OUTSIDE_DOMAIN, d128.D128_QNAN0);
            }
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH)
            {
                return D128LogBScaleB.d128_fromInt64QExp_ctxnull(neg ? -1 : 1, 0, ctxnull);
            }
            return ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH) || !neg) ? d128.D128_POS_INFINITY
                : d128.D128_NEG_INFINITY;
        }
        if (d128.d128_isZero(x))
        {
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            {
                return D128LogBScaleB.d128_fromInt64QExp_ctxnull(1, 0, ctxnull);
            }
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH)
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_OUTSIDE_DOMAIN, d128.D128_QNAN0);
            }
            return d128.d128_zero(neg, 0);
        }
        UInt128 c = d128.d128_u128(x).Value;
        int q = d128.d128_qExp(x);
        int n = digitLen_u128((ulong)c, (ulong)(c >> 64));
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH)
            || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH))
        {
            bool one = (q + n == 1) && (c == powerOfTen128(n - 1));
            bool below = q + n < 1;
            if (one && (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH))
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, neg);
            }
            if (one && !neg)
            {
                return d128.d128_zero(false, 0); // acosh(1)
            }
            if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH) ? !below : (below || neg))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_OUTSIDE_DOMAIN, d128.D128_QNAN0);
            }
        }
        if (q + n <= -20) // 1 + x^2/2, or x and a term in x^3
        {
            if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
            {
                return fixedNudge(false, UInt128.One, 0, true, rounding, ctxnull);
            }
            return fixedNudge(neg, c, q,
                              (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH)
                              || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH),
                              rounding, ctxnull);
        }
        if ((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH) && (q + n > 2))
        {
            return fixedNudge(neg, UInt128.One, 0, false, rounding, ctxnull); // 1 - 2e^-2|x|
        }
        if (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH)
        {
            neg = false;
        }
        if (((fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH) || (fn == HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH))
            && (q + n > 5))
        {
            return finalizeOverflow_ctxnull(neg, rounding, ctxnull);
        }
        if (fixedPointHyperbolic(out d128 r, fn, neg, c, q, rounding, ctxnull))
        {
            return r;
        }
        return base2FloatHyperbolic(fn, neg, c, q, rounding, ctxnull);
    }

    // --- sinh ---

    internal static d128 d128_sinh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH, x, rounding, ctxnull);
    }
    internal static d128 d128_sinh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_sinh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH, x, rnd, null);
    }
    internal static d128 d128_sinh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_SINH, x, ctx.round, ctx);
    }

    // --- cosh ---

    internal static d128 d128_cosh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH, x, rounding, ctxnull);
    }
    internal static d128 d128_cosh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_cosh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH, x, rnd, null);
    }
    internal static d128 d128_cosh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_COSH, x, ctx.round, ctx);
    }

    // --- tanh ---

    internal static d128 d128_tanh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH, x, rounding, ctxnull);
    }
    internal static d128 d128_tanh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_tanh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH, x, rnd, null);
    }
    internal static d128 d128_tanh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_TANH, x, ctx.round, ctx);
    }

    // --- asinh ---

    internal static d128 d128_asinh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH, x, rounding, ctxnull);
    }
    internal static d128 d128_asinh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_asinh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH, x, rnd, null);
    }
    internal static d128 d128_asinh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ASINH, x, ctx.round, ctx);
    }

    // --- acosh ---

    internal static d128 d128_acosh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH, x, rounding, ctxnull);
    }
    internal static d128 d128_acosh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_acosh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH, x, rnd, null);
    }
    internal static d128 d128_acosh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ACOSH, x, ctx.round, ctx);
    }

    // --- atanh ---

    internal static d128 d128_atanh_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH, x, rounding, ctxnull);
    }
    internal static d128 d128_atanh_tte(d128 x)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_atanh_rnd(d128 x, Round rnd)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH, x, rnd, null);
    }
    internal static d128 d128_atanh_ctx(d128 x, context ctx)
    {
        return hyperbolicImpl(HyperbolicFunction.HYPERBOLIC_FUNCTION_ATANH, x, ctx.round, ctx);
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// exp(x) = e^x, exp2(x) = 2^x and exp10(x) = 10^x. A finite non-zero x is computed in fixed
// point first (FixedPointElementary.cs, decimal128-c-libbid's method), which decides nearly
// every result; the rest are computed in multiple precision to as many digits as the rounding
// needs (MultiPrecisionElementary.cs, Go's math/decimal method). Either way the result is
// rounded once: correctly rounded in every rounding direction. 2^n for a whole number n is
// pown(2, n), and 10^n is exact.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.D128ToIntegral;

namespace Decimal128.Internal;

internal static class D128Exp
{
    // --- exp ladder ---

    internal static d128 d128_exp_tte(d128 x)
    {
        return d128_exp_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_exp_rnd(d128 x, Round rnd)
    {
        return d128_exp_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_exp_ctx(d128 x, context ctx)
    {
        return d128_exp_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 exp(x) = e^x, computed in fixed point or else in multiple
    // precision, and rounded once: correctly rounded in every rounding direction.
    internal static d128 d128_exp_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return expDispatch(x, FIXED_POINT_BASE_E, rounding, ctxnull);
    }

    // --- exp2 ladder ---

    internal static d128 d128_exp2_tte(d128 x)
    {
        return d128_exp2_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_exp2_rnd(d128 x, Round rnd)
    {
        return d128_exp2_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_exp2_ctx(d128 x, context ctx)
    {
        return d128_exp2_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 exp2(x) = 2^x, correctly rounded: 2^n for a whole number n is
    // pown(2, n), exact when 34 digits hold it; any other non-special result is irrational.
    internal static d128 d128_exp2_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp2_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return expDispatch(x, FIXED_POINT_BASE_2, rounding, ctxnull);
    }

    // --- exp10 ladder ---

    internal static d128 d128_exp10_tte(d128 x)
    {
        return d128_exp10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_exp10_rnd(d128 x, Round rnd)
    {
        return d128_exp10_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_exp10_ctx(d128 x, context ctx)
    {
        return d128_exp10_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_exp10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp10_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return expDispatch(x, FIXED_POINT_BASE_10, rounding, ctxnull);
    }

    private static d128 expDispatch(d128 x, int logBase, Round rounding, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return expDispatch(x, logBase, rounding, ctxnull);
            }
        }
        if (d128_isFinite(x))
        {
            if (d128_isZero(x))
            {
                return d128_fromInt64(1);                  // exp(±0) = 1 exactly
            }
            // |x| >= 10^6: the result overflows (x > 0) or underflows to 0 (x < 0).
            if (d128_sciExp(x) >= 6)
            {
                return d128_signFlag(x)
                    ? finalizeUnderflowFullySwamped(false, rounding, ctxnull)
                    : finalizeOverflow_ctxnull(false, rounding, ctxnull);
            }
            d128 fixedResult;
            UnroundedResult r;
            if (logBase == FIXED_POINT_BASE_2)
            {
                // 2^n for a whole number n (below 10^6 in size) is pown(2, n): exact when 34
                // digits hold it, with the preferred exponent 0 or as near as they allow.
                if (d128_isExactIntegral(x))
                {
                    return d128_pown_rnd_ctxnull(d128_fromInt64(2), (int)d128_toInt64TowardZero_ctxnull(x, null),
                                                 rounding, ctxnull);
                }
                if (fixedPointExp2(out fixedResult, x, rounding, ctxnull))
                {
                    return fixedResult;
                }
                r = multiPrecisionExp2_128(unpackedFromD128(x));
            }
            else if (logBase == FIXED_POINT_BASE_10)
            {
                if (fixedPointExp10(out fixedResult, x, rounding, ctxnull))
                {
                    return fixedResult;
                }
                r = multiPrecisionExp10_128(unpackedFromD128(x));
            }
            else
            {
                if (fixedPointExp(out fixedResult, x, rounding, ctxnull))
                {
                    return fixedResult;
                }
                r = multiPrecisionExp128(unpackedFromD128(x));
            }
            return roundUnroundedResult_ctxnull(r, rounding, ctxnull);
        }
        if (d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isInfinite(x));
        if (d128_signFlag(x))
        {
            return d128_zero(false, 0);                  // exp(-inf) = +0
        }
        return D128_POS_INFINITY;                        // exp(+inf) = +inf
    }
}

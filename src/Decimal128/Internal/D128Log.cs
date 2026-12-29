// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Natural log, base-2 log and base-10 log. A finite x above zero is computed in fixed point first
// (FixedPointElementary.cs, decimal128-c-libbid's method), which decides nearly every
// result; the rest are computed in multiple precision to as many digits as the rounding
// needs (MultiPrecisionElementary.cs, Go's math/decimal method). Either way the result is
// rounded once: correctly rounded in every rounding direction.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.context;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.MultiPrecisionElementary;

namespace Decimal128.Internal;

internal static class D128Log
{
    // --- log ladder ---

    internal static d128 d128_log_tte(d128 x)
    {
        return d128_log_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_log_rnd(d128 x, Round rnd)
    {
        return d128_log_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_log_ctx(d128 x, context ctx)
    {
        return d128_log_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 log(x), the natural logarithm, computed in fixed point or
    // else in multiple precision, and rounded once: correctly rounded in every rounding
    // direction.
    internal static d128 d128_log_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logDispatch(x, FIXED_POINT_BASE_E, rounding, ctxnull);
    }

    // --- log2 ladder ---

    internal static d128 d128_log2_tte(d128 x)
    {
        return d128_log2_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_log2_rnd(d128 x, Round rnd)
    {
        return d128_log2_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_log2_ctx(d128 x, context ctx)
    {
        return d128_log2_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 log2(x), correctly rounded: exact (k) for x = 2^k.
    internal static d128 d128_log2_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log2_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logDispatch(x, FIXED_POINT_BASE_2, rounding, ctxnull);
    }

    // --- log10 ladder ---

    internal static d128 d128_log10_tte(d128 x)
    {
        return d128_log10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_log10_rnd(d128 x, Round rnd)
    {
        return d128_log10_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_log10_ctx(d128 x, context ctx)
    {
        return d128_log10_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_log10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log10_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logDispatch(x, FIXED_POINT_BASE_10, rounding, ctxnull);
    }

    // The IEEE 754-2019 Section 9.2 special cases of log, log2 and log10 (zero,
    // negative, NaN, infinity, and log10 of an exact power of ten); any other
    // finite x goes to logImplFNZ.
    private static d128 logDispatch(d128 x, int logBase, Round rounding, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return logDispatch(x, logBase, rounding, ctxnull);
            }
        }
        if (d128_isFinite(x))
        {
            if (d128_isZero(x))
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, true);   // log(±0) = -inf
            }
            if (d128_signFlag(x))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
            }
            if (logBase == FIXED_POINT_BASE_10 && isExactPowerOf10(x))
            {
                return d128_fromInt64(d128_sciExp(x));       // log10(10^n) = n exactly
            }
            return logImplFNZ(x, logBase, rounding, ctxnull);
        }
        if (d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isInfinite(x));
        if (d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
        }
        return D128_POS_INFINITY;                              // log(+inf) = +inf
    }

    // ln(x), log2(x) or log10(x) for a finite x above zero, rounded once into D128. ln(1) = 0
    // is the one exact natural log; log10's exact results take the fast path above; log2 of a
    // power of two, 2^k, is k, which the fixed point leaves undecided and the multiple-precision
    // path finds.
    private static d128 logImplFNZ(d128 x, int logBase, Round rounding, context? ctxnull)
    {
        if (fixedPointLog(out d128 r, x, logBase, rounding, ctxnull))
        {
            return r;
        }
        UnpackedDecimal d = unpackedFromD128(x);
        UnroundedResult u = (logBase == FIXED_POINT_BASE_2) ? multiPrecisionLog2_128(d)
                                                            : multiPrecisionLog128(d, logBase == FIXED_POINT_BASE_10);
        return roundUnroundedResult_ctxnull(u, rounding, ctxnull);
    }

    /// True iff x is exactly an integer power of ten (1*10^n) -- the log10 fast path.
    internal static bool isExactPowerOf10(d128 x)
    {
        int digitLen = d128_digitLen(x);
        U128 c = d128_u128(x);
        return cmp_int_128x128_pow10(c.dw0, c.dw1, digitLen - 1) == 0;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 logp1 = ln(1 + x), log2p1 = log2(1 + x), log10p1 = log10(1 + x),
// expm1 = e^x - 1, exp2m1 = 2^x - 1 and exp10m1 = 10^x - 1. A finite non-zero x is computed in fixed point
// first (FixedPointElementary.cs, decimal128-c-libbid's method), which decides nearly every
// result; the rest are computed in multiple precision to as many digits as the rounding
// needs (MultiPrecisionElementary.cs, Go's math/decimal method). Either way the result is
// rounded once: correctly rounded in every rounding direction.
// The exact results are log2(1 + x) = k for 1 + x = 2^k, log10(1 + x) = k for 1 + x =
// 10^k, and 2^k - 1 and 10^k - 1 for an integer k when 34 digits hold them.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128LogP1ExpM1
{
    private static readonly d128 D128_LOGP1_ONE = d128.d128_fromInt64(1);
    private static readonly d128 D128_EXP10M1_OVERFLOW = d128.d128_fromInt64(6200);
    private static readonly d128 D128_EXP2M1_OVERFLOW = d128.d128_fromInt64(21000);
    private static readonly d128 D128_MINUS_ONE_MILLION = d128.d128_fromInt64(-1_000_000);

    private const int LOGP1_BASE_E = 0;
    private const int LOGP1_BASE_2 = 2;
    private const int LOGP1_BASE_10 = 10;

    // --- logp1 / log2p1 / log10p1 ladders ---

    internal static d128 d128_logp1_tte(d128 x)
    {
        return d128_logp1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_logp1_rnd(d128 x, Round rnd)
    {
        return d128_logp1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_logp1_ctx(d128 x, context ctx)
    {
        return d128_logp1_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 logp1(x) = ln(1 + x), computed in fixed point or else in
    // multiple precision, with one final rounding: accurate for x near 0, where ln(1 + x) composed in
    // decimal128 loses digits. Correctly rounded in every rounding direction.
    internal static d128 d128_logp1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_logp1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logP1Dispatch(x, LOGP1_BASE_E, rounding, ctxnull);
    }

    internal static d128 d128_log2p1_tte(d128 x)
    {
        return d128_log2p1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_log2p1_rnd(d128 x, Round rnd)
    {
        return d128_log2p1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_log2p1_ctx(d128 x, context ctx)
    {
        return d128_log2p1_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_log2p1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log2p1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logP1Dispatch(x, LOGP1_BASE_2, rounding, ctxnull);
    }

    internal static d128 d128_log10p1_tte(d128 x)
    {
        return d128_log10p1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_log10p1_rnd(d128 x, Round rnd)
    {
        return d128_log10p1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_log10p1_ctx(d128 x, context ctx)
    {
        return d128_log10p1_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_log10p1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log10p1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logP1Dispatch(x, LOGP1_BASE_10, rounding, ctxnull);
    }

    // --- expm1 / exp2m1 / exp10m1 ladders ---

    internal static d128 d128_expm1_tte(d128 x)
    {
        return d128_expm1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_expm1_rnd(d128 x, Round rnd)
    {
        return d128_expm1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_expm1_ctx(d128 x, context ctx)
    {
        return d128_expm1_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_expm1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_expm1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_expm1_rnd_ctxnull(x, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x)) { return x; }                    // expm1(±0) = ±0
            return expM1FNZ(x, rounding, ctxnull);
        }
        return expM1NonFinite(x, ctxnull);
    }

    internal static d128 d128_exp2m1_tte(d128 x)
    {
        return d128_exp2m1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_exp2m1_rnd(d128 x, Round rnd)
    {
        return d128_exp2m1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_exp2m1_ctx(d128 x, context ctx)
    {
        return d128_exp2m1_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_exp2m1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp2m1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_exp2m1_rnd_ctxnull(x, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x)) { return x; }                    // exp2m1(±0) = ±0
            return exp2M1FNZ(x, rounding, ctxnull);
        }
        return expM1NonFinite(x, ctxnull);
    }

    internal static d128 d128_exp10m1_tte(d128 x)
    {
        return d128_exp10m1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_exp10m1_rnd(d128 x, Round rnd)
    {
        return d128_exp10m1_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_exp10m1_ctx(d128 x, context ctx)
    {
        return d128_exp10m1_rnd_ctxnull(x, ctx.round, ctx);
    }
    internal static d128 d128_exp10m1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp10m1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_exp10m1_rnd_ctxnull(x, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x)) { return x; }                    // exp10m1(±0) = ±0
            return exp10M1FNZ(x, rounding, ctxnull);
        }
        return expM1NonFinite(x, ctxnull);
    }

    // --- Special values (IEEE 754-2019 §9.2, LP-6) ---

    // Log family: -1 -> -inf with divideByZero; below -1 (and -inf) -> invalid; +inf -> +inf.
    private static d128 logP1Dispatch(d128 x, int b, Round rounding, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return logP1Dispatch(x, b, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x)) { return x; }                    // ±0, sign and exponent kept
            if (d128.d128_signFlag(x))
            {
                int cmp = cmpMagFnzFnz(x, D128_LOGP1_ONE);
                if (cmp == 0) { return ctxSignalDivByZero_ctxnull(ctxnull, true); }
                if (cmp > 0) { return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0); }
            }
            return logP1FNZ(x, b, rounding, ctxnull);
        }
        if (d128.d128_isNaN(x)) { return ctxNanOperand1_ctxnull(ctxnull, x); }
        verify("", d128.d128_isInfinite(x));
        if (d128.d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
        }
        return d128.D128_POS_INFINITY;
    }

    // Exp family: +inf -> +inf, -inf -> -1 exactly, NaN propagates.
    private static d128 expM1NonFinite(d128 x, context? ctxnull)
    {
        if (d128.d128_isNaN(x)) { return ctxNanOperand1_ctxnull(ctxnull, x); }
        verify("", d128.d128_isInfinite(x));
        return (d128.d128_signFlag(x)) ? d128.d128_fromInt64(-1) : d128.D128_POS_INFINITY;
    }

    // --- Log family ---

    // ln(1 + x) / ln(base) for a finite non-zero x > -1.
    private static d128 logP1FNZ(d128 x, int b, Round rounding, context? ctxnull)
    {
        if (fixedPointLogOnePlus(out d128 r, x, b, rounding, ctxnull))
        {
            return r;
        }
        return roundUnroundedResult_ctxnull(multiPrecisionLogOnePlus128(unpackedFromD128(x), b), rounding, ctxnull);
    }

    // --- Exp family ---

    // e^x - 1 for a finite non-zero x.
    private static d128 expM1FNZ(d128 x, Round rounding, context? ctxnull)
    {
        if (!d128.d128_signFlag(x) && (d128.d128_sciExp(x) >= 6))
        {
            return finalizeOverflow_ctxnull(false, rounding, ctxnull);
        }
        if (fixedPointExpMinusOne(out d128 r, x, FIXED_POINT_BASE_E, rounding, ctxnull))
        {
            return r;
        }
        // x <= -10^6 is -1 and a little: the multiple-precision path says so without the
        // exponential.
        d128 t = (d128.d128_sciExp(x) >= 6) ? D128_MINUS_ONE_MILLION : x;
        return roundUnroundedResult_ctxnull(multiPrecisionExpMinusOne128(unpackedFromD128(t), LOGP1_BASE_E), rounding, ctxnull);
    }

    // 10^x - 1 for a finite non-zero x.
    private static d128 exp10M1FNZ(d128 x, Round rounding, context? ctxnull)
    {
        if (!d128.d128_signFlag(x) && (cmpMagFnzFnz(x, D128_EXP10M1_OVERFLOW) > 0))
        {
            return finalizeOverflow_ctxnull(false, rounding, ctxnull); // x > 6200
        }
        if (fixedPointExpMinusOne(out d128 r, x, FIXED_POINT_BASE_10, rounding, ctxnull))
        {
            return r;
        }
        // x <= -10^6 is -1 and a little, as for x = -10^6.
        d128 t = (d128.d128_sciExp(x) >= 6) ? D128_MINUS_ONE_MILLION : x;
        return roundUnroundedResult_ctxnull(multiPrecisionExpMinusOne128(unpackedFromD128(t), LOGP1_BASE_10), rounding, ctxnull);
    }

    // 2^x - 1 for a finite non-zero x.
    private static d128 exp2M1FNZ(d128 x, Round rounding, context? ctxnull)
    {
        if (!d128.d128_signFlag(x) && (cmpMagFnzFnz(x, D128_EXP2M1_OVERFLOW) > 0))
        {
            return finalizeOverflow_ctxnull(false, rounding, ctxnull); // x > 21000: 2^x > 10^6321
        }
        if (fixedPointExpMinusOne(out d128 r, x, FIXED_POINT_BASE_2, rounding, ctxnull))
        {
            return r;
        }
        // x <= -10^6 is -1 and a little, as for x = -10^6.
        d128 t = (d128.d128_sciExp(x) >= 6) ? D128_MINUS_ONE_MILLION : x;
        return roundUnroundedResult_ctxnull(multiPrecisionExpMinusOne128(unpackedFromD128(t), LOGP1_BASE_2), rounding, ctxnull);
    }
}

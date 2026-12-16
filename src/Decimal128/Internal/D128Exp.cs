// exp(x) = e^x and exp10(x) = 10^x. A finite non-zero x is computed in fixed point first
// (FixedPointElementary.cs, decimal128-c-libbid's method), which decides nearly every
// result; the rest are computed in multiple precision to as many digits as the rounding
// needs (MultiPrecisionElementary.cs, Go's math/decimal method). Either way the result is
// rounded once: correctly rounded in every rounding direction.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Exp
{
    // --- exp ladder ---

    public static d128 d128_exp_tte(d128 x)
    {
        return d128_exp_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_exp_rnd(d128 x, Round rnd)
    {
        return d128_exp_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_exp_ctx(d128 x, context ctx)
    {
        return d128_exp_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 exp(x) = e^x, computed in fixed point or else in multiple
    // precision, and rounded once: correctly rounded in every rounding direction.
    public static d128 d128_exp_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return expDispatch(x, false, rounding, ctxnull);
    }

    // --- exp10 ladder ---

    public static d128 d128_exp10_tte(d128 x)
    {
        return d128_exp10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_exp10_rnd(d128 x, Round rnd)
    {
        return d128_exp10_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_exp10_ctx(d128 x, context ctx)
    {
        return d128_exp10_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_exp10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp10_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return expDispatch(x, true, rounding, ctxnull);
    }

    private static d128 expDispatch(d128 x, bool isExp10, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        if (d128_isFIN(x))
        {
            if (d128_isZER(x))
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
            if (isExp10 ? fixedPointExp10(x, rounding, ctxnull, out d128 fixedResult)
                        : fixedPointExp(x, rounding, ctxnull, out fixedResult))
            {
                return fixedResult;
            }
            UnpackedDecimal d = unpackedFromD128(x);
            UnroundedResult r = isExp10 ? multiPrecisionExp10_128(d) : multiPrecisionExp128(d);
            return roundUnroundedResult_ctxnull(r, rounding, ctxnull);
        }
        if (d128_isNAN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isINF(x));
        if (d128_signFlag(x))
        {
            return d128_zero(false, 0);                  // exp(-inf) = +0
        }
        return D128_POS_INFINITY;                        // exp(+inf) = +inf
    }
}

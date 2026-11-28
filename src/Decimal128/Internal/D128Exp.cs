// exp(x) = e^x and exp10(x) = 10^x. The finite non-zero magnitude is computed in the
// 48-digit D48 domain (D128ExpD48: range reduction, a [12/12] Pade approximation,
// three squarings), then rounded once into D128 with the caller's rounding. A
// non-special exp/exp10 result is irrational, hence always INEXACT. Correctly rounded
// except in the documented 1-ulp gap for arguments very close to 0 in directed modes
// (CrossPlatformArchitecture.md Section 12, "Transcendental Accuracy").

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ExpD48;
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
    // IEEE 754-2019 Section 9.2 exp(x) = e^x. The finite nonzero magnitude is
    // computed in the 48-digit D48 domain (range reduction, a [12/12] Pade
    // approximant, three squarings), then rounded once with the caller's rounding.
    // A non-special result is irrational, hence always inexact. Correctly rounded,
    // except within the documented 1-ulp gap (CrossPlatformArchitecture.md,
    // "Transcendental accuracy").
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
            return isExp10
                ? exp10ImplFNZ_d48(x, rounding, ctxnull)
                : expImplFNZ_d48(x, rounding, ctxnull);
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

// Natural log and base-10 log. The finite non-zero magnitude is computed in the
// 48-digit D48 domain (D128LogD48: argument reduction, square-root reduction, an
// [11/12] Pade approximation), then rounded once into D128 with the caller's rounding.
// Correctly rounded except in the documented 1-ulp gap for arguments very close to 1
// in directed modes (CrossPlatformArchitecture.md Section 12, "Transcendental
// Accuracy").

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Log
{
    // --- ln ladder ---

    public static d128 d128_ln_tte(d128 x)
    {
        return d128_ln_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_ln_rnd(d128 x, Round rnd)
    {
        return d128_ln_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_ln_ctx(d128 x, context ctx)
    {
        return d128_ln_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 log(x), the natural logarithm. The finite nonzero
    // magnitude is computed in the 48-digit D48 domain (argument reduction,
    // square-root reduction, an [11/12] Pade approximant), then rounded once with
    // the caller's rounding. Correctly rounded, except within the documented 1-ulp
    // gap (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_ln_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_ln_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logDispatch(x, false, rounding, ctxnull);
    }

    // --- log10 ladder ---

    public static d128 d128_log10_tte(d128 x)
    {
        return d128_log10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_log10_rnd(d128 x, Round rnd)
    {
        return d128_log10_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_log10_ctx(d128 x, context ctx)
    {
        return d128_log10_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_log10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_log10_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logDispatch(x, true, rounding, ctxnull);
    }

    // The IEEE 754-2019 Section 9.2 special cases of log and log10 (zero,
    // negative, NaN, infinity, and log10 of an exact power of ten); any other
    // finite x goes to logImplFNZ.
    private static d128 logDispatch(d128 x, bool isLog10, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        if (d128_isFIN(x))
        {
            if (d128_isZER(x))
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, true);   // log(±0) = -inf
            }
            if (d128_signFlag(x))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
            }
            if (isLog10 && isExactPowerOf10(x))
            {
                return d128_fromInt64(d128_sciExp(x));       // log10(10^n) = n exactly
            }
            return logImplFNZ(x, isLog10, rounding, ctxnull);
        }
        if (d128_isNAN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isINF(x));
        if (d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
        }
        return D128_POS_INFINITY;                              // log(+inf) = +inf
    }

    // The D48 magnitude (D128LogD48), rounded once into D128.
    private static d128 logImplFNZ(d128 x, bool isLog10, Round rounding, context? ctxnull)
    {
        D48 r = D128LogD48.d48_logMagnitude(D128LogD48.d48_fromD128(x, false), isLog10);
        d128 result = D48Decide.finalizeD48_ctxnull(r, rounding, ctxnull);

        // A non-zero ln/log10 of a finite value is irrational -- always INEXACT. The final
        // round usually sets it, but when the 48-digit value lands on an exact-looking
        // value the round sees no residue, so force the flag. (r == 0 is the lone exact
        // case, ln(1) = 0; log10 exacts are power-of-10 fast-pathed in logDispatch.) ln /
        // log10 have no exact rule beyond those, so they don't run the boundary test: a
        // result near a rounding boundary is rounded as is (the documented 1-ulp gap near
        // 1, CrossPlatformArchitecture.md).
        if (D48.d48_isZero(r))
        {
            return result;
        }
        return D48Decide.d48_forceInexact(result, ctxnull);
    }

    /// True iff x is exactly an integer power of ten (1*10^n) -- the log10 fast path.
    internal static bool isExactPowerOf10(d128 x)
    {
        int digitLen = d128_digitLen(x);
        U128 c = d128_u128(x);
        return cmp_int_128x128_pow10(c.dw0, c.dw1, digitLen - 1) == 0;
    }
}

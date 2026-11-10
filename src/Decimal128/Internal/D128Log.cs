// Natural log and base-10 log (IEEE 754-2019 §9.2). The finite non-zero magnitude
// is computed in the 38-digit D38 domain via a [9,9] Padé rational approximation
// after argument reduction, then lowered to D128 with the caller's rounding.
// Transliterated from the Swift Core D128Log.swift.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38AddSub;
using static Decimal128.Internal.D38Div;
using static Decimal128.Internal.D38Fma;
using static Decimal128.Internal.D38Sqrt;
using static Decimal128.Internal.D38Compare;
using static Decimal128.Internal.D128LogConstants;

namespace Decimal128.Internal;

internal static class D128Log
{
    // --- ln ladder ---
    public static d128 d128_ln_tte(d128 x) => d128_ln_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_ln_rnd(d128 x, Round rnd) => d128_ln_rnd_ctxnull(x, rnd, null);
    public static d128 d128_ln_ctx(d128 x, context ctx) => d128_ln_rnd_ctxnull(x, ctx.round, ctx);
    public static d128 d128_ln_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
        => logDispatch(x, false, rounding, ctxnull);

    // --- log10 ladder ---
    public static d128 d128_log10_tte(d128 x) => d128_log10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_log10_rnd(d128 x, Round rnd) => d128_log10_rnd_ctxnull(x, rnd, null);
    public static d128 d128_log10_ctx(d128 x, context ctx) => d128_log10_rnd_ctxnull(x, ctx.round, ctx);
    public static d128 d128_log10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
        => logDispatch(x, true, rounding, ctxnull);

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
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER);
            }
            if (isLog10 && isExactPowerOf10(x))
            {
                return d128_fromInt64(d128_sciExp(x));       // log10(10^n) = n exactly
            }
            return D48Switch.USE_D48 ? logImplFNZ(x, isLog10, rounding, ctxnull)
                                     : d38_logImplFNZ(x, isLog10, rounding, ctxnull);
        }
        if (d128_isNAN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isINF(x));
        if (d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER);
        }
        return D128_POS_INFINITY;                              // log(+inf) = +inf
    }

    // The D48 magnitude (D128LogD48), rounded once into D128 (Swift D128Log.swift
    // logImplFNZ).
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

    private static d128 d38_logImplFNZ(d128 x, bool isLog10, Round rounding, context? ctxnull)
    {
        D38 xd = new D38(false, d128_qExp(x), d128_coeffLo64(x), d128_hi49(x));
        D38 r = d38_logMagnitude(xd, isLog10);

        d128 result = finalize_128_ctxnull(d38_signFlag(r), d38_qExp(r), d38_u128(r), Residue.EXACT, rounding, ctxnull);

        // A non-zero ln/log10 of a finite value is irrational -> always INEXACT.
        if (d38_isZero(r))
        {
            return result;
        }
        if (ctxnull is context ctx)
        {
            return ctxSignalInexact_ctxnull(ctx, result);
        }
        return result;
    }

    /// The 38-digit ln / log10 of a positive finite-nonzero value, before lowering
    /// to D128. `pow` consumes this directly. `xd` is the sign-stripped operand.
    public static D38 d38_logMagnitude(D38 xd, bool isLog10)
    {
        int eExp = d38_sciExp(xd);
        int k = d38_extractKMostSigDigitRounded(xd);
        if (k == 10) { k = 1; eExp += 1; }

        D38 divisor = new D38(false, eExp, (long)k, 0);
        D38 cPrime = d38_divide(xd, divisor);

        D38 zArg = d38_subtract(cPrime, D38_ONE);
        int sqrtCount = 0;
        while (d38_cmpMag(zArg, D38_Z_THRESHOLD) >= 0)
        {
            cPrime = d38_sqrt(cPrime);
            zArg = d38_subtract(cPrime, D38_ONE);
            sqrtCount += 1;
        }

        D38[] pWeights = isLog10 ? padeLog10PWeights : padeLnPWeights;
        D38 r = d38_padeEval(zArg, pWeights, padeLogQWeights);
        r = d38_multiply(r, zArg);                        // log(c'^(1/2^N)) ~ z*P(z)/Q(z)
        D38 twoPowN = d38_fromInt32(1 << sqrtCount);      // 2^N
        D38 eVal = d38_fromInt32(eExp);

        if (isLog10)
        {
            // log10(x) = 2^N*r + log10(k) + e
            r = d38_fma(r, twoPowN, D38_LOG10_TABLE[k]);
            r = d38_add(r, eVal);
        }
        else
        {
            // ln(x) = 2^N*r + ln(k) + e*ln(10)
            r = d38_fma(r, twoPowN, D38_LN_TABLE[k]);
            r = d38_fma(eVal, D38_LN10, r);
        }
        return r;
    }

    /// [9,9] Padé: P(z)/Q(z) via Horner with fused multiply-adds. Shared by
    /// ln/log10 and exp/exp10.
    public static D38 d38_padeEval(D38 zArg, D38[] P, D38[] Q)
    {
        D38 pAcc = P[P.Length - 1];
        for (int i = P.Length - 2; i >= 0; i--) { pAcc = d38_fma(pAcc, zArg, P[i]); }

        D38 qAcc = Q[Q.Length - 1];
        for (int i = Q.Length - 2; i >= 0; i--) { qAcc = d38_fma(qAcc, zArg, Q[i]); }

        return d38_divide(pAcc, qAcc);
    }

    /// The leading decimal digit of x rounded to nearest (ties away), in [1,10].
    private static int d38_extractKMostSigDigitRounded(D38 x)
    {
        int digitLen = d38_digitLen(x);
        if (digitLen == 1)
        {
            return (int)x.coeffLo64;
        }
        var qr = div_128_pow10_checked_q128res(d38_u128(x), digitLen - 1);
        long d = qr.quotDw0;
        if (qr.residue == Residue.HALF || qr.residue == Residue.GT_HALF)
        {
            d += 1;                                       // ties away from zero
        }
        return (int)d;
    }

    /// True iff x is exactly an integer power of ten (1*10^n) — the log10 fast path.
    private static bool isExactPowerOf10(d128 x)
    {
        int digitLen = d128_digitLen(x);
        U128 c = d128_u128(x);
        return cmp_int_128x128_pow10(c.dw0, c.dw1, digitLen - 1) == 0;
    }
}

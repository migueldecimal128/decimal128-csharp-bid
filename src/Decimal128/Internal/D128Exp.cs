// exp(x) = e^x and exp10(x) = 10^x (IEEE 754-2019 §9). The finite non-zero
// magnitude is a [9,9] Padé approximation in the 38-digit D38 domain after range
// reduction, lowered to D128 with the caller's rounding. A non-special result is
// irrational, hence always INEXACT. Transliterated from the Swift Core D128Exp.swift.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38Div;
using static Decimal128.Internal.D38AddSub;
using static Decimal128.Internal.D38Fma;
using static Decimal128.Internal.D38RoundToIntegral;
using static Decimal128.Internal.D128Log;
using static Decimal128.Internal.D128ExpConstants;
using static Decimal128.Internal.D128LogConstants;

namespace Decimal128.Internal;

internal static class D128Exp
{
    // --- exp ladder ---
    public static d128 d128_exp_tte(d128 x) => d128_exp_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_exp_rnd(d128 x, Round rnd) => d128_exp_rnd_ctxnull(x, rnd, null);
    public static d128 d128_exp_ctx(d128 x, context ctx) => d128_exp_rnd_ctxnull(x, ctx.round, ctx);
    public static d128 d128_exp_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
        => expDispatch(x, false, rounding, ctxnull);

    // --- exp10 ladder ---
    public static d128 d128_exp10_tte(d128 x) => d128_exp10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_exp10_rnd(d128 x, Round rnd) => d128_exp10_rnd_ctxnull(x, rnd, null);
    public static d128 d128_exp10_ctx(d128 x, context ctx) => d128_exp10_rnd_ctxnull(x, ctx.round, ctx);
    public static d128 d128_exp10_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
        => expDispatch(x, true, rounding, ctxnull);

    private static d128 expDispatch(d128 x, bool isExp10, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        if (d128_isFIN(x))
        {
            if (d128_isZER(x))
            {
                return d128_fromInt64(1);                  // exp(±0) = 1 exactly
            }
            if (D48Switch.USE_D48)
            {
                return isExp10
                    ? D128ExpD48.exp10ImplFNZ_d48(x, rounding, ctxnull)
                    : D128ExpD48.expImplFNZ_d48(x, rounding, ctxnull);
            }
            return isExp10
                ? exp10ImplFNZ(x, rounding, ctxnull)
                : expImplFNZ(x, rounding, ctxnull);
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

    private static d128 expImplFNZ(d128 x, Round rounding, context? ctxnull)
    {
        // |x| >= 10^6: exp definitely overflows (x>0) or underflows to 0 (x<0).
        if (d128_sciExp(x) >= 6)
        {
            return d128_signFlag(x) ? transcendentalUnderflow(rounding, ctxnull)
                                         : transcendentalOverflow(rounding, ctxnull);
        }
        D38 xd = new D38(d128_signFlag(x), d128_qExp(x), d128_coeffLo64(x), d128_hi49(x));

        // Range reduction: n = round(x / ln10), r = x - n*ln10.
        D38 nDec = d38_roundToIntegralTiesToAway(d38_divide(xd, D38_LN10));
        int n = (int)d38_toLongOrMin(nDec);
        D38 r = xd;
        if (n != 0)
        {
            long nMag = unchecked((long)(ulong)System.Math.Abs((long)n));
            U256 nLn10 = mul_256_256x256(
                U256_LN10_50_COEFF.dw0, U256_LN10_50_COEFF.dw1, U256_LN10_50_COEFF.dw2, U256_LN10_50_COEFF.dw3,
                nMag, 0, 0, 0);
            r = d38_addWide(
                d38_signFlag(xd), d38_qExp(xd), new U256(xd.coeffLo64, xd.coeffHi64, 0, 0),
                n > 0, LN10_50_QEXP, nLn10);                  // op2 = -(n*ln10)
        }

        // exp(r) = exp(r/8)^8 — three squarings.
        D38 rPrime = d38_divide(r, D38_EIGHT);
        D38 e = d38_padeEval(rPrime, padeExpPWeights, padeExpQWeights);
        e = d38_square(e); e = d38_square(e); e = d38_square(e);

        d128 result = finalize_128_ctxnull(false, d38_qExp(e) + n, d38_u128(e), Residue.EXACT, rounding, ctxnull);
        return forceInexact(result, ctxnull);
    }

    private static d128 exp10ImplFNZ(d128 x, Round rounding, context? ctxnull)
    {
        D38 xd = new D38(d128_signFlag(x), d128_qExp(x), d128_coeffLo64(x), d128_hi49(x));
        return d128_exp10_from_d38(xd, rounding, ctxnull);
    }

    /// 10^xd for a 38-digit argument, lowered to D128 with the caller's rounding.
    /// `pow` feeds the full-precision `y * log10(x)` product directly (rounded once).
    public static d128 d128_exp10_from_d38(D38 xd, Round rounding, context? ctxnull)
    {
        // Exact fast path: 10^(integer) is exact.
        long l = d38_toLongOrMin(xd);
        if (l != long.MinValue)
        {
            if (l > 6144) { return transcendentalOverflow(rounding, ctxnull); }
            if (l < -6176) { return transcendentalUnderflow(rounding, ctxnull); }
            return finalize_128_ctxnull(false, (int)l, U128.fromLoHi_128_64x64(1, 0), Residue.EXACT, rounding, ctxnull);
        }

        // Range reduction: n = round(x), r = x - n in [-0.5, 0.5] (exact, no ln10).
        D38 nDec = d38_roundToIntegralTiesToAway(xd);
        long nLong = d38_toLongOrMin(nDec);
        if (nLong == long.MinValue)
        {
            return d38_signFlag(xd) ? transcendentalUnderflow(rounding, ctxnull) : transcendentalOverflow(rounding, ctxnull);
        }
        if (nLong > 6200) { return transcendentalOverflow(rounding, ctxnull); }
        if (nLong < -6200) { return transcendentalUnderflow(rounding, ctxnull); }
        int n = (int)nLong;
        D38 r = d38_subtract(xd, nDec);

        // 10^r = 10^(r/8)^8 — three squarings.
        D38 rPrime = d38_divide(r, D38_EIGHT);
        D38 z = d38_padeEval(rPrime, padeExp10PWeights, padeExp10QWeights);
        z = d38_square(z); z = d38_square(z); z = d38_square(z);

        d128 result = finalize_128_ctxnull(false, d38_qExp(z) + n, d38_u128(z), Residue.EXACT, rounding, ctxnull);
        return forceInexact(result, ctxnull);
    }

    // A non-special exp/exp10 result is irrational, hence inexact; force the flag
    // for the rare exact-looking 38-digit landing.
    private static d128 forceInexact(d128 d, context? ctxnull)
    {
        if (ctxnull is context ctx)
        {
            return ctxSignalInexact_ctxnull(ctx, d);
        }
        return d;
    }

    private static d128 transcendentalOverflow(Round rounding, context? ctxnull)
        => finalizeOverflow_ctxnull(false, rounding, ctxnull);

    private static d128 transcendentalUnderflow(Round rounding, context? ctxnull)
        => finalizeUnderflowFullySwamped(false, rounding, ctxnull);
}

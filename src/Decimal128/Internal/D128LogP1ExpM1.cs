// IEEE 754-2019 Section 9.2 lnp1, log2p1, log10p1, expm1, exp10m1
// (LogP1ExpM1WorkOrder.md), each in D48 with one final rounding. Correctly rounded
// except in the documented 1-ulp gap (CrossPlatformArchitecture.md Section 12,
// "Transcendental Accuracy").
//
// Log family, L = ln(1 + x): |x| < 10^-5 runs the log1p series on x (exact in D48,
// accurate relative to x however small); otherwise t = 1 + x is formed in D48 -- exact
// for 10^-5 <= |x| < 10^48 -- and d48_logMagnitude(t) sees t - 1 = x exactly. log10p1
// / log2p1 divide L by ln 10 / ln 2.
//
// Exp family: |x| < 10^-5 runs the expm1 series (on x * ln10 for exp10m1); otherwise
// the exp / exp10 kernel gives S = e^x / 10^x and r = S - 1 in D48, with the ambiguity
// bound scaled by the digits the subtraction cancels.
//
// A result near a rounding boundary goes, in order, to the exact rules, the tiny
// rules, then R2 / RN / RP (LogP1ExpM1WorkOrder.md Section 3); one none of them
// decides is rounded as is.

using System.Numerics;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48AddSub;
using static Decimal128.Internal.D48Compare;
using static Decimal128.Internal.D48Decide;
using static Decimal128.Internal.D48Div;
using static Decimal128.Internal.D48Fma;
using static Decimal128.Internal.D48RoundToIntegral;
using static Decimal128.Internal.D48ExpConstants;
using static Decimal128.Internal.D48LogConstants;
using static Decimal128.Internal.D128LogD48;
using static Decimal128.Internal.D128ExpD48;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.D128Log;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128LogP1ExpM1
{
    private static readonly D48 D48_EXP10M1_MINUS_ONE = d48_fromInt32(50);
    private static readonly D48 D48_EXP10M1_OVERFLOW = d48_fromInt32(6200);
    private static readonly d128 D128_LOGP1_ONE = d128.d128_fromInt64(1);
    // Ambiguity bounds, in units of the D48 result's 48th digit (§2; Phase 0 maxima:
    // series 6, log kernel 570, exp kernel 45 units of S). The +1 is the divide by
    // ln 10 / ln 2 (log family).
    private static readonly U320 E_SERIES_D48 = new U320(100L);
    private static readonly U320 E_LOG_D48 = new U320(10_000L);

    // The series / kernel switch: |x| < 10^-5, i.e. sciExp(x) < -5.
    private const int SERIES_SCI_EXP = -5;
    // R2 holds for sciExp(x) < R2_SCI_EXP (Phase 0: valid through −18, fails at −17).
    private const int R2_SCI_EXP = -17;
    // RN holds for sciExp(δ) + k < RN_SCI_EXP (valid through −36, fails at −35).
    private const int RN_SCI_EXP = -35;

    private const int LOGP1_BASE_E = 0;
    private const int LOGP1_BASE_2 = 2;
    private const int LOGP1_BASE_10 = 10;

    // --- lnp1 / log2p1 / log10p1 ladders ---

    public static d128 d128_lnp1_tte(d128 x)
    {
        return d128_lnp1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_lnp1_rnd(d128 x, Round rnd)
    {
        return d128_lnp1_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_lnp1_ctx(d128 x, context ctx)
    {
        return d128_lnp1_rnd_ctxnull(x, ctx.round, ctx);
    }
    // IEEE 754-2019 Section 9.2 lnp1(x) = ln(1 + x), computed in D48 with one
    // final rounding: accurate for x near 0, where ln(1 + x) composed in
    // decimal128 loses digits. Correctly rounded, except within the documented
    // 1-ulp gap (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_lnp1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_lnp1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        return logP1Dispatch(x, LOGP1_BASE_E, rounding, ctxnull);
    }

    public static d128 d128_log2p1_tte(d128 x)
    {
        return d128_log2p1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_log2p1_rnd(d128 x, Round rnd)
    {
        return d128_log2p1_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_log2p1_ctx(d128 x, context ctx)
    {
        return d128_log2p1_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_log2p1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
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

    public static d128 d128_log10p1_tte(d128 x)
    {
        return d128_log10p1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_log10p1_rnd(d128 x, Round rnd)
    {
        return d128_log10p1_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_log10p1_ctx(d128 x, context ctx)
    {
        return d128_log10p1_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_log10p1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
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

    // --- expm1 / exp10m1 ladders ---

    public static d128 d128_expm1_tte(d128 x)
    {
        return d128_expm1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_expm1_rnd(d128 x, Round rnd)
    {
        return d128_expm1_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_expm1_ctx(d128 x, context ctx)
    {
        return d128_expm1_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_expm1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_expm1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x)) { return x; }                    // expm1(±0) = ±0
            return expM1FNZ(x, rounding, ctxnull);
        }
        return expM1NonFinite(x, ctxnull);
    }

    public static d128 d128_exp10m1_tte(d128 x)
    {
        return d128_exp10m1_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_exp10m1_rnd(d128 x, Round rnd)
    {
        return d128_exp10m1_rnd_ctxnull(x, rnd, null);
    }
    public static d128 d128_exp10m1_ctx(d128 x, context ctx)
    {
        return d128_exp10m1_rnd_ctxnull(x, ctx.round, ctx);
    }
    public static d128 d128_exp10m1_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_exp10m1_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x)) { return x; }                    // exp10m1(±0) = ±0
            return exp10M1FNZ(x, rounding, ctxnull);
        }
        return expM1NonFinite(x, ctxnull);
    }

    // --- Special values (IEEE 754-2019 §9.2, LP-6) ---

    // Log family: -1 -> -inf with divideByZero; below -1 (and -inf) -> invalid; +inf -> +inf.
    private static d128 logP1Dispatch(d128 x, int b, Round rounding, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x)) { return x; }                    // ±0, sign and exponent kept
            if (d128.d128_signFlag(x))
            {
                int cmp = cmpMagFnzFnz(x, D128_LOGP1_ONE);
                if (cmp == 0) { return ctxSignalDivByZero_ctxnull(ctxnull, true); }
                if (cmp > 0) { return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0); }
            }
            return logP1FNZ(x, b, rounding, ctxnull);
        }
        if (d128.d128_isNAN(x)) { return ctxNanOperand1_ctxnull(ctxnull, x); }
        verify("", d128.d128_isINF(x));
        if (d128.d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_LOG_OF_NEG_NUMBER, d128.D128_QNAN0);
        }
        return d128.D128_POS_INFINITY;
    }

    // Exp family: +inf -> +inf, -inf -> -1 exactly, NaN propagates.
    private static d128 expM1NonFinite(d128 x, context? ctxnull)
    {
        if (d128.d128_isNAN(x)) { return ctxNanOperand1_ctxnull(ctxnull, x); }
        verify("", d128.d128_isINF(x));
        return (d128.d128_signFlag(x)) ? d128.d128_fromInt64(-1) : d128.D128_POS_INFINITY;
    }

    // --- Log family ---

    // ln(1 + x) / ln(base) for a finite non-zero x > -1.
    private static d128 logP1FNZ(d128 x, int b, Round rounding, context? ctxnull)
    {
        D48 xd = d48_fromD128(x, d128.d128_signFlag(x));
        bool series = d128.d128_sciExp(x) < SERIES_SCI_EXP;
        D48 t = (series) ? default : d48_add(D48_ONE, xd);         // 1 + x, kernel path only
        D48 l = (series) ? d48_log1pSeries(xd) : d48_logMagnitude(t, false);
        if (b == LOGP1_BASE_E)
        {
            // The kernel path has no rule after it, so (as ln) it skips the test.
            if (series && d48_ambiguous48(l, E_SERIES_D48))
            {
                if (d128.d128_sciExp(x) < TINY_SCI_EXP)
                {
                    return nudgeD128(x, false, rounding, ctxnull);  // x − x²/2: x nudged down
                }
                if (secondOrder(x, false, rounding, ctxnull) is d128 r2) { return r2; }
            }
            return d48_forceInexact(finalizeD48_ctxnull(l, rounding, ctxnull), ctxnull);
        }
        D48 r = d48_divide(l, (b == LOGP1_BASE_10) ? D48_LN10 : D48_LN_TABLE[2]);
        // The series path has no rule (x/ln2, x/ln10 are irrational): only the kernel
        // path runs the test.
        if (!series && d48_ambiguous48(r, U320.add_320_320x320(E_LOG_D48, new U320(1L))))
        {
            if (d128.d128_sciExp(x) < 34)
            {
                // 1 + x is exact (t); every exact case is below 10^34.
                if (logP1ExactPower(t, b) is int k) { return d128.d128_fromInt64(k); }
            }
            else if ((b == LOGP1_BASE_10) && isExactPowerOf10(x))
            {
                // RP: log10(10^k + 1) = k + 1/(10^k·ln10) − …: k nudged up.
                return d48_nudge_320(false, 0, new U320(d128.d128_sciExp(x)), true, rounding, ctxnull);
            }
        }
        return d48_forceInexact(finalizeD48_ctxnull(r, rounding, ctxnull), ctxnull);
    }

    // k if the exact t = 1 + x is base^k (base 2 or 10, k != 0), else null.
    private static int? logP1ExactPower(D48 t, int b)
    {
        U320 c = d48_u320(t);
        int q = d48_qExp(t);
        while (true)
        {
            quot320Residue qr = divPow10_q320res_320_recipmul_1(c);
            if (qr.residue != Residue.EXACT) { break; }
            c = qr.quot;
            q += 1;
        }
        if ((c.dw2 | c.dw3 | c.dw4) != 0) { return null; }  // c' >= 2^128: neither 1, 2^k (k <= 112) nor 5^k (k <= 34)
        UInt128 u = ((UInt128)(ulong)c.dw1 << 64) | (ulong)c.dw0;
        if (b == LOGP1_BASE_10) { return ((u == 1) && (q != 0)) ? q : null; }
        if (q == 0)
        {
            // t = c': a power of two other than 1
            return ((u != 1) && ((u & (u - 1)) == 0)) ? (int)UInt128.TrailingZeroCount(u) : null;
        }
        if ((q > 0) || (q < -34)) { return null; }           // c'·10^q has a factor 5; 2^k needs k >= −34
        UInt128 p = 1;                                       // t = 2^q = 5^−q · 10^q; 5^34 < 2^80
        int i = 0;
        while (i < -q) { p *= 5; i += 1; }
        return (u == p) ? q : null;
    }

    // --- Exp family ---

    // expm1(x) = x*sum x^(k-1)/k!, Horner in D48 (D48_EXPM1_WEIGHTS, 9 terms): 48 digits
    // relative to x for |x| < 10^-5.
    internal static D48 d48_expm1Series(D48 x)
    {
        D48[] w = D48_EXPM1_WEIGHTS;
        D48 acc = w[w.Length - 1];
        int k = w.Length - 2;
        while (k >= 0) { acc = d48_fma(acc, x, w[k]); k -= 1; }
        return d48_multiply(acc, x);
    }

    // e^x - 1 for a finite non-zero x.
    private static d128 expM1FNZ(d128 x, Round rounding, context? ctxnull)
    {
        bool neg = d128.d128_signFlag(x);
        int sci = d128.d128_sciExp(x);
        if (!neg && (sci >= 6)) { return finalizeOverflow_ctxnull(false, rounding, ctxnull); }
        if (neg && (sci >= 2)) { return minusOnePlusTiny(rounding, ctxnull); }   // x <= −100: e^x < 10^-43
        if (sci < SERIES_SCI_EXP)
        {
            D48 r = d48_expm1Series(d48_fromD128(x, neg));
            if (d48_ambiguous48(r, E_SERIES_D48))
            {
                if (sci < TINY_SCI_EXP)
                {
                    return nudgeD128(x, true, rounding, ctxnull);   // x + x²/2: x nudged up
                }
                if (secondOrder(x, true, rounding, ctxnull) is d128 v) { return v; }
            }
            return d48_forceInexact(finalizeD48_ctxnull(r, rounding, ctxnull), ctxnull);
        }
        return expM1Kernel(expScaled_d48(x), false, default, rounding, ctxnull);
    }

    // 10^x - 1 for a finite non-zero x.
    private static d128 exp10M1FNZ(d128 x, Round rounding, context? ctxnull)
    {
        if (d128_isExactIntegral(x)) { return exp10M1Integer(x, rounding, ctxnull); }
        bool neg = d128.d128_signFlag(x);
        D48 xd = d48_fromD128(x, neg);
        if (!neg && (d48_cmpMag(xd, D48_EXP10M1_OVERFLOW) > 0))
        {
            return finalizeOverflow_ctxnull(false, rounding, ctxnull);    // x > 6200
        }
        if (neg && (d48_cmpMag(xd, D48_EXP10M1_MINUS_ONE) > 0))
        {
            return minusOnePlusTiny(rounding, ctxnull);                    // x < −50
        }
        if (d128.d128_sciExp(x) < SERIES_SCI_EXP)
        {
            // u = x·ln10 is irrational: no rule applies, so no ambiguity test.
            D48 r = d48_expm1Series(d48_multiply(xd, D48_LN10));
            return d48_forceInexact(finalizeD48_ctxnull(r, rounding, ctxnull), ctxnull);
        }
        return expM1Kernel(exp10Scaled_d48(xd), true, xd, rounding, ctxnull);
    }

    // r = S - 1 for the kernel's S = z*10^n, rounded once. The bound scales with
    // the digits the subtraction cancels: E_EXP_D48*10^max(0, sciExp(S) - sciExp(r))
    // + 1 units of r's 48th digit. `xd` is exp10m1's argument (for RN), nil for expm1.
    private static d128 expM1Kernel(Scaled s, bool isExp10m1, D48 xd, Round rounding, context? ctxnull)
    {
        D48 bigS = d48_fromSignQExp_64x64x64(false, d48_qExp(s.z) + s.n, s.z.coeffDw0, s.z.coeffDw1, s.z.coeffDw2);
        D48 r = d48_subtract(bigS, D48_ONE);
        int shift = Math.Max(0, d48_sciExp(bigS) - d48_sciExp(r));
        U320 e = U320.add_320_320x320(mulPow10_320(E_EXP_D48, shift), new U320(1L));
        if (d48_ambiguous48(r, e))
        {
            if (d48_sciExp(bigS) < TINY_SCI_EXP) { return minusOnePlusTiny(rounding, ctxnull); }
            if (isExp10m1)
            {
                if (nearNegativeInteger(xd, rounding, ctxnull) is d128 v) { return v; }
            }
        }
        return d48_forceInexact(finalizeD48_ctxnull(r, rounding, ctxnull), ctxnull);
    }

    // exp10m1's integer exit (LP-4): 10^k - 1 exact for |k| <= 34 (99...9 at exponent
    // 0, -0.99...9 at exponent k); 10^k nudged down for k >= 35; -1 nudged up for
    // k <= -35. Never through D48: for |k| >= 48 the D48 10^k - 1 is rounded.
    private static d128 exp10M1Integer(d128 x, Round rounding, context? ctxnull)
    {
        bool neg = d128.d128_signFlag(x);
        long k = (d128.d128_sciExp(x) >= 10) ? ((neg) ? -1_000_000_000L : 1_000_000_000L)
                                             : d48_toLongOrMin(d48_fromD128(x, neg));
        if (k > 6145) { return finalizeOverflow_ctxnull(false, rounding, ctxnull); }
        if (k > 34) { return d48_nudge_320(false, (int)k, new U320(1L), false, rounding, ctxnull); }
        if (k < -34) { return minusOnePlusTiny(rounding, ctxnull); }
        U128 nines = new U128(new System.UInt128((ulong)pow10_128_dw1((int)Math.Abs(k)), (ulong)pow10_128_dw0((int)Math.Abs(k))) - 1);
        return (k > 0) ? d128.d128Pack(false, 0, nines.dw0, nines.dw1)
                       : d128.d128Pack(true, (int)k, nines.dw0, nines.dw1);
    }

    // RN (Section 3): exp10m1 at x = k + delta, k = round(x) in [-34, -1], sciExp(delta) + k <
    // RN_SCI_EXP: 10^x - 1 = (10^k - 1) + 10^k*(10^delta - 1), whose second term is below
    // D48's resolution; the result is 10^k - 1 nudged by delta's sign. nil otherwise.
    private static d128? nearNegativeInteger(D48 xd, Round rounding, context? ctxnull)
    {
        if (!d48_signFlag(xd)) { return null; }
        D48 kd = d48_roundToIntegralTiesToAway(xd);
        long k = d48_toLongOrMin(kd);
        if ((k < -34) || (k > -1)) { return null; }
        D48 delta = d48_subtract(xd, kd);                     // exact: x has at most 34 digits
        if (d48_isZero(delta) || (d48_sciExp(delta) + k >= RN_SCI_EXP)) { return null; }
        U320 nines = U320.sub_320_320x320(mulPow10_320(new U320(1L), (int)-k), new U320(1L));
        return d48_nudge_320(true, (int)k, nines, !d48_signFlag(delta), rounding, ctxnull);
    }

    // --- Shared rules ---

    // -1 + tiny (Inexact): e^x or 10^x below every rounding step of -1.
    private static d128 minusOnePlusTiny(Round rounding, context? ctxnull)
    {
        return d48_nudge_320(true, 0, new U320(1L), true, rounding, ctxnull);
    }

    // The decimal128 x nudged toward +inf (`up`) or -inf: the tiny rules.
    private static d128 nudgeD128(d128 x, bool up, Round rounding, context? ctxnull)
    {
        U128 c = d128.d128_u128(x);
        return d48_nudge_320(d128.d128_signFlag(x), d128.d128_qExp(x), new U320(c.dw0, c.dw1, 0L, 0L, 0L), up,
                             rounding, ctxnull);
    }

    // R2 (Section 3), lnp1 / expm1 series path, TINY_SCI_EXP <= sciExp(x) < R2_SCI_EXP, x of
    // at most 8 significant digits: v2 = x -/+ x^2/2 (lnp1 -, expm1 +), exact, nudged
    // toward x's sign (the x^3 term has x's sign in both). Only such x can put v2 on
    // a decimal128 point or midpoint. nil when the gate fails.
    private static d128? secondOrder(d128 x, bool isExpm1, Round rounding, context? ctxnull)
    {
        if (d128.d128_sciExp(x) >= R2_SCI_EXP) { return null; }
        UInt128 c = d128.d128_u128(x).Value;
        int q = d128.d128_qExp(x);
        while (c % 10 == 0) { c /= 10; q += 1; }
        if (c >= 100_000_000) { return null; }
        // x = c·10^q, x²/2 = 5c²·10^(2q−1): v2 = ±(c·10^(1−q) ± 5c²)·10^(2q−1), with
        // 1 − q = digitLen(c) − sciExp(x) <= 8 + 35, so the lead stays below 10^51.
        long cl = (long)c;
        U320 lead = mulPow10_320(new U320(cl), 1 - q);
        U320 half = new U320(5 * cl * cl);                    // 5c² < 5·10^16
        bool neg = d128.d128_signFlag(x);
        U320 mag = (isExpm1 != neg) ? U320.add_320_320x320(lead, half) : U320.sub_320_320x320(lead, half);
        return d48_nudge_320(neg, 2 * q - 1, mag, !neg, rounding, ctxnull);
    }
}

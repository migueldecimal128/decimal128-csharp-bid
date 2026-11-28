// IEEE 754-2019 Section 9.2 compound(x, n) = (1+x)^n for x >= -1 and integer n.
// Form t = 1+x, reject x < -1, then raise t to the n -- never from a t rounded to 34
// digits, whose error the power multiplies by |n| (CompoundD48OnePlusXWorkOrder.md).
// Three cases by the digit span of 1 + x:
//   - at most 34 digits: t is an exact D128, so the D128 add and pown are already
//     correctly rounded (the fast path, and the common case for rates);
//   - 35..48 digits: t is exact in D48;
//   - more than 48: t is 1 + x rounded to odd at 48 digits, which keeps the side
//     of the dropped part for the final rounding in the directed modes.
// Past the fast path, t^n runs on pown's D48 bodies (n = 2 and n = -1 included,
// CX-3) and is rounded once; n = 1 is the single D128 add. x = -1 (t = 0) and the
// special classes are handled directly; a zero result carries the preferred
// exponent |n| * min(0, Q(x)), clamped to the exponent range.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Compound
{
    private static readonly D48 D48_COMPOUND_ONE = D48.d48_fromInt32(1);
    private static readonly d128 D128_COMPOUND_ONE = d128.d128_fromInt64(1);

    // --- ladder ---

    public static d128 d128_compound_tte(d128 x, int n)
    {
        return d128_compound_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_compound_rnd(d128 x, int n, Round rnd)
    {
        return d128_compound_rnd_ctxnull(x, n, rnd, null);
    }
    public static d128 d128_compound_ctx(d128 x, int n, context ctx)
    {
        return d128_compound_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 compound(x, n) = (1 + x)^n for x >= -1 and integer
    // n. Correctly rounded, except within the documented 1-ulp gap
    // (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_compound_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_compound_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x))
            {
                return d128.d128_fromInt64(1);                    // (1 ± 0)^n = 1
            }
            return compoundFNZ(x, n, rounding, ctxnull);
        }
        if (d128.d128_isNAN(x))
        {
            // compound(x, 0) is 1 for a quiet NaN (IEEE 754-2019 §9.2).
            if (n == 0 && d128.d128_isQNAN(x))
            {
                return d128.d128_fromInt64(1);
            }
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isINF(x));
        if (d128.d128_signFlag(x))
        {
            // -inf is below -1 -> invalid (even for n == 0).
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_COMPOUND_X_LT_NEG_ONE, d128.D128_QNAN0);
        }
        if (n > 0) { return d128.D128_POS_INFINITY; }           // (1 + inf)^(n>0) = +inf
        if (n == 0) { return d128.d128_fromInt64(1); }            // compound(+inf, 0) = 1
        return d128.d128_zero(false, 0);                        // n < 0 -> +0
    }

    private static d128 compoundFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        int span = compoundOnePlusXSpan(x);
        if (span <= 34)
        {
            // 1 + x is an exact D128: the add below never rounds.
            d128 t = d128_add_rnd_ctxnull(D128_COMPOUND_ONE, x, rounding, ctxnull);
            if (d128.d128_signFlag(t) && !d128.d128_isZER(t))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_COMPOUND_X_LT_NEG_ONE, d128.D128_QNAN0);   // x < -1
            }
            if (n == 0) { return d128.d128_fromInt64(1); }
            if (d128.d128_isZER(t)) { return compoundMinusOne(x, n, ctxnull); }
            return compoundZeroResult(x, n, d128_pown_rnd_ctxnull(t, n, rounding, ctxnull));
        }
        // t = 1 + x in D48. Rounding to 48 digits never changes the sign or makes a
        // non-zero sum zero, so the sign and zero tests below are exact.
        D48 t48 = D48AddSub.d48_add(D48_COMPOUND_ONE, D128LogD48.d48_fromD128(x, d128.d128_signFlag(x)));
        if (D48.d48_signFlag(t48) && !D48.d48_isZero(t48))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_COMPOUND_X_LT_NEG_ONE, d128.D128_QNAN0);   // x < -1
        }
        if (n == 0) { return d128.d128_fromInt64(1); }
        if (D48.d48_isZero(t48)) { return compoundMinusOne(x, n, ctxnull); }
        if (n == 1)
        {
            return d128_add_rnd_ctxnull(D128_COMPOUND_ONE, x, rounding, ctxnull);   // one rounding already
        }
        if (span > D48.D48_DIGITS)
        {
            t48 = compoundRoundToOdd(x, t48);
        }
        return compoundZeroResult(x, n, compoundPowerD48(t48, span <= D48.D48_DIGITS, n, rounding, ctxnull));
    }

    // x = -1 exactly (n != 0): +inf with divideByZero for n < 0, else +0 with the
    // preferred exponent floor(n*min(0, Q(x))).
    private static d128 compoundMinusOne(d128 x, int n, context? ctxnull)
    {
        if (n < 0)
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, false);    // +inf
        }
        int nCapped = System.Math.Min(n, 10000);                  // keep the product inside int
        return d128.d128_zero(false, nCapped * System.Math.Min(0, d128.d128_qExp(x)));
    }

    // A zero power takes the preferred exponent floor(|n|*min(0, Q(x))).
    private static d128 compoundZeroResult(d128 x, int n, d128 result)
    {
        if (d128.d128_isZER(result))
        {
            // |n| capped so the product stays in range; Q(x) <= -1 already gives <= -10^4.
            long absN = System.Math.Min(((long)n < 0) ? -(long)n : (long)n, 10_000L);
            int qPreferred = (int)System.Math.Max(System.Math.Min(absN * (long)System.Math.Min(0, d128.d128_qExp(x)), 6111L), -6176L);
            return d128.d128_zero(false, qPreferred);
        }
        return result;
    }

    // t^n (n not in {0, 1}) for t = 1 + x > 0 held in D48, rounded once into
    // decimal128. `tExact`: t is 1 + x exactly (else it is rounded to odd and the
    // result inexact).
    private static d128 compoundPowerD48(D48 t, bool tExact, int n, Round rounding, context? ctxnull)
    {
        // The exact rules need t exact and its stripped coefficient in a U128.
        D48 s = t;
        bool rulesApply = false;
        if (tExact)
        {
            s = compoundStripToU128(t);
            rulesApply = (s.coeffDw2 == 0L);
        }
        if (n > 0)
        {
            bool exact = rulesApply && pown_positiveExactCoeff(new System.UInt128((ulong)s.coeffDw1, (ulong)s.coeffDw0), n);
            return pown_d48Positive(t, n, exact, rounding, ctxnull);
        }
        long absPow = -(long)n;   // int.MinValue safe
        if (rulesApply)
        {
            // The preferred exponent is -absPow*Q(t), from t before stripping.
            d128? exact = pown_negativeExactCoeff(false, new System.UInt128((ulong)s.coeffDw1, (ulong)s.coeffDw0), D48.d48_qExp(s), D48.d48_qExp(t), absPow, rounding, ctxnull);
            if (exact.HasValue) { return exact.Value; }
        }
        return pown_d48Negative(t, absPow, rounding, ctxnull);
    }

    // The digit span of 1 + x: from 10^max(sciExp(x), 0) down to 10^min(qExp(x), 0).
    // A span of at most k means 1 + x is exact in k digits. Over 48 it is not exact:
    // that needs |x| < 10^-14 or x >= 10^48, where nothing cancels. (Cancellation only
    // shortens span-35 sums, x in (-1, -0.1] with qExp -34; they take the D48 path.)
    private static int compoundOnePlusXSpan(d128 x)
    {
        return System.Math.Max(d128.d128_sciExp(x), 0) - System.Math.Min(d128.d128_qExp(x), 0) + 1;
    }

    // 1 + x rounded to odd at 48 digits, from t = 1 + x rounded ties-to-even (span >
    // 48). Round-to-odd truncates and, if anything was dropped, makes the last digit
    // odd: of the two 48-digit neighbours of 1 + x exactly one is odd, and t is one of
    // them. If t is even, step one unit toward 1 + x. The side comes from the residual
    // r = (1 + x) - t, whose inner difference is exact in D48: span > 48 means
    // x >= 10^48 (t - x is a few units of t's last digit) or |x| < 10^-14 (t - 1 has
    // at most 34 digits); the outer one only needs its sign, which rounding keeps.
    private static D48 compoundRoundToOdd(d128 x, D48 t48)
    {
        D48 one = D48_COMPOUND_ONE;
        D48 x48 = D128LogD48.d48_fromD128(x, d128.d128_signFlag(x));
        D48 r = (d128.d128_sciExp(x) >= D48.D48_DIGITS)
            ? D48AddSub.d48_subtract(one, D48AddSub.d48_subtract(t48, x48))
            : D48AddSub.d48_subtract(x48, D48AddSub.d48_subtract(t48, one));
        if (D48.d48_isZero(r)) { return t48; }   // 1 + x was exact after all
        // Put t on the 48-digit grid so a unit is its last digit.
        U320 c = D48.d48_u320(t48);
        int q = D48.d48_qExp(t48);
        int len = U320Pow10.digitLen_320(c);
        if (len < D48.D48_DIGITS)
        {
            c = U320Mul.mulPow10_320(c, D48.D48_DIGITS - len);
            q -= D48.D48_DIGITS - len;
        }
        if ((c.dw0 & 1L) == 0L)
        {
            // t is even: 999...9 is odd, so a step up never reaches 49 digits.
            c = D48.d48_signFlag(r) ? U320.sub_320_320x320(c, new U320(1L)) : U320.add_320_320x320(c, new U320(1L));
        }
        return D48.d48_fromSignQExp_64x64x64(false, q, c.dw0, c.dw1, c.dw2);
    }

    // t with trailing zeros stripped while its coefficient needs the third limb. A
    // stripped coefficient >= 2^128 satisfies neither exact rule for t = 1 + x with a
    // 34-digit x: c'^n < 10^34 fails outright, and c' = 5^b >= 2^128 (b = 56, m = 2)
    // would need x to span at least 39 digits.
    private static D48 compoundStripToU128(D48 t)
    {
        U320 c = D48.d48_u320(t);
        int q = D48.d48_qExp(t);
        while (c.dw2 != 0L)
        {
            quot320Residue qr = DivPow10RecipMul320.divPow10_q320res_320_recipmul_1(c);
            if (qr.residue != Residue.EXACT) { break; }
            c = qr.quot;
            q += 1;
        }
        return D48.d48_fromSignQExp_64x64x64(false, q, c.dw0, c.dw1, c.dw2);
    }
}

// D48 decision helpers: the rounding-boundary test that gates the exact rules, the
// exact-result emitter, the tiny-argument rule, the Inexact signal, and the one
// rounding of a D48 result into decimal128 (finalizeD48_ctxnull). There is no slow
// path: an ambiguous D48 result that no exact rule decides is rounded as is -- the
// documented 1-ulp gap (CrossPlatformArchitecture.md Section 12, "Transcendental
// Accuracy").

using System;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.U320Pow10;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D48;

namespace Decimal128.Internal;

internal static class D48Decide
{
    // True if a value R = coeff*10^qExp, known only to within +/-e units of its last
    // digit, could round differently into decimal128 than R itself: the digits that
    // rounding drops (to 34 digits, or further in the subnormal range) lie within e
    // of 0, of half a unit, or of a whole unit. e == 0 means R is exact.
    //
    // The unit 10^drop is never built as a value (D-4): each comparison against it
    // is cmp_int_320_pow10. tail >= unit - e <=> tail + e >= 10^drop, and (the unit is
    // even) |tail - unit/2| <= e <=> 2*tail - 2e <= 10^drop <= 2*tail + 2e.
    public static bool d48_ambiguous(U320 coeff, int qExp, U320 e)
    {
        if (coeff.isZero || e.isZero) { return false; }
        int len = digitLen_320(coeff);
        int drop = len - 34;
        if (qExp + drop < -6176) { drop = -6176 - qExp; }
        if (drop <= 0) { return true; }                                    // R is representable, the true value is not
        if (drop > 96) { return U320.cmp_int_320x320(coeff, e) <= 0; }     // far below half a unit unless ~0
        U320 q = divPow10_q320res_320_recipmul(coeff, drop).quot;
        U320 tail = U320.sub_320_320x320(coeff, mulPow10_320(q, drop));
        if (U320.cmp_int_320x320(tail, e) <= 0) { return true; }
        if (cmp_int_320_pow10(U320.add_320_320x320(tail, e), drop) >= 0) { return true; }
        U320 twoTail = U320.add_320_320x320(tail, tail);
        U320 twoE = U320.add_320_320x320(e, e);
        if (cmp_int_320_pow10(U320.add_320_320x320(twoTail, twoE), drop) < 0) { return false; }
        if (U320.cmp_int_320x320(twoTail, twoE) <= 0) { return true; }
        return cmp_int_320_pow10(U320.sub_320_320x320(twoTail, twoE), drop) <= 0;
    }

    // Emit an exact result c*10^q (c with trailing zeros stripped) at the exponent
    // closest to `preferred`: pad zeros toward it, at most to 34 digits and not
    // below Etiny (IEEE 754-2019 Section 5.2 / the D128 ops' preferred-exponent rule).
    public static d128 d48_exactWithPreferred(bool sign, U128 cIn, int qIn, int preferred, Round rounding, context? ctxnull)
    {
        U128 c = cIn;
        int q = qIn;
        if (preferred < q)
        {
            int len = digitLen_int_128(c.dw0, c.dw1);
            int pad = Math.Min(q - preferred, 34 - len);
            if (q > -6176) { pad = Math.Min(pad, q + 6176); } else { pad = 0; }
            if (pad > 0)
            {
                c = mulPow10_128_128(c.dw0, c.dw1, pad);
                q -= pad;
            }
        }
        return finalize_128_ctxnull(sign, q, c, Residue.EXACT, rounding, ctxnull);
    }

    // Signal Inexact on a result whose D48 value happened to land on a decimal128 point
    // although the true value is not exact (its tail fell below 48 digits).
    public static d128 d48_forceInexact(d128 d, context? ctxnull)
    {
        if (ctxnull != null)
        {
            return ctxSignalInexact_ctxnull(ctxnull, d);
        }
        return d;
    }

    // The tiny-argument rule: e^u for sciExp(u) < TINY_SCI_EXP is decided by u's sign
    // (d48_onePlusTiny). exp10 and pow test their base-10 argument against
    // TINY_SCI_EXP - 1 (u*ln10, ln10 < 10).
    //
    // onePlusTiny is the correct rounding of e^u = 1 + u + u^2/2 + ... exactly when
    // -5*10^-35 < u < 5*10^-34 (below one the grid step is 10^-34, above it 10^-33), so
    // |u| < 10^-35 is the widest decade that holds for both signs (measured in
    // D48SwiftWorkOrder.md Phase 0).
    public const int TINY_SCI_EXP = -35;

    // e^u for a tiny u (see TINY_SCI_EXP): 1 + u, decided by u's sign alone. Rounds 1+
    // (just above one) or 1- (just below) into decimal128.
    public static d128 d48_onePlusTiny(bool positive, Round rounding, context? ctxnull)
    {
        return d48_nudge_320(false, 0, new U320(1L), positive, rounding, ctxnull);
    }

    // round(v +/- tiny) for an exact value v = +/-coeff*10^qExp (coeff != 0, below
    // 10^77): v moved toward +inf (`up`) or -inf by less than any ulp, rounded once into
    // decimal128, Inexact (LogP1ExpM1WorkOrder.md Section 3, the nudge helper;
    // d48_onePlusTiny is v = 1). v may be a decimal128 point, a midpoint, or any
    // other value. coeff is first scaled to at least 35 digits, so the final round
    // always drops a digit; the tiny is then a residue below coeff's last digit:
    // magnitude up is coeff + (0, 1/2), magnitude down (coeff - 1) + (1/2, 1).
    public static d128 d48_nudge_320(bool sign, int qExp, U320 coeffIn, bool up, Round rounding, context? ctxnull)
    {
        U320 c = coeffIn;
        int q = qExp;
        int len = digitLen_320(c);
        if (len < 35)
        {
            c = mulPow10_320(c, 35 - len);
            q -= 35 - len;
        }
        bool magnitudeUp = (up != sign);
        if (!magnitudeUp)
        {
            c = U320.sub_320_320x320(c, new U320(1L));
        }
        return finalize_256_ctxnull(sign, q, new U256(c.dw0, c.dw1, c.dw2, c.dw3),
                                    (magnitudeUp) ? Residue.LT_HALF : Residue.GT_HALF, rounding, ctxnull);
    }

    // d48_ambiguous on a D48 result with e in units of its 48th significant digit: the
    // coefficient is padded to 48 digits first, so the test does not depend on how
    // many trailing zeros the D48 operation left.
    public static bool d48_ambiguous48(D48 r, U320 e)
    {
        if (d48_isZero(r)) { return false; }
        U320 c = d48_u320(r);
        int q = d48_qExp(r);
        int len = digitLen_320(c);
        if (len < D48_DIGITS)
        {
            c = mulPow10_320(c, D48_DIGITS - len);
            q -= D48_DIGITS - len;
        }
        return d48_ambiguous(c, q, e);
    }

    // Round a D48 result once into decimal128.
    public static d128 finalizeD48_ctxnull(D48 r, Round rounding, context? ctxnull)
    {
        return finalize_256_ctxnull(d48_signFlag(r), d48_qExp(r),
                                    new U256(r.coeffDw0, r.coeffDw1, r.coeffDw2, 0L),
                                    Residue.EXACT, rounding, ctxnull);
    }
}

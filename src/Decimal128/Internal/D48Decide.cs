// D48 decision helpers (Swift D48Decide.swift, Zig d48_decide.zig): the rounding-boundary
// test that gates the exact rules, the exact-result emitter, the tiny-argument rule, and
// the Inexact signal. There is no slow path: an ambiguous D48 result that no exact rule
// decides is rounded as is -- the documented 1-ulp gap (CrossPlatformArchitecture.md,
// "Transcendental accuracy").

using System;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.U320Pow10;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D48;

namespace Decimal128.Internal;

internal static class D48Decide
{
    // True if a value R = coeff*10^qExp, known only to within +-e units of its last
    // digit, could round differently into decimal128 than R itself: the digits that
    // rounding drops (to 34 digits, or further in the subnormal range) lie within e of
    // 0, of half a unit, or of a whole unit. e == 0 means R is exact.
    //
    // The unit 10^drop is never built as a value (D-4): each comparison against it is
    // cmp_int_320_pow10. tail >= unit - e <=> tail + e >= 10^drop, and (the unit is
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
    // closest to `preferred`: pad zeros toward it, at most to 34 digits and not below
    // Etiny (IEEE 754-2019 §5.2 / the D128 ops' preferred-exponent rule).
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
        if (positive)
        {
            return finalize_128_ctxnull(false, -33, U128.fromLoHi_128_64x64(pow10_128_dw0(33), pow10_128_dw1(33)),
                                        Residue.LT_HALF, rounding, ctxnull);
        }
        U128 p34 = U128.fromLoHi_128_64x64(pow10_128_dw0(34), pow10_128_dw1(34));
        return finalize_128_ctxnull(false, -34, new U128(p34.Value - 1), Residue.GT_HALF, rounding, ctxnull);
    }

    // Round a D48 result once into decimal128.
    public static d128 finalizeD48_ctxnull(D48 r, Round rounding, context? ctxnull)
    {
        return finalize_256_ctxnull(d48_signFlag(r), d48_qExp(r),
                                    new U256(r.coeffDw0, r.coeffDw1, r.coeffDw2, 0L),
                                    Residue.EXACT, rounding, ctxnull);
    }
}

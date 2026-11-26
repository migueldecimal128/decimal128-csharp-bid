// D48 fused multiply-add (round-half-even): x * y + c in one rounding step. The
// product is an exact U320 (<= 96 digits); d48_addWide aligns it against c and rounds
// once. Sizing (D48ZigPrototypeWorkOrder.md Section 2): the like-sign sum stays
// < 10^96, the unlike-sign shift fills U320 to 96 digits. There is no exact-alignment
// shortcut: it measured no gain.

using System;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.U320Pow10;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48Finalize;

namespace Decimal128.Internal;

internal static class D48Fma
{
    private static D48 d48_addWideLikeSign(bool sign, int mQ, U320 mCoeff, int nQ, U320 nCoeff)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_320(mCoeff);
        int headroom = Math.Max(0, 48 - mDigitLen);
        int shiftLeft = Math.Min(qDelta, headroom);

        U320 mAligned = (shiftLeft == 0) ? mCoeff : mulPow10_320(mCoeff, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);

        quot320Residue qr = divPow10_checked_q320res(nCoeff, gap);
        U320 coeffSum = U320.add_320_320x320(mAligned, qr.quot);   // < 10^96 (sizing §2)
        return d48_finalize_320(sign, qAlign, coeffSum, qr.residue);
    }

    private static D48 d48_addWideUnlikeSign(bool mSign, int mQ, U320 mCoeff, bool nSign, int nQ, U320 nCoeff)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_320(mCoeff);
        // Shift m left as far as U320 capacity (96 digits) allows: exact when
        // cancellation can matter.
        int headroom = Math.Max(0, 96 - mDigitLen);
        int shiftLeft = Math.Min(qDelta, headroom);

        U320 mAligned = (shiftLeft == 0) ? mCoeff : mulPow10_320(mCoeff, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);

        quot320Residue qr = divPow10_checked_q320res(nCoeff, gap);
        U320 nAligned = qr.quot;
        Residue residue = qr.residue;

        int c = U320.cmp_int_320x320(mAligned, nAligned);
        if ((c == 0) && (residue == Residue.EXACT))
        {
            return D48_ZERO;
        }
        if (c < 0)
        {
            // |n| > |m|: the result takes n's sign; m was exact, no inversion.
            return d48_finalize_320(nSign, qAlign, U320.sub_320_320x320(nAligned, mAligned), residue);
        }
        U320 diff = U320.sub_320_320x320(mAligned, nAligned);
        // |m| >= |n|: the result takes m's sign; a non-exact n-residue means diff is one
        // ULP too large by a sub-ULP amount -- decrement and invert the residue.
        if (residue == Residue.EXACT)
        {
            return d48_finalize_320(mSign, qAlign, diff, Residue.EXACT);
        }
        return d48_finalize_320(mSign, qAlign, U320.sub_320_320x320(diff, new U320(1L)),
                                residueSubtractionInverse(residue));
    }

    // prod + c for an exact wide product (sign, qExp, U320 coefficient) and a value c,
    // rounded once. Also exp's range reduction x - n*ln10.
    public static D48 d48_addWide(bool prodSign, int prodQ, U320 prodCoeff, bool cSign, int cQ, U320 cCoeff)
    {
        // m = the side with the larger qExp; n = the other.
        if (prodQ >= cQ)
        {
            if (prodSign == cSign)
            {
                return d48_addWideLikeSign(prodSign, prodQ, prodCoeff, cQ, cCoeff);
            }
            return d48_addWideUnlikeSign(prodSign, prodQ, prodCoeff, cSign, cQ, cCoeff);
        }
        if (prodSign == cSign)
        {
            return d48_addWideLikeSign(cSign, cQ, cCoeff, prodQ, prodCoeff);
        }
        return d48_addWideUnlikeSign(cSign, cQ, cCoeff, prodSign, prodQ, prodCoeff);
    }

    // D48 fused multiply-add (ties-to-even): x*y + c with one rounding.
    public static D48 d48_fma(D48 x, D48 y, D48 c)
    {
        U320 prod = mul_320_192x192(d48_u160(x), d48_u160(y));
        if (prod.isZero)
        {
            return c;   // x*y == 0: the result is exactly c
        }
        bool prodSign = d48_signFlag(x) != d48_signFlag(y);
        int prodQ = d48_qExp(x) + d48_qExp(y);
        if (d48_isZero(c))
        {
            return d48_finalize_320(prodSign, prodQ, prod, Residue.EXACT);
        }
        return d48_addWide(prodSign, prodQ, prod, d48_signFlag(c), d48_qExp(c), d48_u320(c));
    }
}

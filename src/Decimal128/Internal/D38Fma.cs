// Fused multiply-add in the 38-digit D38 domain: round38(x*y + c) with a single
// round-half-even. The Horner step of the Padé transcendental kernels, and the
// exp range reduction's wide signed add. Transliterated from the Swift Core
// D38Fma.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38Finalize;

namespace Decimal128.Internal;

internal static class D38Fma
{
    public static D38 d38_fma(D38 x, D38 y, D38 c)
    {
        U256 prod = mul_256_128x128(x.coeffLo64, x.coeffHi64, y.coeffLo64, y.coeffHi64);
        if (isZero_bool_128(prod.dw0 | prod.dw1, prod.dw2 | prod.dw3))
        {
            return c;                       // x*y == 0  ->  result is exactly c
        }
        bool prodSign = d38_signFlag(x) != d38_signFlag(y);
        int prodQ = d38_qExp(x) + d38_qExp(y);
        if (d38_isZero(c))
        {
            return d38_finalize_256(prodSign, prodQ, prod, Residue.EXACT);
        }
        return d38_addWide(prodSign, prodQ, prod, d38_signFlag(c), d38_qExp(c),
                         new U256(c.coeffLo64, c.coeffHi64, 0, 0));
    }

    // Adds two wide signed values (sign, qExp, <=76-digit U256 coeff), rounding the
    // sum to a 38-digit D38 (round-half-even). Shared by FMA and exp range reduction.
    public static D38 d38_addWide(
        bool prodSign, int prodQ, U256 prodCoeff,
        bool cSign, int cQ, U256 cCoeff)
    {
        bool mSign, nSign;
        int mQ, nQ;
        U256 mCoeff, nCoeff;
        if (prodQ >= cQ)
        {
            mSign = prodSign; mQ = prodQ; mCoeff = prodCoeff;
            nSign = cSign; nQ = cQ; nCoeff = cCoeff;
        }
        else
        {
            mSign = cSign; mQ = cQ; mCoeff = cCoeff;
            nSign = prodSign; nQ = prodQ; nCoeff = prodCoeff;
        }
        if (mSign == nSign)
        {
            return d38_addWideLikeSign(mSign, mQ, mCoeff, nQ, nCoeff);
        }
        return d38_addWideUnlikeSign(mSign, mQ, mCoeff, nSign, nQ, nCoeff);
    }

    // D38_EXACT_ALIGN_DIGITS bounds how far m may be scaled up so that alignment is exact.
    // Both operands are then below 10^76 (callers pass at most 76-digit coefficients),
    // so their sum is below 2*10^76 < 2^256.
    private const int D38_EXACT_ALIGN_DIGITS = 76;

    // |m| + |n| >= |m|; no cancellation. If scaling m by the whole exponent gap keeps it
    // within D38_EXACT_ALIGN_DIGITS, the alignment is exact and d38_finalize_256 does the
    // only divide. Otherwise m is scaled toward 38 digits and n is aligned down (its
    // truncated tail captured as residue).
    private static D38 d38_addWideLikeSign(bool sign, int mQ, U256 mCoeff, int nQ, U256 nCoeff)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_int_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3);
        int shiftLeft = qDelta;
        if (qDelta > D38_EXACT_ALIGN_DIGITS - mDigitLen)
        {
            shiftLeft = System.Math.Min(qDelta, System.Math.Max(0, 38 - mDigitLen));
        }

        U256 mAligned = shiftLeft == 0 ? mCoeff : mulPow10_256_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);

        var qr = div_256_pow10_checked_q256res(nCoeff, gap);
        U256 nAligned = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
        U256 coeffSum = add_256_256x256(mAligned.dw0, mAligned.dw1, mAligned.dw2, mAligned.dw3, nAligned.dw0, nAligned.dw1, nAligned.dw2, nAligned.dw3);
        return d38_finalize_256(sign, qAlign, coeffSum, qr.residue);
    }

    private static D38 d38_addWideUnlikeSign(
        bool mSign, int mQ, U256 mCoeff,
        bool nSign, int nQ, U256 nCoeff)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_int_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3);
        // Shift m left as far as U256 capacity (77 digits) allows -> EXACT subtraction
        // exactly when cancellation can matter.
        int headroom = System.Math.Max(0, 77 - mDigitLen);
        int shiftLeft = System.Math.Min(qDelta, headroom);

        U256 mAligned = shiftLeft == 0 ? mCoeff : mulPow10_256_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);

        var qr = div_256_pow10_checked_q256res(nCoeff, gap);
        U256 nAligned = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
        Residue residue = qr.residue;

        diff256Swap ds = subAbs_d256swap_256x256(mAligned.dw0, mAligned.dw1, mAligned.dw2, mAligned.dw3, nAligned.dw0, nAligned.dw1, nAligned.dw2, nAligned.dw3);
        U256 diff = new U256(ds.diffDw0, ds.diffDw1, ds.diffDw2, ds.diffDw3);
        if (diff == U256.zero() && residue == Residue.EXACT)
        {
            return D38_ZERO;
        }
        if (ds.swap)
        {
            // |n| > |m|: result takes n's sign; m was exact, no inversion.
            return d38_finalize_256(nSign, qAlign, diff, residue);
        }
        // |m| >= |n|: result takes m's sign; a non-exact n-residue means diff is one
        // ULP too large by a sub-ULP amount -> decrement and invert the residue.
        if (residue == Residue.EXACT)
        {
            return d38_finalize_256(mSign, qAlign, diff, Residue.EXACT);
        }
        U256 one = U256.one();
        U256 dec = sub_256_256x256(diff.dw0, diff.dw1, diff.dw2, diff.dw3, one.dw0, one.dw1, one.dw2, one.dw3);
        return d38_finalize_256(mSign, qAlign, dec, residueSubtractionInverse(residue));
    }
}

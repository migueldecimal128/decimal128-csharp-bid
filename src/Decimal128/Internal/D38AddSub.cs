// D38 add / subtract (38-digit round-half-even, no flags). Transliterated from the
// Swift Core D38AddSub.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38Compare;
using static Decimal128.Internal.D38Finalize;

namespace Decimal128.Internal;

internal static class D38AddSub
{
    public static D38 d38_add(D38 x, D38 y)
    {
        // A zero operand must short-circuit (the alignment paths would shred the
        // non-zero operand's precision against a far-exponent zero).
        if (d38_isZero(y)) { return x; }
        if (d38_isZero(x)) { return y; }
        if (x.qExpAndSignBit == y.qExpAndSignBit)
        {
            return d38_addAlignedLikeSign(x, y);
        }
        if (d38_qExp(x) == d38_qExp(y))
        {
            return d38_addAlignedUnlikeSign(x, y);
        }
        if (d38_signFlag(x) == d38_signFlag(y))
        {
            return d38_addUnalignedLikeSign(x, y);
        }
        return d38_addUnalignedUnlikeSign(x, y);
    }

    public static D38 d38_subtract(D38 x, D38 y)
    {
        return d38_add(x, d38_negated(y));
    }

    private static D38 d38_addAlignedLikeSign(D38 x, D38 y)
    {
        U128 sum = add_128_128x128(x.coeffLo64, x.coeffHi64, y.coeffLo64, y.coeffHi64);
        if (cmp_int_128x128_pow10(sum.dw0, sum.dw1, 38) < 0)
        {
            return new D38(x.qExpAndSignBit, sum.dw0, sum.dw1);
        }
        return d38_finalize_128(d38_signFlag(x), d38_qExp(x), sum, Residue.EXACT);
    }

    private static D38 d38_addAlignedUnlikeSign(D38 x, D38 y)
    {
        verify("", d38_qExp(x) == d38_qExp(y));
        verify("", d38_signFlag(x) != d38_signFlag(y));
        diff128Swap ds = subAbs_d128swap_128x128(x.coeffLo64, x.coeffHi64, y.coeffLo64, y.coeffHi64);
        if (isZero_bool_128(ds.diffDw0, ds.diffDw1))
        {
            return D38_ZERO;
        }
        // swapped means |x| < |y|: flip the sign
        return new D38(x.qExpAndSignBit ^ (ds.swap ? 1 : 0), ds.diffDw0, ds.diffDw1);
    }

    private static D38 d38_addUnalignedLikeSign(D38 x, D38 y)
    {
        verify("", d38_digitLen(x) <= 38 && d38_digitLen(y) <= 38);
        verify("", d38_qExp(x) != d38_qExp(y));
        verify("", d38_signFlag(x) == d38_signFlag(y));

        D38 m;
        D38 n;
        if (d38_qExp(x) > d38_qExp(y)) { m = x; n = y; }
        else { m = y; n = x; }
        int mQ = d38_qExp(m);
        int nQ = d38_qExp(n);
        int mDigitLen = d38_digitLen(m);
        int nDigitLen = d38_digitLen(n);
        int qDelta = mQ - nQ;
        verify("", qDelta > 0);
        int headroom = 38 - mDigitLen;
        int shiftLeft = System.Math.Min(headroom, qDelta);
        U128 zU128 = mulPow10_128_128(m.coeffLo64, m.coeffHi64, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int shiftRight = qAlign - nQ;
        Residue residue;
        if (shiftRight == 0)
        {
            verify("", shiftLeft > 0);
            zU128 = add_128_128x128(zU128.dw0, zU128.dw1, n.coeffLo64, n.coeffHi64);
            residue = Residue.EXACT;
        }
        else if (shiftRight > nDigitLen)
        {
            residue = d38_isZero(n) ? Residue.EXACT : Residue.LT_HALF;
        }
        else if (shiftRight == nDigitLen)
        {
            U128 nU128 = d38_u128(n);
            residue = residueFromDecadeWithDigitLen_128(nU128.dw0, nU128.dw1, nDigitLen);
        }
        else
        {
            var qr = div_128_pow10_q128res(d38_u128(n), shiftRight);
            residue = qr.residue;
            zU128 = add_128_128x128(zU128.dw0, zU128.dw1, qr.quotDw0, qr.quotDw1);
        }
        return d38_finalize_128(d38_signFlag(m), qAlign, zU128, residue);
    }

    private static D38 d38_addUnalignedUnlikeSign(D38 x, D38 y)
    {
        verify("", d38_qExp(x) != d38_qExp(y));
        verify("", d38_signFlag(x) != d38_signFlag(y));
        int cmp = d38_cmpMag(x, y);
        if (cmp > 0)
        {
            return d38_subMagUnalignedFnzFnz(d38_signFlag(x), x, y);
        }
        else if (cmp < 0)
        {
            return d38_subMagUnalignedFnzFnz(d38_signFlag(y), y, x);
        }
        else
        {
            return D38_ZERO;
        }
    }

    public static D38 d38_subMagUnalignedFnzFnz(bool zSign, D38 m, D38 s)
    {
        verify("", d38_qExp(m) != d38_qExp(s));
        verify("", d38_cmpMag(m, s) > 0);
        int mQ = d38_qExp(m);
        U128 mU128 = d38_u128(m);
        int mDigitLen = digitLen_int_128(mU128.dw0, mU128.dw1);
        int sQ = d38_qExp(s);
        U128 sU128 = d38_u128(s);
        int sDigitLen = digitLen_int_128(sU128.dw0, sU128.dw1);
        int gap = mQ - sQ;

        if (gap < 0)
        {
            // |m| > |s| but qExp(m) < qExp(s): scale s up to m's qExp using U256.
            U256 sScaled = mulPow10_256_128(sU128.dw0, sU128.dw1, -gap);
            U256 diffWide = sub_256_256x256(mU128.dw0, mU128.dw1, 0, 0, sScaled.dw0, sScaled.dw1, sScaled.dw2, sScaled.dw3);
            verify("", diffWide.dw2 == 0 && diffWide.dw3 == 0);
            verify("", cmp_int_128x128_pow10(diffWide.dw0, diffWide.dw1, 38) < 0);
            return new D38(zSign, mQ, diffWide.dw0, diffWide.dw1);
        }

        verify("", mDigitLen <= 38);
        verify("", sDigitLen <= 38);
        int headroomWithGuard = 1 + 38 - mDigitLen;
        int shiftMLeft = System.Math.Min(gap, headroomWithGuard);
        U256 zCoeff = mulPow10_256_128(mU128.dw0, mU128.dw1, shiftMLeft);

        int qAlign = mQ - shiftMLeft;
        int shiftSRight = qAlign - sQ;
        verify("", shiftSRight >= 0);

        Residue residue;
        if (shiftSRight == 0)
        {
            zCoeff = sub_256_256x256(zCoeff.dw0, zCoeff.dw1, zCoeff.dw2, zCoeff.dw3, sU128.dw0, sU128.dw1, 0, 0);
            residue = Residue.EXACT;
        }
        else if (shiftSRight >= sDigitLen)
        {
            if (shiftSRight > sDigitLen)
            {
                residue = Residue.GT_HALF;
            }
            else
            {
                residue = residueSubtractionInverse(residueFromDecadeWithDigitLen_128(sU128.dw0, sU128.dw1, sDigitLen));
            }
            verify("", residue != Residue.EXACT);
            zCoeff = sub_256_256x256(zCoeff.dw0, zCoeff.dw1, zCoeff.dw2, zCoeff.dw3, 1, 0, 0, 0);
        }
        else
        {
            var qr = div_128_pow10_q128res(sU128, shiftSRight);
            Residue residueT = qr.residue;
            zCoeff = sub_256_256x256(zCoeff.dw0, zCoeff.dw1, zCoeff.dw2, zCoeff.dw3, qr.quotDw0, qr.quotDw1, 0, 0);
            residue = residueSubtractionInverse(residueT);
            if (residueT != Residue.EXACT)
            {
                zCoeff = sub_256_256x256(zCoeff.dw0, zCoeff.dw1, zCoeff.dw2, zCoeff.dw3, 1, 0, 0, 0);
            }
        }
        return d38_finalize_256(zSign, qAlign, zCoeff, residue);
    }
}

// Fused multiply-add: x * y + a with a single rounding (IEEE 754-2019).
// `d128_fma_rnd_ctxnull` is the general body; the `_tte`, `_rnd` and `_ctx` forms are
// thin specializations. The fast path (product fits in 128 bits, exponent in range, a
// finite) makes the product an exact D128 and reuses add. The slow path keeps the
// product as a wide U256, widens a to U256, aligns, adds and finalizes once, so the
// whole fma rounds exactly once.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128ArithFma
{
    // `d128_fma_rnd_ctxnull` is the general body; the `_tte` (bare), `_rnd`,
    // and `_ctx` forms are thin specializations.
    public static d128 d128_fma_rnd_ctxnull(d128 x, d128 y, d128 a, Round rounding, context? ctxnull)
    {
        U256 prod = mul_256_128x128(d128_coeffLo64(x), d128_hi49(x), d128_coeffLo64(y), d128_hi49(y));
        bool prodSignFlag = d128_signFlag(x) != d128_signFlag(y);
        // The product pair is gated on isSpecialTerm, not bare finiteness: the
        // exponent-sum range check does not exclude specials on its own
        // (Inf × 1E-6176 sums into range with an all-zero product), and Case B
        // patterns are finite but carry their exponent elsewhere — the
        // 11-prefix term excludes both. Case A oversized coefficients fall to
        // the product-fits check (>= 10^34 forces a too-big product; the ×0
        // leak-through packs zero at the naive quantum, which is valid Case A
        // E and IS the treat-as-zero answer). isFIN(a) admits a non-canonical
        // addend deliberately: it flows into add, whose gates classify it.
        // qExp extraction sits behind the gate (naive extract; verify(isFIN)).
        if ((d128_isSpecialTerm(d128_qExpAndSignBit(x)) |
            d128_isSpecialTerm(d128_qExpAndSignBit(y))) == 0 && d128_isFIN(a))
        {
            int prodQExp = d128_qExp(x) + d128_qExp(y);
            if ((prod.dw3 | prod.dw2) == 0 && ushr_64_64(prod.dw1, 48) == 0 &&
                prodQExp >= -6176 && prodQExp <= 6111)
            {
                U128 lo = new U128(prod.lo);
                d128 product = d128Pack(prodSignFlag, prodQExp, lo.dw0, lo.dw1);
                return d128_add_rnd_ctxnull(product, a, rounding, ctxnull);
            }
        }
        return fmaSlow_rnd_ctxnull(x, y, a, new U128(prod.hi), new U128(prod.lo), rounding, ctxnull);
    }

    public static d128 d128_fma_tte(d128 x, d128 y, d128 a)
    {
        return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
    }

    public static d128 d128_fma_rnd(d128 x, d128 y, d128 a, Round rnd)
    {
        return d128_fma_rnd_ctxnull(x, y, a, rnd, null);
    }

    public static d128 d128_fma_ctx(d128 x, d128 y, d128 a, context ctx)
    {
        return d128_fma_rnd_ctxnull(x, y, a, ctx.round, ctx);
    }

    private static d128 fmaSlow_rnd_ctxnull(d128 x, d128 y, d128 a, U128 prodHi, U128 prodLo, Round rounding, context? ctxnull)
    {
        // Classify at entry (work order §2). The precomputed product came from
        // the raw coefficient bits, so a treat-as-zero x or y invalidates it —
        // but every such operand canonicalizes to a zero, and the zero rungs
        // below consume it before the product is ever read (prodHi/prodLo are
        // only used on the FNZ×FNZ routes).
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        a = d128_canonicalized(a);
        if (d128_isNAN(x) || d128_isNAN(y) || d128_isNAN(a))
        {
            return fmaNanOperand_ctxnull(x, y, a, ctxnull);
        }
        if (d128_isINF(a))
        {
            if ((d128_isZER(x) && d128_isINF(y)) || (d128_isINF(x) && d128_isZER(y)))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
            }
            if (d128_isINF(x) || d128_isINF(y))
            {
                bool prodSign = d128_signFlag(x) != d128_signFlag(y);
                if (prodSign != d128_signFlag(a))
                {
                    return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MAGNITUDE_SUBTRACTION_OF_INFINITIES, d128.D128_QNAN0);
                }
            }
            return a;
        }
        if ((d128_isZER(x) && d128_isINF(y)) || (d128_isINF(x) && d128_isZER(y)))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
        }
        if (d128_isZER(x) || d128_isZER(y))
        {
            return fmaZeroProd_ctxnull(x, y, a, rounding, ctxnull);
        }
        if (d128_isINF(x) || d128_isINF(y))
        {
            bool prodSign = d128_signFlag(x) != d128_signFlag(y);
            return fmaInfProdCtx(prodSign, a);
        }

        bool prodSign2 = d128_signFlag(x) != d128_signFlag(y);
        int prodQ = d128_qExp(x) + d128_qExp(y);
        if (d128_isZER(a))
        {
            return fmaFnzFnzZer_ctxnull(prodSign2, prodQ, prodHi, prodLo, a, rounding, ctxnull);
        }

        U256 prodU256 = new U256(prodLo.dw0, prodLo.dw1, prodHi.dw0, prodHi.dw1);
        U128 aCoeff = d128_u128(a);
        bool zeroSign = rounding == Round.ROUND_TOWARD_NEGATIVE;
        return addWideAndFinalize_rnd_ctxnull(
            prodSign2, prodQ, prodU256,
            d128_signFlag(a), d128_qExp(a), new U256(aCoeff.dw0, aCoeff.dw1, 0, 0),
            zeroSign, rounding, ctxnull);
    }

    // NaN propagation across three operands. sNaN priority: if any operand is
    // sNaN, signal invalid-op and pick an sNaN to quiet; otherwise pick the
    // first qNaN in (x, y, a) order. IEEE 754 also requires invalid-op to be
    // raised if the product would have been 0*INF, even when a NaN is being
    // propagated.
    private static d128 fmaNanOperand_ctxnull(d128 x, d128 y, d128 a, context? ctxnull)
    {
        bool hasSNAN = d128_isSNAN(x) || d128_isSNAN(y) || d128_isSNAN(a);
        d128 pickedNaN;
        if (hasSNAN)
        {
            if (d128_isSNAN(x))
            {
                pickedNaN = x;
            }
            else if (d128_isSNAN(y))
            {
                pickedNaN = y;
            }
            else
            {
                pickedNaN = a;
            }
        }
        else
        {
            if (d128_isNAN(x))
            {
                pickedNaN = x;
            }
            else if (d128_isNAN(y))
            {
                pickedNaN = y;
            }
            else
            {
                pickedNaN = a;
            }
        }
        d128 quieted = d128_quieted(pickedNaN);
        if (hasSNAN)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_SNAN_OPERAND, quieted);
        }
        bool aIsTheOnlyNaN = !d128_isNAN(x) && !d128_isNAN(y) && d128_isNAN(a);
        if (aIsTheOnlyNaN)
        {
            if ((d128_isZER(x) && d128_isINF(y)) || (d128_isINF(x) && d128_isZER(y)))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MUL_ZERO_BY_INFINITY, quieted);
            }
        }
        return quieted;
    }

    // Product is zero (x or y is ZER, both finite). a is FIN. Determine the
    // signed-zero or scaled-FNZ result per IEEE 754.
    private static d128 fmaZeroProd_ctxnull(d128 x, d128 y, d128 a, Round rounding, context? ctxnull)
    {
        bool prodSign = d128_signFlag(x) != d128_signFlag(y);
        int prodQ = d128_qExp(x) + d128_qExp(y);
        if (d128_isZER(a))
        {
            bool fmaSign;
            if (prodSign == d128_signFlag(a))
            {
                fmaSign = prodSign;
            }
            else
            {
                fmaSign = rounding == Round.ROUND_TOWARD_NEGATIVE;
            }
            return d128_zero(fmaSign, Math.Min(prodQ, d128_qExp(a)));
        }
        if (prodQ < d128_qExp(a))
        {
            return preferMinimumQExp_exact(a, prodQ);
        }
        return a;
    }

    // Product is infinite. a is FIN. The product dominates; result is the
    // signed infinity.
    private static d128 fmaInfProdCtx(bool infSign, d128 a)
    {
        verify("", !d128_isNAN(a) && d128_isFIN(a));
        return d128_infinity(infSign);
    }

    // FNZ * FNZ + (signed zero). Result equals the product with preferred-
    // exponent rule: result qExp = min(prodQ, aQ) when achievable.
    private static d128 fmaFnzFnzZer_ctxnull(bool prodSign, int prodQ, U128 prodHi, U128 prodLo, d128 a, Round rounding, context? ctxnull)
    {
        U256 prodU256 = new U256(prodLo.dw0, prodLo.dw1, prodHi.dw0, prodHi.dw1);
        d128 productD128 = finalize_256_ctxnull(prodSign, prodQ, prodU256, Residue.EXACT, rounding, ctxnull);
        if (d128_isFIN(productD128) && !d128_isZER(productD128))
        {
            return preferMinimumQExp_exact(productD128, d128_qExp(a));
        }
        return productD128;
    }

    private static d128 addWideAndFinalize_rnd_ctxnull(bool prodSign, int prodQ, U256 prodCoeff, bool aSign, int aQ, U256 aCoeff, bool zeroSign, Round rounding, context? ctxnull)
    {
        bool mSign, nSign;
        int mQ, nQ;
        U256 mCoeff, nCoeff;
        if (prodQ >= aQ)
        {
            mSign = prodSign; mQ = prodQ; mCoeff = prodCoeff;
            nSign = aSign; nQ = aQ; nCoeff = aCoeff;
        }
        else
        {
            mSign = aSign; mQ = aQ; mCoeff = aCoeff;
            nSign = prodSign; nQ = prodQ; nCoeff = prodCoeff;
        }
        if (mSign == nSign)
        {
            return addWideAndFinalizeLikeSign_rnd_ctxnull(mSign, mQ, mCoeff, nQ, nCoeff, rounding, ctxnull);
        }
        return addWideAndFinalizeUnlikeSign_rnd_ctxnull(mSign, mQ, mCoeff, nSign, nQ, nCoeff, zeroSign, rounding, ctxnull);
    }

    // FMA_EXACT_ALIGN_DIGITS is how far the larger-exponent operand may be scaled up so
    // that alignment is exact. If scaling m by the whole exponent gap keeps it within
    // this many digits, m is scaled all the way, nothing is shifted off n, and
    // finalize_256 does the one and only divide. Any bound up to 76 is correct (both
    // aligned operands are then below 10^76, so their sum is below 2*10^76 < 2^256);
    // 69 covers the product's 68 digits plus one, and measured the same as 71.
    // Past it, m is scaled only toward the 34-digit result precision and n is shifted
    // right with a residue, which keeps the far-addend case on finalize's 128-bit path.
    private const int FMA_EXACT_ALIGN_DIGITS = 69;

    // Like-sign path. Result magnitude is |m| + |n| >= |m|.
    // shiftLeft cap = max(0, targetDigits - m.digitLen()). Truncated bits of n
    // are at most half an ULP at qAlign, absorbed by residue.
    private static d128 addWideAndFinalizeLikeSign_rnd_ctxnull(bool sign, int mQ, U256 mCoeff, int nQ, U256 nCoeff, Round rounding, context? ctxnull)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_int_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3);
        int shiftLeft = qDelta;
        if (qDelta > FMA_EXACT_ALIGN_DIGITS - mDigitLen)
        {
            shiftLeft = Math.Min(qDelta, Math.Max(0, 34 - mDigitLen));
        }
        U256 mAligned = (shiftLeft == 0) ? mCoeff : mulPow10_256_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);
        quot256Residue qr = div_256_pow10_checked_q256res(nCoeff, gap);
        U256 nAligned = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
        U256 coeffSum = add_256_256x256(mAligned.dw0, mAligned.dw1, mAligned.dw2, mAligned.dw3, nAligned.dw0, nAligned.dw1, nAligned.dw2, nAligned.dw3);
        return finalize_256_ctxnull(sign, qAlign, coeffSum, qr.residue, rounding, ctxnull);
    }

    private static d128 addWideAndFinalizeUnlikeSign_rnd_ctxnull(bool mSign, int mQ, U256 mCoeff, bool nSign, int nQ, U256 nCoeff, bool zeroSign, Round rounding, context? ctxnull)
    {
        int qDelta = mQ - nQ;
        verify("", qDelta >= 0);
        int mDigitLen = digitLen_int_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3);
        int shiftLeft = qDelta;
        if (qDelta > FMA_EXACT_ALIGN_DIGITS - mDigitLen)
        {
            int nDigitLen = digitLen_int_256(nCoeff.dw0, nCoeff.dw1, nCoeff.dw2, nCoeff.dw3);
            int maxCancellation = Math.Min(mDigitLen, nDigitLen);
            shiftLeft = Math.Min(qDelta, Math.Max(0, 34 + maxCancellation + 1 - mDigitLen));
        }
        U256 mAligned = (shiftLeft == 0) ? mCoeff : mulPow10_256_256(mCoeff.dw0, mCoeff.dw1, mCoeff.dw2, mCoeff.dw3, shiftLeft);
        int qAlign = mQ - shiftLeft;
        int gap = qAlign - nQ;
        verify("", gap >= 0);
        quot256Residue qr = div_256_pow10_checked_q256res(nCoeff, gap);
        U256 nAligned = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
        Residue residue = qr.residue;

        diff256Swap ds = subAbs_d256swap_256x256(mAligned.dw0, mAligned.dw1, mAligned.dw2, mAligned.dw3, nAligned.dw0, nAligned.dw1, nAligned.dw2, nAligned.dw3);
        U256 diff = new U256(ds.diffDw0, ds.diffDw1, ds.diffDw2, ds.diffDw3);
        if (diff == U256.zero() && residue == Residue.EXACT)
        {
            return d128_zero(zeroSign, qAlign);
        }
        if (ds.swap)
        {
            return finalize_256_ctxnull(nSign, qAlign, diff, residue, rounding, ctxnull);
        }
        if (residue == Residue.EXACT)
        {
            return finalize_256_ctxnull(mSign, qAlign, diff, Residue.EXACT, rounding, ctxnull);
        }
        U256 diffMinus1 = sub_256_256x256(diff.dw0, diff.dw1, diff.dw2, diff.dw3, 1, 0, 0, 0);
        return finalize_256_ctxnull(mSign, qAlign, diffMinus1, residueSubtractionInverse(residue), rounding, ctxnull);
    }
}

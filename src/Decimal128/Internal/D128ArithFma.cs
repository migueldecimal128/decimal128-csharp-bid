// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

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
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128ArithFma
{
    // `d128_fma_rnd_ctxnull` is the general body; the `_tte` (bare), `_rnd`,
    // and `_ctx` forms are thin specializations.
    internal static d128 d128_fma_rnd_ctxnull(d128 x, d128 y, d128 a, Round rounding, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again. The
        // canonical specials go to fmaSpecials_ctxnull.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y) || !d128_isFiniteCanonical(a))
        {
            x = d128_canonicalized(x);
            y = d128_canonicalized(y);
            a = d128_canonicalized(a);
            if (d128_isFinite(x) && d128_isFinite(y) && d128_isFinite(a))
            {
                return d128_fma_rnd_ctxnull(x, y, a, rounding, ctxnull);
            }
            return fmaSpecials_ctxnull(x, y, a, ctxnull);
        }
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        U256 prod = mul_256_128x128(d128_coeffLo64(x), d128_hi49(x), d128_coeffLo64(y), d128_hi49(y));
        bool prodSignFlag = d128_signFlag(x) != d128_signFlag(y);
        // Fast path: the product fits in 112 bits with its exponent in range (the
        // operands are canonical finite, the gate's). Then the product is exact as a
        // d128 and product + a rounds exactly once.
        int prodQExp = d128_qExp(x) + d128_qExp(y);
        if ((prod.dw3 | prod.dw2) == 0 && ushr_64_64(prod.dw1, 48) == 0 &&
            prodQExp >= -6176 && prodQExp <= 6111)
        {
            U128 lo = new U128(prod.lo);
            d128 product = d128Pack(prodSignFlag, prodQExp, lo.dw0, lo.dw1);
            return d128_add_rnd_ctxnull(product, a, rounding, ctxnull);
        }
        return fmaSlow_rnd_ctxnull(x, y, a, new U128(prod.hi), new U128(prod.lo), rounding, ctxnull);
    }

    // d128_fma_tte is the ties-to-even x * y + a without a context, in one frame for finite
    // nonzero operands. The product p is formed exactly (up to 68 digits); m is the operand
    // with the larger exponent and n the other, G apart.
    //
    //   - Exact alignment (digits(m) + G <= 76): m * 10^G +- n is exact in four words at n's
    //     exponent, and is rounded once to 34 digits: half of 10^j is added and one
    //     reciprocal division by 10^j (divRemPow10_256) gives the quotient; a zero remainder
    //     is a tie (made even). An exact cancellation is +0.
    //   - The addend far above the product (m = a, past exact alignment): a is scaled to 34
    //     digits and p / 10^d, rounded half up the same way, is added or subtracted, as in
    //     d128_add_tte's rounding path; a sum of 35 digits is rounded once more from the
    //     truncated sum and whether anything below is nonzero.
    //
    // A product of at most 112 bits is packed and added by d128_add_tte. Everything else
    // (specials, zeros, a product far above the addend, results that leave the format or
    // lose a digit) goes to d128_fma_rnd_ctxnull, which gives the same value there.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_fma_tte(d128 x, d128 y, d128 a)
    {
        // Only plain canonical finite operands take the kernel.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y) || !d128_isFiniteCanonical(a))
        {
            return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
        }
        long xBits = x.bidHi64, yBits = y.bidHi64, aBits = a.bidHi64;
        ulong xl = (ulong)x.bidLo64, xh = (ulong)(xBits & TTE_HI49);
        ulong yl = (ulong)y.bidLo64, yh = (ulong)(yBits & TTE_HI49);
        ulong al = (ulong)a.bidLo64, ah = (ulong)(aBits & TTE_HI49);
        if ((xl | xh) == 0 || (yl | yh) == 0 || (al | ah) == 0)
        {
            return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
        }
        // The product, four words.
        ulong g00 = mul64(out ulong p0, xl, yl);
        ulong g01 = mul64(out ulong f01, xl, yh);
        ulong g10 = mul64(out ulong f10, xh, yl);
        ulong g11 = mul64(out ulong f11, xh, yh);
        ulong p1 = add64(out ulong k1, g00, f01, 0);
        p1 = add64(out ulong k2, p1, f10, 0);
        ulong p2 = add64(out k1, g01, g10, k1);
        p2 = add64(out k2, p2, f11, k2);
        ulong p3 = g11 + k1 + k2;
        // The biased exponents of the product, which may lie outside the format's range, and
        // of the addend.
        int ep = (int)((xBits >> 49) & 0x3FFF) + (int)((yBits >> 49) & 0x3FFF) - 6176;
        int ea = (int)((aBits >> 49) & 0x3FFF);
        long pSign = (xBits ^ yBits) & (1L << 63);
        long aSign = aBits & (1L << 63);
        if ((p3 | p2) == 0 && (p1 >> 48) == 0 && ep >= 0 && ep <= 12287)
        {
            return d128_add_tte(canonical_tte((long)p0, ((long)ep << 49) | pSign | (long)p1), a);
        }
        int dp = digitLen_u256(p0, p1, p2, p3);
        int da = digitLen_u128(al, ah);

        // The exact sum, or a scaled to 34 digits.
        ulong s0, s1, s2 = 0, s3 = 0, c;
        int exp;
        long sign;
        if ((ep >= ea && dp + ep - ea <= 76) || (ea > ep && da + ea - ep <= 76))
        {
            // Exact alignment: m * 10^G at n's exponent, then +- n.
            bool pFirst = ep >= ea;
            ulong m0 = pFirst ? p0 : al, m1 = pFirst ? p1 : ah, m2 = pFirst ? p2 : 0, m3 = pFirst ? p3 : 0;
            ulong n0 = pFirst ? al : p0, n1 = pFirst ? ah : p1, n2 = pFirst ? 0 : p2, n3 = pFirst ? 0 : p3;
            long mSign = pFirst ? pSign : aSign;
            int g = pFirst ? ep - ea : ea - ep;
            exp = pFirst ? ea : ep;
            long nSign = (pSign ^ aSign) ^ mSign;
            if (g > 0)
            {
                U256 sc = mulPow10_256_256((long)m0, (long)m1, (long)m2, (long)m3, g);
                m0 = (ulong)sc.dw0;
                m1 = (ulong)sc.dw1;
                m2 = (ulong)sc.dw2;
                m3 = (ulong)sc.dw3;
            }
            sign = mSign;
            if (pSign == aSign)
            {
                s0 = add64(out c, m0, n0, 0);
                s1 = add64(out c, m1, n1, c);
                s2 = add64(out c, m2, n2, c);
                s3 = m3 + n3 + c;
            }
            else
            {
                s0 = sub64(out c, m0, n0, 0);
                s1 = sub64(out c, m1, n1, c);
                s2 = sub64(out c, m2, n2, c);
                s3 = sub64(out c, m3, n3, c);
                if (c != 0)
                {
                    // n was the larger: negate, take its sign.
                    s0 = sub64(out c, 0, s0, 0);
                    s1 = sub64(out c, 0, s1, c);
                    s2 = sub64(out c, 0, s2, c);
                    s3 = sub64(out _, 0, s3, c);
                    sign = nSign;
                }
                if ((s0 | s1 | s2 | s3) == 0 && exp >= 0 && exp <= 12287)
                {
                    return canonical_tte(0, (long)exp << 49); // an exact cancellation: +0
                }
            }
            // Rounded once to 34 digits.
            int j = digitLen_u256(s0, s1, s2, s3) - 34;
            if (j > 0)
            {
                if (exp + j < 0)
                {
                    // The subnormal range removes more digits than the precision does.
                    return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
                }
                pow10_4(out ulong h0, out ulong h1, out ulong h2, out ulong h3, j);
                h0 = (h0 >> 1) | (h1 << 63);
                h1 = (h1 >> 1) | (h2 << 63);
                h2 = (h2 >> 1) | (h3 << 63);
                h3 = h3 >> 1;
                s0 = add64(out c, s0, h0, 0);
                s1 = add64(out c, s1, h1, c);
                s2 = add64(out c, s2, h2, c);
                s3 += h3 + c;
                divRemPow10_256(out s0, out s1, out ulong r0, out ulong r1, out ulong r2, out ulong r3, s0, s1, s2, s3, j);
                s2 = 0; // the quotient is below 10^34 + 1
                s3 = 0;
                if ((r0 | r1 | r2 | r3) == 0)
                {
                    s0 &= ~1UL; // a tie: the even neighbour
                }
                exp = exp + j;
                if (s1 == p10hi(34) && s0 == p10lo(34))
                {
                    s0 = p10lo(33);
                    s1 = p10hi(33);
                    exp = exp + 1;
                }
            }
        }
        else if (ea > ep)
        {
            // The addend far above the product: a scaled to 34 digits, p / 10^d rounded half
            // up beside it (d > 42 here, so the quotient is small; past 76, p is below half a
            // unit and only says the result is inexact).
            int m = 34 - da;
            ulong t0 = p10lo(m), t1 = p10hi(m);
            s1 = mul64(out s0, al, t0);
            s1 += al * t1 + ah * t0;
            exp = ea - m;
            int dd = exp - ep;
            ulong q0 = 0, q1 = 0;
            bool rbZero = false, rbBelowHalf = false, rbHalf = false;
            if (dd <= 76)
            {
                pow10_4(out ulong h0, out ulong h1, out ulong h2, out ulong h3, dd);
                h0 = (h0 >> 1) | (h1 << 63);
                h1 = (h1 >> 1) | (h2 << 63);
                h2 = (h2 >> 1) | (h3 << 63);
                h3 = h3 >> 1;
                ulong u0 = add64(out c, p0, h0, 0);
                ulong u1 = add64(out c, p1, h1, c);
                ulong u2 = add64(out c, p2, h2, c);
                ulong u3 = p3 + h3 + c;
                divRemPow10_256(out q0, out q1, out ulong r0, out ulong r1, out ulong r2, out ulong r3, u0, u1, u2, u3, dd);
                rbZero = (r0 | r1 | r2 | r3) == 0;
                sub64(out ulong lt, r0, h0, 0);
                sub64(out lt, r1, h1, lt);
                sub64(out lt, r2, h2, lt);
                sub64(out lt, r3, h3, lt);
                rbBelowHalf = lt != 0;
                rbHalf = r0 == h0 && r1 == h1 && r2 == h2 && r3 == h3;
            }
            sign = aSign; // a scaled is the larger magnitude
            if (pSign == aSign)
            {
                s0 = add64(out c, s0, q0, 0);
                s1 += q1 + c;
                sub64(out ulong bw, s0, p10lo(34), 0);
                sub64(out bw, s1, p10hi(34), bw);
                if (bw == 0)
                {
                    // 35 digits: rounded once more, at exp + 1, from the truncated sum and
                    // whether anything below it is nonzero.
                    if (dd <= 76 && rbBelowHalf)
                    {
                        s0 = sub64(out c, s0, 1, 0);
                        s1 -= c;
                    }
                    bool sticky = dd > 76 || !rbHalf;
                    divRemPow10_recip128(out s0, out s1, out ulong u, out _, s0, s1, 1);
                    if (u > 5 || (u == 5 && (sticky || (s0 & 1) != 0)))
                    {
                        s0 = add64(out c, s0, 1, 0);
                        s1 += c;
                    }
                    exp = exp + 1;
                }
                else if (rbZero)
                {
                    s0 &= ~1UL; // a tie: the even neighbour
                }
            }
            else
            {
                s0 = sub64(out c, s0, q0, 0);
                s1 -= q1 + c;
                if (rbZero)
                {
                    s0 = add64(out c, s0, s0 & 1, 0); // halfway: the even one
                    s1 += c;
                }
                sub64(out ulong bw, p10lo(33), s0, 0);
                sub64(out bw, p10hi(33), s1, bw);
                if (bw == 0)
                {
                    // At most 10^33: a digit was lost to the scale.
                    return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
                }
            }
        }
        else
        {
            return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
        }
        if ((s3 | s2) != 0 || exp < 0 || exp > 12287)
        {
            return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
        }
        sub64(out ulong bw3, s0, p10lo(34), 0);
        sub64(out bw3, s1, p10hi(34), bw3);
        if (bw3 == 0)
        {
            return d128_fma_rnd_ctxnull(x, y, a, Round.ROUND_TIES_TO_EVEN, null);
        }
        return canonical_tte((long)s0, ((long)exp << 49) | sign | (long)s1);
    }

    internal static d128 d128_fma_rnd(d128 x, d128 y, d128 a, Round rnd)
    {
        return d128_fma_rnd_ctxnull(x, y, a, rnd, null);
    }

    internal static d128 d128_fma_ctx(d128 x, d128 y, d128 a, context ctx)
    {
        return d128_fma_rnd_ctxnull(x, y, a, ctx.round, ctx);
    }

    // The canonical specials, from d128_fma_rnd_ctxnull's gate: at least one operand
    // is an infinity or a NaN.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 fmaSpecials_ctxnull(d128 x, d128 y, d128 a, context? ctxnull)
    {
        if (d128_isNaN(x) || d128_isNaN(y) || d128_isNaN(a))
        {
            return fmaNanOperand_ctxnull(x, y, a, ctxnull);
        }
        if (d128_isInfinite(a))
        {
            if ((d128_isZero(x) && d128_isInfinite(y)) || (d128_isInfinite(x) && d128_isZero(y)))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
            }
            if (d128_isInfinite(x) || d128_isInfinite(y))
            {
                bool prodSign = d128_signFlag(x) != d128_signFlag(y);
                if (prodSign != d128_signFlag(a))
                {
                    return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MAGNITUDE_SUBTRACTION_OF_INFINITIES, d128.D128_QNAN0);
                }
            }
            return a;
        }
        // a is finite past this point, so x or y is an infinity.
        verify("", d128_isInfinite(x) || d128_isInfinite(y));
        if (d128_isZero(x) || d128_isZero(y))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
        }
        return fmaInfProdCtx(d128_signFlag(x) != d128_signFlag(y), a);
    }

    // x * y + a for canonical finite operands, past the exact fast path.
    private static d128 fmaSlow_rnd_ctxnull(d128 x, d128 y, d128 a, U128 prodHi, U128 prodLo, Round rounding, context? ctxnull)
    {
        if (d128_isZero(x) || d128_isZero(y))
        {
            return fmaZeroProd_ctxnull(x, y, a, rounding, ctxnull);
        }

        bool prodSign2 = d128_signFlag(x) != d128_signFlag(y);
        int prodQ = d128_qExp(x) + d128_qExp(y);
        if (d128_isZero(a))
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
        bool hasSNAN = d128_isSignaling(x) || d128_isSignaling(y) || d128_isSignaling(a);
        d128 pickedNaN;
        if (hasSNAN)
        {
            if (d128_isSignaling(x))
            {
                pickedNaN = x;
            }
            else if (d128_isSignaling(y))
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
            if (d128_isNaN(x))
            {
                pickedNaN = x;
            }
            else if (d128_isNaN(y))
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
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_SNAN_OPERAND, quieted);
        }
        bool aIsTheOnlyNaN = !d128_isNaN(x) && !d128_isNaN(y) && d128_isNaN(a);
        if (aIsTheOnlyNaN)
        {
            if ((d128_isZero(x) && d128_isInfinite(y)) || (d128_isInfinite(x) && d128_isZero(y)))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MUL_ZERO_BY_INFINITY, quieted);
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
        if (d128_isZero(a))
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
        verify("", !d128_isNaN(a) && d128_isFinite(a));
        return d128_infinity(infSign);
    }

    // FNZ * FNZ + (signed zero). Result equals the product with preferred-
    // exponent rule: result qExp = min(prodQ, aQ) when achievable.
    private static d128 fmaFnzFnzZer_ctxnull(bool prodSign, int prodQ, U128 prodHi, U128 prodLo, d128 a, Round rounding, context? ctxnull)
    {
        U256 prodU256 = new U256(prodLo.dw0, prodLo.dw1, prodHi.dw0, prodHi.dw1);
        d128 productD128 = finalize_256_ctxnull(prodSign, prodQ, prodU256, Residue.RESIDUE_EXACT, rounding, ctxnull);
        if (d128_isFinite(productD128) && !d128_isZero(productD128))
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
        if (diff == U256.zero() && residue == Residue.RESIDUE_EXACT)
        {
            return d128_zero(zeroSign, qAlign);
        }
        if (ds.swap)
        {
            return finalize_256_ctxnull(nSign, qAlign, diff, residue, rounding, ctxnull);
        }
        if (residue == Residue.RESIDUE_EXACT)
        {
            return finalize_256_ctxnull(mSign, qAlign, diff, Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        U256 diffMinus1 = sub_256_256x256(diff.dw0, diff.dw1, diff.dw2, diff.dw3, 1, 0, 0, 0);
        return finalize_256_ctxnull(mSign, qAlign, diffMinus1, residueSubtractionInverse(residue), rounding, ctxnull);
    }
}

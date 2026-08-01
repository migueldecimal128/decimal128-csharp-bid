// Add. The general body (d128_add_rnd_ctxnull) underlies the _tte/_rnd/_ctx
// forms. Aligned same-exponent sums take a flag-free fast path; otherwise the
// FNZ×FNZ paths align (near) or use the unaligned far-exponent helpers with the
// FE finalize entries. The shared addFnzFnz_rnd_ctxnull helper is also reached
// from subtract (subtract(x,y) = add(x, negate(y)) for the aligned subcase).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128ArithAdd
{
    // Fast entry: same sign and exponent with a sum that fits in 112 bits returns
    // inline (no rounding); every other case tail-calls the cold slow entry.
    public static d128 d128_add_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        long hi49Sum = xHi49 + yHi49;
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if (((xSae ^ ySae) | ushr_64_64(hi49Sum, 48) | d128_isSpecialTerm(xSae)) == 0)
        {
            // Add y's coefficient straight onto x's full stored word: x's sae
            // rides along untouched (equal to y's), so no re-extract/rebuild.
            // isSpecialTerm on x alone covers y: sae equality is already
            // established. The term is load-bearing: specials carry small
            // coefficients (canonical Inf/NaN0 have coefficient bits 0), so
            // the magnitude fold cannot exclude them.
            U128 coeffSum = add_128_128x128(d128_rawLo64(x), d128_rawHi64(x), d128_rawLo64(y), yHi49);
            return new d128(coeffSum.dw0, coeffSum.dw1);
        }
        return d128_add_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Cold entry. Two proof gates up front, then a finite ladder that runs on
    // PROVEN-canonical operands with no classifier on the path:
    //   1. specials gate — isSpecialTerm on either sae routes every IEEE
    //      special AND every Case B pattern to the cold handler; what falls
    //      through is finite Case A.
    //   2. per-operand magnitude fold — hi49 < 2^48 ⟺ coefficient < 2^112
    //      < 10^34 ⟹ canonical. The fold is conservative: its fail set mixes
    //      genuinely oversized patterns (≥ 10^34, treat-as-zero) with the
    //      canonical top of the 34-digit range ([2^112, 10^34)); the
    //      addLargeCoeff arm disambiguates with the exact compare. P-fin never
    //      fails the fold; P-max fails it routinely, so that arm stays a
    //      compare-and-rejoin, not a second ladder.
    // Past both gates the finite machinery needs no d128_canonicalized calls
    // and no Case B handling — that is this entry's entire point.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_add_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_isSpecialTerm(xSae) | d128_isSpecialTerm(ySae)) != 0)
        {
            return addSpecials_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if (ushr_64_64(xHi49 | yHi49, 48) != 0)
        {
            return addLargeCoeff_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        // Aligned arm, hoisted ahead of the kernels. Exponent-only equality
        // (saeExpOnly): with specials and large coefficients excluded above,
        // the gate needs neither the isSpecialTerm term nor the sum fold the
        // pre-fork gate carried. Unlike signs → magnitude subtraction: both
        // coefficients < 2^112, so the difference packs raw; swapped means
        // |x| < |y| and the result takes the larger magnitude's sign. Like
        // signs land here only when the coefficient sum overflowed 112 bits
        // (the fast entry consumed the rest) — that pair falls through to the
        // kernel dispatch, whose shift-0 arm finalizes it.
        if (d128_saeExpOnly(xSae ^ ySae) == 0)
        {
            if ((xSae ^ ySae) != 0)
            {
                verify("", d128_signFlag(x) != d128_signFlag(y));
                diff128Swap ds = subAbs_d128swap_128x128(d128_rawLo64(x), xHi49, d128_rawLo64(y), yHi49);
                if (isZero_bool_128(ds.diffDw0, ds.diffDw1))
                {
                    return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, d128_qExp(x));
                }
                long resultSae = d128_saeFlipSign(xSae, ds.swap);
                return d128FromQExpSignBit(resultSae, ds.diffDw0, ds.diffDw1);
            }
        }
        return addFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // The finite ladder below the proof gates: zero rules, then the FNZ×FNZ
    // kernels. Precondition (every caller establishes it): finite, canonical.
    // internal — subtract's proof-gated ladder rejoins here with y negated
    // (subtraction(x,y) = addition(x, −y) exactly, once NaN is handled).
    // No MethodImpl attribute — small enough that RyuJIT decides placement.
    internal static d128 addFiniteCanonical_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (isZero_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            if (isZero_bool_128(d128_coeffLo64(y), d128_hi49(y)))
            {
                bool resultSign = (d128_signFlag(x) && d128_signFlag(y)) ||
                    (d128_signFlag(x) != d128_signFlag(y) && rounding == Round.ROUND_TOWARD_NEGATIVE);
                return d128_zero(resultSign, Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return preferMinimumQExp_exact(y, d128_qExp(x));
        }
        if (isZero_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            return preferMinimumQExp_exact(x, d128_qExp(y));
        }
        return addFnzFnz_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Cold handler for the specials gate: every IEEE special and every Case B
    // pattern. The classifier lives HERE now — this arm and addLargeCoeff are
    // d128_canonicalized's homes on the add path (work order §2 semantics
    // unchanged: treat-as-zero at the encoded quantum, canonical specials).
    // A Case B operand canonicalizes to a FINITE zero, so a (Case B, finite)
    // pair comes out fully finite and must run the real add — re-entering
    // through the public entry is safe: canonicalized operands cannot re-trip
    // this gate unless they are true specials, which addNonFinite consumed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 addSpecials_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isNonFinite(x) || d128_isNonFinite(y))
        {
            return addNonFinite_rnd_ctxnull(x, y, ctxnull);
        }
        return d128_add_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Fold-fail arm: finite Case A with a coefficient ≥ 2^112 on either side.
    // Disambiguates with the exact canonical test: oversized (≥ 10^34) reads
    // as zero at its encoded quantum (IEEE 754-2019 §3.5.2 treat-as-zero);
    // the canonical top of the 34-digit range passes through untouched. Must
    // NOT re-enter d128_add — a canonical-large operand would re-trip the fold
    // gate forever — so it rejoins the finite ladder directly. P-max traffic
    // lives here: the detour past the gates is two compares, then the same
    // kernels as always.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 addLargeCoeff_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            x = d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            y = d128_zero(d128_signFlag(y), d128_qExpFinite(y));
        }
        return addFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    public static d128 d128_add_tte(d128 x, d128 y) => d128_add_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_add_rnd(d128 x, d128 y, Round rnd) => d128_add_rnd_ctxnull(x, y, rnd, null);

    public static d128 d128_add_ctx(d128 x, d128 y, context ctx) => d128_add_rnd_ctxnull(x, y, ctx.round, ctx);

    internal static d128 addFnzFnz_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        int qAligned = Math.Min(d128_qExp(x), d128_qExp(y));
        int absXShift = d128_qExp(x) - qAligned; // one of these is zero
        int absYShift = d128_qExp(y) - qAligned;
        if (absXShift + absYShift <= 4)
        {
            // Nearly aligned: align to qAligned without overflowing 128 bits.
            U128 xCoeffAligned;
            if (absXShift == 0)
            {
                xCoeffAligned = d128_u128(x);
            }
            else
            {
                xCoeffAligned = mulPow10_128_128(d128_coeffLo64(x), d128_hi49(x), absXShift);
            }
            U128 yCoeffAligned;
            if (absYShift == 0)
            {
                yCoeffAligned = d128_u128(y);
            }
            else
            {
                yCoeffAligned = mulPow10_128_128(d128_coeffLo64(y), d128_hi49(y), absYShift);
            }

            bool resultSign;
            U128 resultCoeff;
            if (d128_signFlag(x) == d128_signFlag(y))
            {
                resultSign = d128_signFlag(x);
                resultCoeff = add_128_128x128(xCoeffAligned.dw0, xCoeffAligned.dw1, yCoeffAligned.dw0, yCoeffAligned.dw1);
            }
            else
            {
                diff128Swap ds = subAbs_d128swap_128x128(xCoeffAligned.dw0, xCoeffAligned.dw1, yCoeffAligned.dw0, yCoeffAligned.dw1);
                if (isZero_bool_128(ds.diffDw0, ds.diffDw1))
                {
                    return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, qAligned);
                }
                resultSign = d128_signFlag(x) != ds.swap;
                resultCoeff = U128.fromLoHi_128_64x64(ds.diffDw0, ds.diffDw1);
            }
            if (isLt_pow10_34_bool_128(resultCoeff.dw0, resultCoeff.dw1))
            {
                return d128Pack(resultSign, qAligned, resultCoeff.dw0, resultCoeff.dw1);
            }
            return finalize_128_ctxnull(resultSign, qAligned, resultCoeff, Residue.EXACT, rounding, ctxnull);
        }
        if (d128_signFlag(x) == d128_signFlag(y))
        {
            return addFnzFnzUnalignedLikeSign_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        return addFnzFnzUnalignedUnlikeSign_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    private static d128 addFnzFnzUnalignedLikeSign_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        int xQ = d128_qExp(x);
        int yQ = d128_qExp(y);
        verify("", xQ != yQ);
        verify("", d128_signFlag(x) == d128_signFlag(y));

        d128 m, n;
        int mQ, nQ;
        if (xQ > yQ)
        {
            m = x; n = y;
            mQ = xQ; nQ = yQ;
        }
        else
        {
            m = y; n = x;
            mQ = yQ; nQ = xQ;
        }
        int mDigitLen = d128_digitLen(m);
        int qDelta = mQ - nQ;
        verify("", qDelta > 0);
        int headroom = 34 - mDigitLen;
        int shiftLeft = Math.Min(Math.Max(headroom, 0), qDelta);
        U128 zCoeff;
        if (shiftLeft == 0)
        {
            zCoeff = d128_u128(m);
        }
        else
        {
            zCoeff = mulPow10_128_128(d128_coeffLo64(m), d128_hi49(m), shiftLeft);
        }
        int qAlign = mQ - shiftLeft;
        int shiftRight = qAlign - nQ;
        // MQ fast tail: gap fully absorbed into m's headroom (shiftRight == 0) ⇒ n
        // already sits at the result scale, same sign, so the sum is EXACT. Mirrors
        // the NQ near-path tail; skips div-by-0 + residue-bearing finalize.
        if (shiftRight == 0)
        {
            U128 nCoeff = d128_u128(n);
            U128 sum = add_128_128x128(zCoeff.dw0, zCoeff.dw1, nCoeff.dw0, nCoeff.dw1);
            if (isLt_pow10_34_bool_128(sum.dw0, sum.dw1))
            {
                return d128Pack(d128_signFlag(m), qAlign, sum.dw0, sum.dw1);
            }
            return finalize_128_ctxnull(d128_signFlag(m), qAlign, sum, Residue.EXACT, rounding, ctxnull);
        }
        // Swamped fast path: n lies strictly below the result's LSD (LT_HALF residue).
        if (shiftRight >= 35 || shiftRight > d128_digitLen(n))
        {
            return finalizeSwampedFnz_128_ctxnull(d128_signFlag(m), qAlign, zCoeff, Residue.LT_HALF, rounding, ctxnull);
        }
        quot128Residue qr = div_128_pow10_checked_q128res(d128_u128(n), shiftRight);
        Residue res = qr.residue;
        zCoeff = add_128_128x128(zCoeff.dw0, zCoeff.dw1, qr.quotDw0, qr.quotDw1);
        return finalizeAddSubFnz_128_ctxnull(d128_signFlag(m), qAlign, zCoeff, res, rounding, ctxnull);
    }

    private static d128 addFnzFnzUnalignedUnlikeSign_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        verify("", d128_qExp(x) != d128_qExp(y));
        verify("", d128_signFlag(x) != d128_signFlag(y));
        int cmp = cmpMagFnzFnz(x, y);
        if (cmp > 0)
        {
            return subMagUnalignedFnzFnz_rnd_ctxnull(d128_signFlag(x), x, y, rounding, ctxnull);
        }
        if (cmp < 0)
        {
            return subMagUnalignedFnzFnz_rnd_ctxnull(d128_signFlag(y), y, x, rounding, ctxnull);
        }
        return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, Math.Min(d128_qExp(x), d128_qExp(y)));
    }

    private static d128 addNonFinite_rnd_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isFIN(x))
        {
            return y;
        }
        if (d128_isFIN(y))
        {
            return x;
        }
        if (d128_signFlag(x) == d128_signFlag(y))
        {
            return x;
        }
        return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MAGNITUDE_SUBTRACTION_OF_INFINITIES);
    }

    public static d128 preferMinimumQExp_exact(d128 x, int otherExp)
    {
        bool xSign = d128_signFlag(x);
        int xQ = d128_qExp(x);
        U128 xCoeff = d128_u128(x);
        int delta = xQ - otherExp;
        if (delta <= 0)
        {
            return x;
        }
        int headroom = Math.Max(0, 34 - d128_digitLen(x));
        if (headroom == 0)
        {
            return x;
        }
        int expRoom = xQ + 6176;
        int shiftLeft = Math.Min(Math.Min(headroom, delta), expRoom);
        U128 zCoeff;
        if (shiftLeft == 0)
        {
            zCoeff = xCoeff;
        }
        else
        {
            zCoeff = mulPow10_128_128(xCoeff.dw0, xCoeff.dw1, shiftLeft);
        }
        int zQ = xQ - shiftLeft;
        verify("", isCanonical34_128(zQ, zCoeff));
        return d128Pack(xSign, zQ, zCoeff.dw0, zCoeff.dw1);
    }

    private static d128 subMagUnalignedFnzFnz_rnd_ctxnull(bool zSign, d128 m, d128 s, Round rounding, context? ctxnull)
    {
        verify("", d128_isFNZ(m) && d128_isFNZ(s));
        verify("", d128_qExp(m) != d128_qExp(s));
        verify("", cmpMagFnzFnz(m, s) > 0);
        int mQ = d128_qExp(m);
        U128 mCoeff = d128_u128(m);
        int mDigitLen = digitLen_int_128(mCoeff.dw0, mCoeff.dw1);
        int sQ = d128_qExp(s);
        U128 sCoeff = d128_u128(s);
        int sDigitLen = -1;
        int gap = mQ - sQ;
        if (gap < 0)
        {
            U128 prod = mulPow10_128_128(sCoeff.dw0, sCoeff.dw1, -gap);
            U128 diff = sub_128_128x128(mCoeff.dw0, mCoeff.dw1, prod.dw0, prod.dw1);
            return finalize_128_ctxnull(zSign, mQ, diff, Residue.EXACT, rounding, ctxnull);
        }
        verify("", mDigitLen <= 34);
        int headroom = 34 - mDigitLen;

        // MQ fast tail (unlike-sign / magnitude subtraction): gap fully absorbed
        // into m's headroom ⇒ s already sits at the result scale, so m·10^gap − s is
        // EXACT — no guard digit, no div-by-0, no residue finalize. Mirror of the
        // like-sign add fast tail. diff < 10^34 since m>s in magnitude and m·10^gap
        // has ≤34 digits (gap ≤ headroom); result qExp = sQ = the preferred exponent.
        if (gap <= headroom)
        {
            U128 mScaled = mulPow10_128_128(mCoeff.dw0, mCoeff.dw1, gap);
            U128 diff = sub_128_128x128(mScaled.dw0, mScaled.dw1, sCoeff.dw0, sCoeff.dw1);
            if (isLt_pow10_34_bool_128(diff.dw0, diff.dw1))
            {
                return d128Pack(zSign, sQ, diff.dw0, diff.dw1);
            }
            return finalize_128_ctxnull(zSign, sQ, diff, Residue.EXACT, rounding, ctxnull);
        }

        // Fully/Borderline swamped fast path at 34-digit scale.
        int shiftM34 = Math.Min(gap, headroom);
        int qAlign34 = mQ - shiftM34;
        int shiftS34 = qAlign34 - sQ;
        bool isSwamped = (shiftS34 >= 35);
        if (!isSwamped)
        {
            sDigitLen = digitLen_int_128(sCoeff.dw0, sCoeff.dw1);
            isSwamped = (shiftS34 >= sDigitLen);
        }
        if (isSwamped)
        {
            U128 mScaled;
            if (shiftM34 == 0)
            {
                mScaled = mCoeff;
            }
            else
            {
                mScaled = mulPow10_128_128(mCoeff.dw0, mCoeff.dw1, shiftM34);
            }
            if (cmp_int_128x128_pow10(mScaled.dw0, mScaled.dw1, 33) != 0) // not 10^33
            {
                Residue raw = Residue.LT_HALF;
                if (!(shiftS34 >= 35 || shiftS34 > sDigitLen))
                {
                    raw = residueFromDecadeWithDigitLen_128(sCoeff.dw0, sCoeff.dw1, sDigitLen);
                }
                U128 z = sub_128_128x128(mScaled.dw0, mScaled.dw1, 1, 0);
                return finalizeSwampedFnz_128_ctxnull(zSign, qAlign34, z, residueSubtractionInverse(raw), rounding, ctxnull);
            }
            // mScaled == 10^33: fall through to the guard path.
        }

        // Guard-digit path (the 10^33 exception and partial overlap).
        int headroomWithGuard = 1 + headroom;
        int shiftMLeft = Math.Min(gap, headroomWithGuard);
        int qAlign = mQ - shiftMLeft;
        int shiftSRight = qAlign - sQ;
        verify("", shiftSRight >= 0);

        U128 zCoeff = mulPow10_128_128(mCoeff.dw0, mCoeff.dw1, shiftMLeft);
        if (sDigitLen == -1)
        {
            sDigitLen = digitLen_int_128(sCoeff.dw0, sCoeff.dw1);
        }
        if (shiftSRight > sDigitLen)
        {
            U128 borrowed = sub_128_128x128(zCoeff.dw0, zCoeff.dw1, 1, 0);
            return finalizeAddSubFnz_128_ctxnull(zSign, qAlign, borrowed, residueSubtractionInverse(Residue.LT_HALF), rounding, ctxnull);
        }
        quot128Residue qr = div_128_pow10_checked_q128res(sCoeff, shiftSRight);
        Residue rawResidue = qr.residue;
        zCoeff = sub_128_128x128(zCoeff.dw0, zCoeff.dw1, qr.quotDw0, qr.quotDw1);
        Residue res = Residue.EXACT;
        if (rawResidue != Residue.EXACT)
        {
            res = residueSubtractionInverse(rawResidue);
            zCoeff = sub_128_128x128(zCoeff.dw0, zCoeff.dw1, 1, 0);
        }
        return finalizeAddSubFnz_128_ctxnull(zSign, qAlign, zCoeff, res, rounding, ctxnull);
    }
}

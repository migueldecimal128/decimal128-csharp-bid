// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754 subtract. Subtraction is add-with-negated-y after its own aligned fast
// path: `d128_subtract_rnd_ctxnull` is the general body under the `_tte`, `_rnd` and
// `_ctx` forms. The aligned magnitude-add subcase delegates to add's
// `addFnzFnz_rnd_ctxnull`; the unaligned magnitude-subtract kernel
// `subMagUnalignedFnzFnz_rnd_ctxnull` lives here, and add's unlike-sign path reaches it
// too.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128ArithSub
{
    // Cold handler for the specials gate — sub-specific because NaN
    // propagation must see y VERBATIM (sign and payload; negating first would
    // corrupt exactly the case this handler exists for). Everything else is
    // the negate-then-add identity: canonical specials and the finite zeros a
    // Case B pattern canonicalizes to re-enter through add's public entry,
    // whose own gates cannot re-trip on canonical non-NaN operands this way.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 subSpecials_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        return d128_add_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    // Fold-fail arm, mirror of addLargeCoeff: exact-compare disambiguation
    // (oversized reads as zero at its encoded quantum), then negate y and
    // rejoin the finite ladder DIRECTLY — never re-enter, a canonical-large
    // operand would re-trip the fold gate forever.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 subLargeCoeff_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            x = d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            y = d128_zero(d128_signFlag(y), d128_qExpFinite(y));
        }
        return addFiniteCanonical_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    // The ties-to-even subtract without a context: d128_add_tte with y's sign flipped
    // (x - y = x + (-y)). One exponent, opposite signs, coefficients of one word, x not
    // special: the sum of the magnitudes and its carry into x's high word. Everything else
    // goes to d128_subtract_slow_tte.
    internal static d128 d128_subtract_tte(d128 x, d128 y)
    {
        long xHi = d128_rawHi64(x);
        if (((xHi ^ d128_rawHi64(y) ^ (1L << 63)) | (xHi << 15) | d128_isSpecialTerm(d128_qExpAndSignBit(x))) == 0)
        {
            ulong lo = (ulong)d128_rawLo64(x) + (ulong)d128_rawLo64(y);
            return new d128((long)lo, xHi + (lo < (ulong)d128_rawLo64(x) ? 1L : 0L));
        }
        return d128_subtract_slow_tte(x, y);
    }

    // The ties-to-even subtract past its first path: the word paths of add's shared body
    // addSub_slow_tte with y's sign flipped, in a frameless leaf. Everything else goes on to
    // d128_subtract_rest_tte.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_subtract_slow_tte(d128 x, d128 y)
    {
        return D128ArithAdd.addSub_slow_tte(x, y, true);
    }

    // The ties-to-even subtract past its word paths, in one frame: add's shared body
    // addSub_rest_tte with y's sign flipped.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_subtract_rest_tte(d128 x, d128 y)
    {
        return D128ArithAdd.addSub_rest_tte(x, y, true);
    }

    internal static d128 d128_subtract_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_subtract_rnd_ctxnull(x, y, rnd, null);
    }

    internal static d128 d128_subtract_ctx(d128 x, d128 y, context ctx)
    {
        return d128_subtract_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Fast entry: same sign and exponent, and both coefficients below 2^64 (an
    // effective subtraction), returns directly unless the difference is zero. A
    // zero difference, and every other case, tail-calls the out-of-line
    // d128_subtract_slow_rnd_ctxnull.
    internal static d128 d128_subtract_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Add's one-test guard: same sign and exponent field, no coefficient
        // bits in either high word, and x not special (which covers y).
        long xHi = d128_rawHi64(x);
        if (((xHi ^ d128_rawHi64(y)) | (xHi << 15) | d128_isSpecialTerm(d128_qExpAndSignBit(x))) == 0)
        {
            // One-word arithmetic on longs. The low words borrow exactly when xLo
            // is unsigned-below yLo, that is, when |y| > |x|: the all-ones mask
            // then negates the difference and flips the sign (bit 63). A zero
            // difference goes to the slow entry, since its sign depends on the
            // rounding direction.
            long xLo = d128_rawLo64(x);
            long yLo = d128_rawLo64(y);
            long diff = xLo - yLo;
            if (diff != 0)
            {
                long borrowMask = ((ulong)xLo < (ulong)yLo) ? -1L : 0L;
                return new d128((diff ^ borrowMask) - borrowMask, xHi ^ (borrowMask & (1L << 63)));
            }
        }
        if (rounding == Round.ROUND_TIES_TO_EVEN && ctxnull == null)
        {
            // A caller whose rounding direction is a variable: ties to even without a
            // context takes d128_subtract_tte. Its inline test (one exponent, opposite
            // signs) is not the one above, and its word paths assume that test missed.
            return d128_subtract_tte(x, y);
        }
        if (rounding == Round.ROUND_05_UP)
        {
            // Checked here, not in the slow entry, so that entry stays as it was.
            return d128_subtract05Up_ctxnull(x, y, ctxnull);
        }
        return d128_subtract_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Slow entry: NaN operands, then everything else the fast entry did not
    // resolve, through add's non-finite, zero and finite-nonzero paths with y
    // negated (subtract(x, y) = add(x, negate(y))).
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_subtract_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Proof-gated like add's (see d128_add_slow_rnd_ctxnull): the specials and
        // per-operand magnitude-fold gates route every non-canonical and special pattern
        // to the cold handlers, so the finite line runs on proven-canonical operands
        // with no classifier call -- negate y and rejoin add's finite ladder (NaN, the
        // one exception, never reaches the finite line). An aligned arm comes first;
        // the aligned leftovers it does not take (zero-diff, magnitude-add overflow)
        // fall through the kernels' shift-0 arm correctly.
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_isSpecialTerm(xSae) | d128_isSpecialTerm(ySae)) != 0)
        {
            return subSpecials_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if (ushr_64_64(xHi49 | yHi49, 48) != 0)
        {
            return subLargeCoeff_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        // Aligned arm: coefficients summing below 2^112 at one exponent.
        // Opposite signs add the magnitudes (x's sae carries through); same signs
        // subtract them unless the difference is zero.
        if ((d128_saeExpOnly(xSae ^ ySae) | ushr_64_64(xHi49 + yHi49, 48)) == 0)
        {
            if (xSae != ySae)
            {
                U128 coeffSum = add_128_128x128(d128_rawLo64(x), d128_rawHi64(x), d128_rawLo64(y), yHi49);
                return new d128(coeffSum.dw0, coeffSum.dw1);
            }
            diff128Swap ds = subAbs_d128swap_128x128(d128_rawLo64(x), xHi49, d128_rawLo64(y), yHi49);
            if (!isZero_bool_128(ds.diffDw0, ds.diffDw1))
            {
                long resultSae = d128_saeFlipSign(xSae, ds.swap);
                return d128FromQExpSignBit(resultSae, ds.diffDw0, ds.diffDw1);
            }
        }
        return addFiniteCanonical_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    internal static d128 subMagUnalignedFnzFnz_rnd_ctxnull(bool zSign, d128 m, d128 s, Round rounding, context? ctxnull)
    {
        verify("", d128_isFiniteNonzero(m) && d128_isFiniteNonzero(s));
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
            return finalize_128_ctxnull(zSign, mQ, diff, Residue.RESIDUE_EXACT, rounding, ctxnull);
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
            return finalize_128_ctxnull(zSign, sQ, diff, Residue.RESIDUE_EXACT, rounding, ctxnull);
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
                Residue raw = Residue.RESIDUE_LT_HALF;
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
            return finalizeAddSubFnz_128_ctxnull(zSign, qAlign, borrowed, residueSubtractionInverse(Residue.RESIDUE_LT_HALF), rounding, ctxnull);
        }
        quot128Residue qr = div_128_pow10_checked_q128res(sCoeff, shiftSRight);
        Residue rawResidue = qr.residue;
        zCoeff = sub_128_128x128(zCoeff.dw0, zCoeff.dw1, qr.quotDw0, qr.quotDw1);
        Residue res = Residue.RESIDUE_EXACT;
        if (rawResidue != Residue.RESIDUE_EXACT)
        {
            res = residueSubtractionInverse(rawResidue);
            zCoeff = sub_128_128x128(zCoeff.dw0, zCoeff.dw1, 1, 0);
        }
        return finalizeAddSubFnz_128_ctxnull(zSign, qAlign, zCoeff, res, rounding, ctxnull);
    }

    // The round-05up route for subtract (Round05Up.cs): toward zero, then fix the last
    // digit.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_subtract05Up_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
        d128 t = d128_subtract_slow_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
        return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
    }
}

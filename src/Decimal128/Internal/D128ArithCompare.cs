// IEEE 754-2019 Section 5.6.1 comparison: the quiet and signaling tri-state cores over
// Comparison754, the Int boundary shims (`d128_comparePartial`,
// `d128_comparePartialSignaling`), the FNZ magnitude compare `cmpMagFnzFnz` (shared
// with the other operations) with its binary-exponent bracket pre-check, and the
// Boolean comparison predicates, each in a quiet and a `_ctx` form. NaN operands yield
// UNORDERED; the quiet cores signal invalid only on sNaN, the signaling cores on any
// NaN.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Comparison754;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.BExpMinMax;
using static Decimal128.Internal.FinalizeTte;

namespace Decimal128.Internal;

internal static class D128ArithCompare
{
    // Sentinel: the fast gate did not decide; take the classified path.
    private const int CMP754_SLOW = -1;

    // Fast gate (work order §3.4, the subtraction frame): compare inherits the
    // subtract gate verbatim — sign-masked exponent equality (mixed signs stay
    // in-gate: that is where positive-beats-negative lives), the magnitude
    // fold (which exists to GATE, not to compute), and isSpecialTerm carrying
    // the finiteness guarantee (on x alone: the masked equality shares the
    // exponent bits, and the term reads no sign bit). Every operand passing
    // the gate is canonical-finite with a bounded coefficient, so zero testing
    // is a bare OR and the magnitude compare is a raw coefficient compare —
    // no alignment, no classification. NaNs never pass (UNORDERED is decided
    // on the classified path), so one helper serves the quiet, signaling, and
    // ctx cores alike: the gate's population raises no flags.
    private static int compareFastAligned(d128 x, d128 y)
    {
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        long hi49Sum = xHi49 + yHi49;
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_saeExpOnly(xSae ^ ySae) | ushr_64_64(hi49Sum, 48) | d128_isSpecialTerm(xSae)) != 0)
        {
            return CMP754_SLOW;
        }
        long xLo = d128_coeffLo64(x);
        long yLo = d128_coeffLo64(y);
        if (xSae != ySae)
        {
            // Signs differ at equal exponent: sign decides unless both are zero.
            if ((xLo | xHi49 | yLo | yHi49) == 0)
            {
                return CMP754_EQ;
            }
            if (d128_signFlag(x))
            {
                return CMP754_LT;
            }
            return CMP754_GT;
        }
        // Same sign, equal quanta: raw coefficient compare, sign applied.
        int cmpMag = cmp_int_128x128(xLo, xHi49, yLo, yHi49);
        int signedVal = cmpMag;
        if (d128_signFlag(x))
        {
            signedVal = -cmpMag;
        }
        return comparison754FromSignum(signedVal);
    }

    // --- tri-state cores ---

    // IEEE 754 quiet compare core. NaN operands yield `.unordered`.
    // Signaling NaNs do not signal under `Quiet` (flags discarded).
    internal static int comparePartialQuiet754(d128 x, d128 y)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothOneWord(x, y))
        {
            return compareOneWordPair(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; the others
        // go to the out-of-line canonicalizing entry.
        if (!d128_bothFiniteCanonical(x, y))
        {
            return comparePartialQuiet754_canonicalEntry(x, y);
        }
        return compareFinFin(x, y);
    }

    // IEEE 754 signaling compare core. Same as `comparePartialQuiet754` but signals
    // invalid on any NaN (quiet or signaling). Under `Quiet`, signaling is a no-op.
    internal static int comparePartialSignaling754(d128 x, d128 y)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothOneWord(x, y))
        {
            return compareOneWordPair(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; the others
        // go to the out-of-line canonicalizing entry.
        if (!d128_bothFiniteCanonical(x, y))
        {
            return comparePartialSignaling754_canonicalEntry(x, y);
        }
        return compareFinFin(x, y);
    }

    // The canonical specials, from the cores' entry gates: at least one operand is an
    // infinity or a NaN. NaN operands are unordered.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int compareSpecialsQuiet(d128 x, d128 y)
    {
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int compareSpecialsSignaling(d128 x, d128 y)
    {
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            signalInvalidCompare_quiet();
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int compareSpecialsQuiet_ctx(d128 x, d128 y, context ctx)
    {
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            if (d128_isSignaling(x) || d128_isSignaling(y))
            {
                ctxSignalInvalidOperation_ctxnull(ctx, InvalidCause.CAUSE_SNAN_OPERAND, d128.D128_QNAN0);
            }
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int compareSpecialsSignaling_ctx(d128 x, d128 y, context ctx)
    {
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            InvalidCause cause = InvalidCause.CAUSE_NAN_OPERAND;
            if (d128_isSignaling(x) || d128_isSignaling(y))
            {
                cause = InvalidCause.CAUSE_SNAN_OPERAND;
            }
            ctxSignalInvalidOperation_ctxnull(ctx, cause, d128.D128_QNAN0);
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    // comparePartialQuiet754's D8 gate, out of line so the core needs no frame for it: the
    // operands are canonicalized; a now-finite pair calls the core again, any other
    // goes to the canonical specials.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialQuiet754_canonicalEntry(d128 x, d128 y)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isFinite(x) && d128_isFinite(y))
        {
            return comparePartialQuiet754(x, y);
        }
        return compareSpecialsQuiet(x, y);
    }

    // comparePartialSignaling754's D8 gate, out of line so the core needs no frame for it: the
    // operands are canonicalized; a now-finite pair calls the core again, any other
    // goes to the canonical specials.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialSignaling754_canonicalEntry(d128 x, d128 y)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isFinite(x) && d128_isFinite(y))
        {
            return comparePartialSignaling754(x, y);
        }
        return compareSpecialsSignaling(x, y);
    }

    // comparePartialQuiet754_ctx's D8 gate, out of line so the core needs no frame for it: the
    // operands are canonicalized; a now-finite pair calls the core again, any other
    // goes to the canonical specials.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialQuiet754_ctx_canonicalEntry(d128 x, d128 y, context ctx)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isFinite(x) && d128_isFinite(y))
        {
            return comparePartialQuiet754_ctx(x, y, ctx);
        }
        return compareSpecialsQuiet_ctx(x, y, ctx);
    }

    // comparePartialSignaling754_ctx's D8 gate, out of line so the core needs no frame for it: the
    // operands are canonicalized; a now-finite pair calls the core again, any other
    // goes to the canonical specials.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialSignaling754_ctx_canonicalEntry(d128 x, d128 y, context ctx)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isFinite(x) && d128_isFinite(y))
        {
            return comparePartialSignaling754_ctx(x, y, ctx);
        }
        return compareSpecialsSignaling_ctx(x, y, ctx);
    }

    // --- one-word operands ---

    // x and y one-word (bothOneWord): a zero or differing signs decide by the signs
    // alone, x's signed sense (-1, 0 or 1) against y's; otherwise compareOneWord.
    // Returns -1, 0 or 1 (decimal128-c-bid's compareOneWordPair).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int compareOneWordPair(d128 x, d128 y)
    {
        ulong xCoefficient = (ulong)d128_coeffLo64(x), yCoefficient = (ulong)d128_coeffLo64(y);
        int xNegative = (int)((ulong)d128_rawHi64(x) >> 63);
        int yNegative = (int)((ulong)d128_rawHi64(y) >> 63);
        if (xCoefficient == 0 || yCoefficient == 0 || xNegative != yNegative)
        {
            int xSense = xCoefficient == 0 ? 0 : 1 - 2 * xNegative;
            int ySense = yCoefficient == 0 ? 0 : 1 - 2 * yNegative;
            return (xSense > ySense ? 1 : 0) - (xSense < ySense ? 1 : 0);
        }
        return compareOneWord(x, y);
    }

    // Whether x and y are both finite with one-word coefficients: Case A encodings whose
    // high words hold only the sign and the exponent. An infinity, a NaN or a Case B
    // pattern has the 11 prefix (isSpecialTerm); a Case A coefficient of 10^34 or more
    // (non-canonical, a zero) has high coefficient bits, and goes to the cores.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool bothOneWord(d128 x, d128 y)
    {
        return (d128_hi49(x) | d128_hi49(y)
            | d128_isSpecialTerm(d128_qExpAndSignBit(x)) | d128_isSpecialTerm(d128_qExpAndSignBit(y))) == 0;
    }

    // `compareOneWord` (Go's ubdCmpWord) returns -1, 0 or 1 as x is below, equal to or
    // above y, for x and y that pass `bothOneWord`. The coefficient of the operand with
    // the larger exponent is scaled by 10^gap, gap capped at 19 (a larger gap with a
    // nonzero coefficient decides by itself), and compared with the other after one
    // 64-by-64-bit multiply; the result is chosen without branches. The exponents are
    // the biased E fields: the bias cancels in the gap.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int compareOneWord(d128 x, d128 y)
    {
        ulong xCoefficient = (ulong)d128_coeffLo64(x), yCoefficient = (ulong)d128_coeffLo64(y);
        // The sign that counts: a zero is not negative.
        long xNegative = (long)(((ulong)d128_rawHi64(x) >> 63) & ((xCoefficient | (0UL - xCoefficient)) >> 63));
        long yNegative = (long)(((ulong)d128_rawHi64(y) >> 63) & ((yCoefficient | (0UL - yCoefficient)) >> 63));
        long gap = d128_saeExpOnly(d128_qExpAndSignBit(x)) - d128_saeExpOnly(d128_qExpAndSignBit(y));
        long swapped = gap >> 63; // all ones if x has the smaller exponent, and y is scaled
        ulong difference = (xCoefficient ^ yCoefficient) & (ulong)swapped;
        ulong scaled = xCoefficient ^ difference, other = yCoefficient ^ difference;
        long gapMagnitude = (gap ^ swapped) - swapped;
        long past19 = gapMagnitude - 19;
        int powerIndex = (int)(19 + (past19 & (past19 >> 63))); // min(gapMagnitude, 19) without a branch
        ulong high = mul64(scaled, p10lo(powerIndex), out ulong low);
        ulong far = ((ulong)(19 - gapMagnitude) >> 63) & ((scaled | (0UL - scaled)) >> 63);
        long below = low < other ? 1 : 0, above = other < low ? 1 : 0;
        long beyond = (long)(((high | (0UL - high)) >> 63) | far);
        long order = (above | beyond) - (below & ~beyond);
        order = (order ^ swapped) - swapped;      // reversed if the operands were swapped
        order = (order ^ -xNegative) + xNegative; // reversed for a negative x
        long signOrder = yNegative - xNegative;   // the order when the signs differ
        long signsDiffer = -(signOrder & 1);
        return (int)((order & ~signsDiffer) | (signOrder & signsDiffer));
    }

    // Whether x and y have equal high words that hold no coefficient bits and no 11
    // prefix: finite Case A encodings, one-word (so canonical), the same sign and
    // exponent. The BID form of d128_add_tte's inline test in the UBD ports; the 11
    // prefix (an infinity, a NaN or a Case B pattern) sets bit 62 of xh & (xh << 1).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool sameHighWordOneWord(d128 x, d128 y)
    {
        ulong xh = (ulong)d128_rawHi64(x);
        return ((xh ^ (ulong)d128_rawHi64(y)) | (xh << 15) | (xh & (xh << 1) & (1UL << 62))) == 0;
    }

    // -1, 0 or 1 for x and y that pass `sameHighWordOneWord`. The coefficients compare
    // as they are, reversed for a negative sign (two zeros of one sign are equal).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int compareSameHighWord(d128 x, d128 y)
    {
        ulong xCoefficient = (ulong)d128_coeffLo64(x), yCoefficient = (ulong)d128_coeffLo64(y);
        int order = (xCoefficient > yCoefficient ? 1 : 0) - (xCoefficient < yCoefficient ? 1 : 0);
        int negative = (int)((ulong)d128_rawHi64(x) >> 63);
        return (order ^ -negative) + negative;
    }

    // The quiet compare past the inline tests: the pairs that are not both one-word, by
    // the general core. Out of line, like d128_add_slow_tte.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialQuiet754Slow(d128 x, d128 y)
    {
        return comparePartialQuiet754(x, y);
    }

    // The signaling compare past the inline tests: the pairs that are not both
    // one-word, by the general core.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int comparePartialSignaling754Slow(d128 x, d128 y)
    {
        return comparePartialSignaling754(x, y);
    }

    // The quiet core for the entries without a context: inline, the same sign and
    // exponent with one-word coefficients, then any other pair of one-word coefficients
    // (compareOneWord); every other pair goes to comparePartialQuiet754Slow. Taking the
    // second one-word case inline keeps a call off it (in decimal128-c it cost POWER9
    // taxi_trips and tax_preparation time).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int comparePartialQuiet754WithWordPath(d128 x, d128 y)
    {
        if (sameHighWordOneWord(x, y))
        {
            return compareSameHighWord(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        if (bothOneWord(x, y))
        {
            return compareOneWord(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        return comparePartialQuiet754Slow(x, y);
    }

    // The signaling core for the entries without a context, as the quiet one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int comparePartialSignaling754WithWordPath(d128 x, d128 y)
    {
        if (sameHighWordOneWord(x, y))
        {
            return compareSameHighWord(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        if (bothOneWord(x, y))
        {
            return compareOneWord(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        return comparePartialSignaling754Slow(x, y);
    }

    // --- Int boundary (quiet) ---

    // IEEE 754 quiet compare. Returns a `CMP754_*` code; NaN operands yield
    // `CMP754_UNORDERED`.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int d128_comparePartial(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y);
    }

    // IEEE 754 signaling compare. As `d128_comparePartial`, but signals invalid on any
    // NaN. Returns a `CMP754_*` code.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int d128_comparePartialSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y);
    }

    // Magnitude compare of two finite-nonzero values: -1 / 0 / +1. Shared with the
    // add and subtract cores.
    internal static int cmpMagFnzFnz(d128 x, d128 y)
    {
        verify("", d128.d128_isFiniteNonzero(x) && d128.d128_isFiniteNonzero(y));
        int qDelta = d128.d128_qExp(x) - d128.d128_qExp(y);
        if (qDelta >= 34)
        {
            return 1;
        }
        if (qDelta <= -34)
        {
            return -1;
        }
        U128 xCoeff = d128.d128_u128(x);
        U128 yCoeff = d128.d128_u128(y);
        int xBitLen = bitLen_int_128(xCoeff.dw0, xCoeff.dw1);
        int yBitLen = bitLen_int_128(yCoeff.dw0, yCoeff.dw1);
        int xDigitLen = digitLen_int_128_withBitLen(xCoeff.dw0, xCoeff.dw1, xBitLen);
        int yDigitLen = digitLen_int_128_withBitLen(yCoeff.dw0, yCoeff.dw1, yBitLen);
        int cmpBExp = compareBExpMagnitudeFnzFnz(d128.d128_qExp(x), xBitLen, xDigitLen, d128.d128_qExp(y), yBitLen, yDigitLen);
        if (cmpBExp != 0)
        {
            return cmpBExp;
        }
        U128 xAligned = xCoeff;
        U128 yAligned = yCoeff;
        // |qDelta| is bounded by digitLen_max (34 for decimal128) because sciExps
        // match, so qDelta = digitLen_y - digitLen_x. The binary-bracket pre-check
        // makes typical qDelta small but doesn't tighten this worst-case bound.
        if (qDelta > 0)
        {
            xAligned = mulPow10_128_128(xAligned.dw0, xAligned.dw1, qDelta);
        }
        else if (qDelta < 0)
        {
            yAligned = mulPow10_128_128(yAligned.dw0, yAligned.dw1, -qDelta);
        }
        return cmp_int_128x128(xAligned.dw0, xAligned.dw1, yAligned.dw0, yAligned.dw1);
    }

    private static int compareBExpMagnitudeFnzFnz(int xQExp, int xBitLen, int xDigitLen, int yQExp, int yBitLen, int yDigitLen)
    {
        int xE = eExpFnz(xQExp, xDigitLen);
        int yE = eExpFnz(yQExp, yDigitLen);
        if (xE != yE)
        {
            return (int)((long)(xE - yE) >> 63) | 1; // -1 or 1
        }
        if (calcBExpMin(xBitLen, xQExp) > calcBExpMax(yBitLen, yQExp))
        {
            return 1;
        }
        if (calcBExpMax(xBitLen, xQExp) < calcBExpMin(yBitLen, yQExp))
        {
            return -1;
        }
        return 0;
    }

    private static int eExpFnz(int qExp, int digitLen)
    {
        verify("", digitLen > 0);
        return qExp + digitLen - 1;
    }

    // --- quiet Boolean predicates (11) ---

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isEqual(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotEqual(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) != CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLess(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) == CMP754_LT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLessEqual(d128 x, d128 y)
    {
        int r = comparePartialQuiet754WithWordPath(x, y);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreater(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) == CMP754_GT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreaterEqual(d128 x, d128 y)
    {
        int r = comparePartialQuiet754WithWordPath(x, y);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isUnordered(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) == CMP754_UNORDERED;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isOrdered(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) != CMP754_UNORDERED;
    }

    // `not(x > y)` -- true when `x <= y` or unordered. Distinct from
    // `isLessEqual` because NaN cases differ: this returns true on
    // unordered, the other false.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotGreater(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) != CMP754_GT;
    }

    // `not(x < y)` -- true when `x >= y` or unordered.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotLess(d128 x, d128 y)
    {
        return comparePartialQuiet754WithWordPath(x, y) != CMP754_LT;
    }

    // True when `x > y` or unordered.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreaterUnordered(d128 x, d128 y)
    {
        int r = comparePartialQuiet754WithWordPath(x, y);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    // True when `x < y` or unordered.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLessUnordered(d128 x, d128 y)
    {
        int r = comparePartialQuiet754WithWordPath(x, y);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    // --- signaling Boolean predicates (11) — quiet-path no-op, same values ---

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isEqualSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotEqualSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) != CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLessSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) == CMP754_LT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLessEqualSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754WithWordPath(x, y);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreaterSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) == CMP754_GT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreaterEqualSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754WithWordPath(x, y);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isUnorderedSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) == CMP754_UNORDERED;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isOrderedSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) != CMP754_UNORDERED;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotGreaterSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) != CMP754_GT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isNotLessSignaling(d128 x, d128 y)
    {
        return comparePartialSignaling754WithWordPath(x, y) != CMP754_LT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isGreaterUnorderedSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754WithWordPath(x, y);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isLessUnorderedSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754WithWordPath(x, y);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    private static int compareFinFin(d128 x, d128 y)
    {
        verify("", d128_bothFinite(x, y));
        if (d128_isZeroGivenFiniteCanonical(x))
        {
            if (d128_isZeroGivenFiniteCanonical(y))
            {
                return CMP754_EQ;
            }
            if (d128_signFlag(y))
            {
                return CMP754_GT;
            }
            return CMP754_LT;
        }
        if (d128_isZeroGivenFiniteCanonical(y))
        {
            if (d128_signFlag(x))
            {
                return CMP754_LT;
            }
            return CMP754_GT;
        }
        bool xSignFlag = d128_signFlag(x);
        if (xSignFlag != d128_signFlag(y))
        {
            if (xSignFlag)
            {
                return CMP754_LT;
            }
            return CMP754_GT;
        }
        int cmpMag = cmpMagFnzFnz(x, y);
        if (cmpMag == 0)
        {
            return CMP754_EQ;
        }
        int signedVal = cmpMag;
        if (xSignFlag)
        {
            signedVal = -cmpMag;
        }
        return comparison754FromSignum(signedVal);
    }

    private static int compareNonFinite(d128 x, d128 y)
    {
        verify("", !d128_isNaN(x) && !d128_isNaN(y));
        verify("", d128_isInfinite(x) || d128_isInfinite(y));
        if (d128_isInfinite(x) && d128_isInfinite(y))
        {
            if (d128_signFlag(x) == d128_signFlag(y))
            {
                return CMP754_EQ;
            }
            if (d128_signFlag(x))
            {
                return CMP754_LT;
            }
            return CMP754_GT;
        }
        if (d128_isInfinite(x))
        {
            if (d128_signFlag(x))
            {
                return CMP754_LT;
            }
            return CMP754_GT;
        }
        if (d128_signFlag(y))
        {
            return CMP754_GT;
        }
        return CMP754_LT;
    }

    // --- context-aware cores ---

    internal static int comparePartialQuiet754_ctx(d128 x, d128 y, context ctx)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothOneWord(x, y))
        {
            return compareOneWordPair(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; the others
        // go to the out-of-line canonicalizing entry.
        if (!d128_bothFiniteCanonical(x, y))
        {
            return comparePartialQuiet754_ctx_canonicalEntry(x, y, ctx);
        }
        return compareFinFin(x, y);
    }

    internal static int comparePartialSignaling754_ctx(d128 x, d128 y, context ctx)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothOneWord(x, y))
        {
            return compareOneWordPair(x, y) + 1; // CMP754_LT, _EQ or _GT
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; the others
        // go to the out-of-line canonicalizing entry.
        if (!d128_bothFiniteCanonical(x, y))
        {
            return comparePartialSignaling754_ctx_canonicalEntry(x, y, ctx);
        }
        return compareFinFin(x, y);
    }

    internal static int d128_comparePartial_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx);
    }

    internal static int d128_comparePartialSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx);
    }

    // --- quiet Boolean predicates (ctx) ---

    internal static bool d128_isEqual_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) == CMP754_EQ;
    }

    internal static bool d128_isNotEqual_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) != CMP754_EQ;
    }

    internal static bool d128_isLess_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) == CMP754_LT;
    }

    internal static bool d128_isLessEqual_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    internal static bool d128_isGreater_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) == CMP754_GT;
    }

    internal static bool d128_isGreaterEqual_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    internal static bool d128_isUnordered_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) == CMP754_UNORDERED;
    }

    internal static bool d128_isOrdered_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) != CMP754_UNORDERED;
    }

    internal static bool d128_isNotGreater_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) != CMP754_GT;
    }

    internal static bool d128_isNotLess_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialQuiet754_ctx(x, y, ctx) != CMP754_LT;
    }

    internal static bool d128_isGreaterUnordered_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    internal static bool d128_isLessUnordered_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    // --- signaling Boolean predicates (ctx) ---

    internal static bool d128_isEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) == CMP754_EQ;
    }

    internal static bool d128_isNotEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) != CMP754_EQ;
    }

    internal static bool d128_isLessSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) == CMP754_LT;
    }

    internal static bool d128_isLessEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    internal static bool d128_isGreaterSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) == CMP754_GT;
    }

    internal static bool d128_isGreaterEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    internal static bool d128_isUnorderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) == CMP754_UNORDERED;
    }

    internal static bool d128_isOrderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) != CMP754_UNORDERED;
    }

    internal static bool d128_isNotGreaterSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) != CMP754_GT;
    }

    internal static bool d128_isNotLessSignaling_ctx(d128 x, d128 y, context ctx)
    {
        return comparePartialSignaling754_ctx(x, y, ctx) != CMP754_LT;
    }

    internal static bool d128_isGreaterUnorderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    internal static bool d128_isLessUnorderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }
}

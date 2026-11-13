// IEEE 754-2019 §5.6.1 comparison. Two tri-state cores (quiet / signaling) over
// Comparison754, the 22 required Boolean predicates, and the Int CMP754_* shims.
// NaN operands yield UNORDERED; the quiet cores signal invalid only on sNaN, the
// signaling cores on any NaN. The magnitude compare (cmpMagFnzFnz) lives in
// CompareMag.cs.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128ArithCompare
{
    // Comparison754 tri-state codes (the wrapper/core boundary value).
    public const int CMP754_LT = 0;
    public const int CMP754_EQ = 1;
    public const int CMP754_GT = 2;
    public const int CMP754_UNORDERED = 3;

    private static int comparison754FromSignum(int signum)
    {
        verify("", signum >= -1 && signum <= 1);
        return signum + 1;
    }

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

    public static int comparePartialQuiet754(d128 x, d128 y)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothFinite(x, y))
        {
            return compareFinFin(x, y);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    public static int comparePartialSignaling754(d128 x, d128 y)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothFinite(x, y))
        {
            return compareFinFin(x, y);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return CMP754_UNORDERED; // signal is a no-op on the quiet path
        }
        return compareNonFinite(x, y);
    }

    // --- Int boundary (quiet) ---

    public static int d128_comparePartial(d128 x, d128 y) => comparePartialQuiet754(x, y);

    public static int d128_comparePartialSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y);

    // --- quiet Boolean predicates (11) ---

    public static bool d128_isEqual(d128 x, d128 y) => comparePartialQuiet754(x, y) == CMP754_EQ;

    public static bool d128_isNotEqual(d128 x, d128 y) => comparePartialQuiet754(x, y) != CMP754_EQ;

    public static bool d128_isLess(d128 x, d128 y) => comparePartialQuiet754(x, y) == CMP754_LT;

    public static bool d128_isLessEqual(d128 x, d128 y)
    {
        int r = comparePartialQuiet754(x, y);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    public static bool d128_isGreater(d128 x, d128 y) => comparePartialQuiet754(x, y) == CMP754_GT;

    public static bool d128_isGreaterEqual(d128 x, d128 y)
    {
        int r = comparePartialQuiet754(x, y);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    public static bool d128_isUnordered(d128 x, d128 y) => comparePartialQuiet754(x, y) == CMP754_UNORDERED;

    public static bool d128_isOrdered(d128 x, d128 y) => comparePartialQuiet754(x, y) != CMP754_UNORDERED;

    public static bool d128_isNotGreater(d128 x, d128 y) => comparePartialQuiet754(x, y) != CMP754_GT;

    public static bool d128_isNotLess(d128 x, d128 y) => comparePartialQuiet754(x, y) != CMP754_LT;

    public static bool d128_isGreaterUnordered(d128 x, d128 y)
    {
        int r = comparePartialQuiet754(x, y);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    public static bool d128_isLessUnordered(d128 x, d128 y)
    {
        int r = comparePartialQuiet754(x, y);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    // --- signaling Boolean predicates (11) — quiet-path no-op, same values ---

    public static bool d128_isEqualSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) == CMP754_EQ;

    public static bool d128_isNotEqualSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) != CMP754_EQ;

    public static bool d128_isLessSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) == CMP754_LT;

    public static bool d128_isLessEqualSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754(x, y);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    public static bool d128_isGreaterSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) == CMP754_GT;

    public static bool d128_isGreaterEqualSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754(x, y);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    public static bool d128_isUnorderedSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) == CMP754_UNORDERED;

    public static bool d128_isOrderedSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) != CMP754_UNORDERED;

    public static bool d128_isNotGreaterSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) != CMP754_GT;

    public static bool d128_isNotLessSignaling(d128 x, d128 y) => comparePartialSignaling754(x, y) != CMP754_LT;

    public static bool d128_isGreaterUnorderedSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754(x, y);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    public static bool d128_isLessUnorderedSignaling(d128 x, d128 y)
    {
        int r = comparePartialSignaling754(x, y);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    private static int compareFinFin(d128 x, d128 y)
    {
        verify("", bothFinite(x, y));
        if (d128_isZER(x))
        {
            if (d128_isZER(y))
            {
                return CMP754_EQ;
            }
            if (d128_signFlag(y))
            {
                return CMP754_GT;
            }
            return CMP754_LT;
        }
        if (d128_isZER(y))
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
        verify("", !d128_isNAN(x) && !d128_isNAN(y));
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isINF(x) && d128_isINF(y))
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
        if (d128_isINF(x))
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

    public static int comparePartialQuiet754_ctx(d128 x, d128 y, context ctx)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothFinite(x, y))
        {
            return compareFinFin(x, y);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            if (d128_isSNAN(x) || d128_isSNAN(y))
            {
                ctxSignalInvalidOperation_ctxnull(ctx, InvalidCause.CAUSE_SNAN_OPERAND);
            }
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    public static int comparePartialSignaling754_ctx(d128 x, d128 y, context ctx)
    {
        int fast = compareFastAligned(x, y);
        if (fast != CMP754_SLOW)
        {
            return fast;
        }
        if (bothFinite(x, y))
        {
            return compareFinFin(x, y);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            InvalidCause cause = InvalidCause.CAUSE_NAN_OPERAND;
            if (d128_isSNAN(x) || d128_isSNAN(y))
            {
                cause = InvalidCause.CAUSE_SNAN_OPERAND;
            }
            ctxSignalInvalidOperation_ctxnull(ctx, cause);
            return CMP754_UNORDERED;
        }
        return compareNonFinite(x, y);
    }

    public static int d128_comparePartial_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx);

    public static int d128_comparePartialSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx);

    // --- quiet Boolean predicates (ctx) ---

    public static bool d128_isEqual_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) == CMP754_EQ;

    public static bool d128_isNotEqual_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) != CMP754_EQ;

    public static bool d128_isLess_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) == CMP754_LT;

    public static bool d128_isLessEqual_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    public static bool d128_isGreater_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) == CMP754_GT;

    public static bool d128_isGreaterEqual_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    public static bool d128_isUnordered_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) == CMP754_UNORDERED;

    public static bool d128_isOrdered_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) != CMP754_UNORDERED;

    public static bool d128_isNotGreater_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) != CMP754_GT;

    public static bool d128_isNotLess_ctx(d128 x, d128 y, context ctx) => comparePartialQuiet754_ctx(x, y, ctx) != CMP754_LT;

    public static bool d128_isGreaterUnordered_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    public static bool d128_isLessUnordered_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialQuiet754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }

    // --- signaling Boolean predicates (ctx) ---

    public static bool d128_isEqualSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) == CMP754_EQ;

    public static bool d128_isNotEqualSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) != CMP754_EQ;

    public static bool d128_isLessSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) == CMP754_LT;

    public static bool d128_isLessEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_EQ;
    }

    public static bool d128_isGreaterSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) == CMP754_GT;

    public static bool d128_isGreaterEqualSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_EQ;
    }

    public static bool d128_isUnorderedSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) == CMP754_UNORDERED;

    public static bool d128_isOrderedSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) != CMP754_UNORDERED;

    public static bool d128_isNotGreaterSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) != CMP754_GT;

    public static bool d128_isNotLessSignaling_ctx(d128 x, d128 y, context ctx) => comparePartialSignaling754_ctx(x, y, ctx) != CMP754_LT;

    public static bool d128_isGreaterUnorderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_GT || r == CMP754_UNORDERED;
    }

    public static bool d128_isLessUnorderedSignaling_ctx(d128 x, d128 y, context ctx)
    {
        int r = comparePartialSignaling754_ctx(x, y, ctx);
        return r == CMP754_LT || r == CMP754_UNORDERED;
    }
}

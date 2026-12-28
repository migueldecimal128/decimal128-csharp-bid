// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 5.3.1 minimum / maximum operations. Eight variants from three
// orthogonal axes:
//   - min vs max
//   - numeric vs not (numeric: NaN treated as missing operand)
//   - magnitude vs not (compare |x| vs |y|; numeric value used to break ties)
// On magnitude ties, the numeric-value comparison determines the result (e.g.
// minimumMagnitude(-3, +3) returns -3). On numeric-value ties between distinct cohorts
// or signed zeros, totalOrder breaks the tie. These quiet forms raise no flags, even on
// a signaling NaN; the _ctx forms in D128CtxMinMax add flag observability.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D128TotalOrder;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128MinMax
{
    // Op encoding (matches the sibling ports).
    internal const int maxMask = 1;
    internal const int magMask = 2;
    internal const int numMask = 4;

    internal const int minOp       = 0;
    internal const int maxOp       = maxMask;
    internal const int minMagOp    = magMask;
    internal const int maxMagOp    = maxMask | magMask;
    internal const int minNumOp    = numMask;
    internal const int maxNumOp    = maxMask | numMask;
    internal const int minMagNumOp = magMask | numMask;
    internal const int maxMagNumOp = maxMask | magMask | numMask;

    internal static d128 d128_minimum(d128 x, d128 y)
    {
        return minMaxImpl(x, y, minOp);
    }

    internal static d128 d128_maximum(d128 x, d128 y)
    {
        return minMaxImpl(x, y, maxOp);
    }

    internal static d128 d128_minimumNumber(d128 x, d128 y)
    {
        return minMaxImpl(x, y, minNumOp);
    }

    internal static d128 d128_maximumNumber(d128 x, d128 y)
    {
        return minMaxImpl(x, y, maxNumOp);
    }

    internal static d128 d128_minimumMagnitude(d128 x, d128 y)
    {
        return minMaxImpl(x, y, minMagOp);
    }

    internal static d128 d128_maximumMagnitude(d128 x, d128 y)
    {
        return minMaxImpl(x, y, maxMagOp);
    }

    internal static d128 d128_minimumMagnitudeNumber(d128 x, d128 y)
    {
        return minMaxImpl(x, y, minMagNumOp);
    }

    internal static d128 d128_maximumMagnitudeNumber(d128 x, d128 y)
    {
        return minMaxImpl(x, y, maxMagNumOp);
    }

    private static d128 minMaxImpl(d128 x, d128 y, int op)
    {
        // Classify at entry (work order §2): min/max return an operand, so the
        // returned bits must be the canonical encoding; the zero-cohort quantum
        // tiebreak also reads qExp.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x) || !d128.d128_isFiniteCanonical(y))
        {
            x = d128.d128_canonicalized(x);
            y = d128.d128_canonicalized(y);
            if (d128.d128_isFinite(x) && d128.d128_isFinite(y))
            {
                return minMaxImpl(x, y, op);
            }
        }
        if (!d128.d128_isNaN(x) && !d128.d128_isNaN(y))
        {
            return minMaxNonNaN(x, y, op);
        }
        return minMaxNaN(x, y, op);
    }

    private static d128 minMaxNonNaN(d128 x, d128 y, int op)
    {
        int cmp;
        if ((op & magMask) != 0)
        {
            cmp = cmpNumericMagnitude(x, y);
        }
        else
        {
            cmp = cmpNumericSigned(x, y);
        }
        if (cmp == 0)
        {
            cmp = d128_cmpTotal(x, y);
        }
        // cmp >= 0 means x >= y. For max we want x; for min we want y.
        bool pickX = (cmp >= 0) == ((op & maxMask) != 0);
        return pickX ? x : y;
    }

    private static d128 minMaxNaN(d128 x, d128 y, int op)
    {
        verify("", d128.d128_isNaN(x) || d128.d128_isNaN(y));
        if ((op & numMask) != 0)
        {
            // numeric variant: NaN treated as a missing operand.
            if (!d128.d128_isNaN(x))
            {
                if (d128.d128_isSignaling(y))
                {
                    signalInvalidCmp754_quiet();
                }
                return x;
            }
            if (!d128.d128_isNaN(y))
            {
                if (d128.d128_isSignaling(x))
                {
                    signalInvalidCmp754_quiet();
                }
                return y;
            }
            // both NaN: fall through to propagation
        }
        return propagateNAN(x, y);
    }

    private static d128 propagateNAN(d128 x, d128 y)
    {
        verify("", d128.d128_isNaN(x) || d128.d128_isNaN(y));
        if (d128.d128_isSignaling(x))
        {
            return d128.d128_quieted(x);
        }
        if (d128.d128_isSignaling(y))
        {
            return d128.d128_quieted(y);
        }
        if (d128.d128_isNaN(x))
        {
            return d128.d128_quieted(x);
        }
        return d128.d128_quieted(y);
    }

    // Signed numeric compare for min/max. Returns -1/0/1. Assumes no NaN.
    // Treats +0 == -0. Cohort differences yield 0.
    private static int cmpNumericSigned(d128 x, d128 y)
    {
        verify("", !d128.d128_isNaN(x) && !d128.d128_isNaN(y));
        if (d128.d128_bothFinite(x, y))
        {
            if (d128.d128_isZero(x) && d128.d128_isZero(y))
            {
                return 0;
            }
            if (d128.d128_isZero(x))
            {
                if (d128.d128_signFlag(y))
                {
                    return 1;
                }
                return -1;
            }
            if (d128.d128_isZero(y))
            {
                if (d128.d128_signFlag(x))
                {
                    return -1;
                }
                return 1;
            }
            // both FNZ
            bool xSignFlag = d128.d128_signFlag(x);
            if (xSignFlag != d128.d128_signFlag(y))
            {
                if (xSignFlag)
                {
                    return -1;
                }
                return 1;
            }
            int cmpMag = cmpMagFnzFnz(x, y);
            if (xSignFlag)
            {
                return -cmpMag;
            }
            return cmpMag;
        }
        // at least one INF
        if (d128.d128_isInfinite(x) && d128.d128_isInfinite(y))
        {
            if (d128.d128_signFlag(x) == d128.d128_signFlag(y))
            {
                return 0;
            }
            if (d128.d128_signFlag(x))
            {
                return -1;
            }
            return 1;
        }
        if (d128.d128_isInfinite(x))
        {
            if (d128.d128_signFlag(x))
            {
                return -1;
            }
            return 1;
        }
        if (d128.d128_signFlag(y))
        {
            return 1;
        }
        return -1;
    }

    // Unsigned magnitude compare for min/max. Returns -1/0/1. Assumes no NaN.
    private static int cmpNumericMagnitude(d128 x, d128 y)
    {
        verify("", !d128.d128_isNaN(x) && !d128.d128_isNaN(y));
        if (d128.d128_isFiniteNonzero(x) && d128.d128_isFiniteNonzero(y))
        {
            return cmpMagFnzFnz(x, y);
        }
        int xInf = d128.d128_isInfinite(x) ? 1 : 0;
        int yInf = d128.d128_isInfinite(y) ? 1 : 0;
        int xZer = d128.d128_isZero(x) ? 1 : 0;
        int yZer = d128.d128_isZero(y) ? 1 : 0;
        return (xInf - yInf) | (yZer - xZer);
    }
}

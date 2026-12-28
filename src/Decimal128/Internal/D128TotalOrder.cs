// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754 Section 5.10 totalOrder, and totalOrderMag on |x| and |y|. Ordering (least
// to greatest):
//   -qNaN < -sNaN < -Inf < -finite < -0 < +0 < +finite < +Inf < +sNaN < +qNaN
// Within a finite cohort: for positives, smaller exponent comes first (1.0 < 1.00);
// for negatives, larger exponent comes first (-1.00 < -1.0). NaNs are ordered by
// payload (sign-adjusted).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.D128ArithCompare;

namespace Decimal128.Internal;

internal static class D128TotalOrder
{
    // Returns `true` iff `x` totalOrders before-or-equal-to `other`.
    internal static bool d128_isTotallyOrdered(d128 x, d128 other)
    {
        return d128_cmpTotal(x, other) <= 0;
    }

    // Returns `true` iff `|x|` totalOrders before-or-equal-to `|other|`.
    internal static bool d128_isTotallyOrderedMag(d128 x, d128 other)
    {
        return d128_cmpTotalMag(x, other) <= 0;
    }

    // Internal: returns negative / 0 / positive, like memcmp.
    internal static int d128_cmpTotal(d128 x, d128 y)
    {
        int xSignMask = (int)d128.d128_signMask(x); // 0 or -1
        int ySignMask = (int)d128.d128_signMask(y);
        if (xSignMask != ySignMask)
        {
            // x negative, y non-negative -> x first (-1)
            // x non-negative, y negative -> y first (+1)
            return (xSignMask << 1) + 1;
        }
        int cmpMag = d128_cmpTotalMag(x, y);
        return negateForSign(cmpMag, xSignMask);
    }

    internal static int d128_cmpTotalMag(d128 x, d128 y)
    {
        // Classify at entry (work order §2): §5.10 orders representations, not
        // encodings — non-canonical operands order as their canonical data
        // (Case B zeros by their quantum, oversized payloads as payload 0).
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x) || !d128.d128_isFiniteCanonical(y))
        {
            x = d128.d128_canonicalized(x);
            y = d128.d128_canonicalized(y);
            if (d128.d128_isFinite(x) && d128.d128_isFinite(y))
            {
                return d128_cmpTotalMag(x, y);
            }
        }
        bool xNaN = d128.d128_isNaN(x);
        bool yNaN = d128.d128_isNaN(y);
        if (!xNaN && !yNaN)
        {
            return cmpTotalMagNotNaN(x, y);
        }
        return cmpTotalMagNaN(x, y, xNaN, yNaN);
    }

    private static int cmpTotalMagNotNaN(d128 x, d128 y)
    {
        if (d128.d128_isFiniteNonzero(x) && d128.d128_isFiniteNonzero(y))
        {
            return cmpTotalMagFnzFnz(x, y);
        }
        // INF beats everything else in magnitude.
        if (d128.d128_isInfinite(x))
        {
            return (d128.d128_isInfinite(y)) ? 0 : 1;
        }
        if (d128.d128_isInfinite(y))
        {
            return -1;
        }
        // No INF, no NaN. Remaining: FNZ vs ZER, ZER vs FNZ, ZER vs ZER.
        // FNZ has greater magnitude than ZER.
        if (d128.d128_isFiniteNonzero(x))
        {
            return 1;
        }
        if (d128.d128_isFiniteNonzero(y))
        {
            return -1;
        }
        // both ZER (possibly distinct cohorts)
        verify("", d128.d128_isZero(x) && d128.d128_isZero(y));
        return cmpInt(d128.d128_qExp(x), d128.d128_qExp(y));
    }

    private static int cmpTotalMagFnzFnz(d128 x, d128 y)
    {
        int cmpMag = cmpMagFnzFnz(x, y);
        int cmpExp = cmpInt(d128.d128_qExp(x), d128.d128_qExp(y));
        // If magnitudes are equal (same cohort), tie-break on exponent.
        // Branchless: build mask = -1 iff cmpMag == 0, else 0.
        int cmpMagIsZeroMask = ~(cmpMag | -cmpMag) >> 31;
        return cmpMag | (cmpExp & cmpMagIsZeroMask);
    }

    private static int cmpTotalMagNaN(d128 x, d128 y, bool xNaN, bool yNaN)
    {
        verify("", xNaN || yNaN);
        if (!xNaN)
        {
            return -1; // non-NaN < NaN in magnitude
        }
        if (!yNaN)
        {
            return 1;
        }
        // Both NaN. sNaN sorts after qNaN in the positive half (larger magnitude).
        bool xSNAN = d128.d128_isSignaling(x);
        bool ySNAN = d128.d128_isSignaling(y);
        if (xSNAN != ySNAN)
        {
            if (xSNAN)
            {
                return -1;
            }
            return 1;
        }
        // Same NaN kind: order by payload.
        U128 xPayload = d128.d128_nanPayload(x);
        U128 yPayload = d128.d128_nanPayload(y);
        return cmp_int_128x128(xPayload.dw0, xPayload.dw1, yPayload.dw0, yPayload.dw1);
    }

    private static int cmpInt(int a, int b)
    {
        if (a < b)
        {
            return -1;
        }
        if (a > b)
        {
            return 1;
        }
        return 0;
    }

    // (cmp ^ signMask) - signMask: cmp when signMask == 0, -cmp when signMask ==
    // -1.
    private static int negateForSign(int cmp, int signMask)
    {
        return (cmp ^ signMask) - signMask;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// stripTrailingZeros, an extended operation: removes up to maxToStrip trailing decimal
// zeros from a finite value's coefficient and raises its exponent by the same count,
// capped by the upward exponent room. The numeric value is unchanged; only the cohort
// representation differs. sqrt uses it for its GDAS ideal-exponent reduction.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Strip;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128StripTrailingZeros
{
    // Returns this value with up to `maxToStrip` trailing decimal zeros
    // removed from the coefficient, increasing `qExp` by the same count.
    // The numeric value is unchanged.
    //
    // Non-finite values: infinities are returned unchanged; NaNs propagate
    // (with sNaN quieted -- no flag raised under Quiet).
    // Zeros collapse to the canonical zero with `qExp = 0`.
    //
    // - Parameter maxToStrip: Upper bound on zeros to remove. Defaults
    //   to 99 which effectively means "strip all available".
    internal static d128 d128_stripTrailingZeros(d128 x, int maxToStrip)
    {
        return stripTrailingZerosImpl(x, maxToStrip, null);
    }

    internal static d128 d128_stripTrailingZeros_ctx(d128 x, int maxToStrip, context ctx)
    {
        return stripTrailingZerosImpl(x, maxToStrip, ctx);
    }

    // Shared implementation. `ctx == nil` for Quiet, non-nil for ctx-aware.
    private static d128 stripTrailingZerosImpl(d128 x, int maxToStrip, context? ctxnull)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return stripTrailingZerosImpl(x, maxToStrip, ctxnull);
            }
        }
        if (d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        if (d128_isInfinite(x))
        {
            return x;
        }
        if (d128_isZero(x))
        {
            return d128_zero(d128_signFlag(x), 0);
        }
        if (maxToStrip <= 0)
        {
            return x;
        }
        int xQ = d128_qExp(x);
        int effectiveMax = Math.Min(maxToStrip, 6111 - xQ);
        if (effectiveMax <= 0)
        {
            return x;
        }
        stripped128StripCount ss = strip_s128sc_128(d128_coeffLo64(x), d128_hi49(x), effectiveMax);
        if (ss.stripCount == 0)
        {
            return x;
        }
        return d128.decimalFNZ_64x64(d128_signFlag(x), xQ + (int)ss.stripCount, ss.strippedDw0, ss.strippedDw1);
    }
}

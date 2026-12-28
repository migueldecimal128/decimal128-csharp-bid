// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 §9.2 compound(x, n) = (1+x)^n, Go's math/decimal Compound: the special
// cases and the exact powers decided from the coefficients, and the rest computed in
// multiple precision (MultiPrecisionElementary.cs) and rounded once, so that the results
// are Go's bit for bit under ties to even. Go rounds only to nearest with ties to even;
// the other rounding directions round the same 37 digits and sticky bit, which serve any
// direction. The flags are the port's: an x below -1 (and -inf) is an invalid operation,
// -1 to a negative power a division by zero, and the rounding signals inexact, overflow
// and underflow. Ported from decimal128-c (core/src/D128Compound.c).

using static Decimal128.Internal.context;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Compound
{
    // --- ladder ---

    internal static d128 d128_compound_tte(d128 x, int n)
    {
        return d128_compound_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_compound_rnd(d128 x, int n, Round rnd)
    {
        return d128_compound_rnd_ctxnull(x, n, rnd, null);
    }
    internal static d128 d128_compound_ctx(d128 x, int n, context ctx)
    {
        return d128_compound_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 compound(x, n) = (1 + x)^n for x >= -1 and integer n,
    // correctly rounded in every rounding direction.
    internal static d128 d128_compound_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_compound_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_compound_rnd_ctxnull(x, n, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(x))
        {
            // compound(x, 0) is 1 for a quiet NaN (IEEE 754-2019 §9.2).
            if (n == 0 && d128.d128_isQuietNaN(x))
            {
                return d128.d128_fromInt64(1);
            }
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        UnpackedDecimal dx = unpackedFromD128(x);
        UnroundedResult r = multiPrecisionCompound128(dx, n);
        switch (r.value.kind)
        {
            case UnpackedKind.UNPACKED_NAN:
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_COMPOUND_X_LT_NEG_ONE, d128.D128_QNAN0);
            case UnpackedKind.UNPACKED_INFINITY:
                if (dx.kind == UnpackedKind.UNPACKED_FINITE)
                {
                    return ctxSignalDivByZero_ctxnull(ctxnull, false); // (1 + -1)^(n<0)
                }
                return d128.D128_POS_INFINITY; // (1 + inf)^(n>0)
            default:
                break;
        }
        // The coefficient has 37 digits when sticky is set, so the rounding drops at least
        // three and the fraction below its last digit only breaks a tie among them.
        return roundUnroundedResult_ctxnull(r, rounding, ctxnull);
    }
}

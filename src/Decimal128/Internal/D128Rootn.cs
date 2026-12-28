// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// rootn(x, n) = x^(1/n) for an integer n != 0. n = 1 is x itself, n = 2 a square root
// and n = -1 a reciprocal: one correctly rounded operation each. Any other n is computed
// in multiple precision to as many digits as the rounding needs
// (MultiPrecisionElementary.cs, Go's math/decimal method), then rounded once: correctly
// rounded in every rounding direction. An exact root takes the preferred exponent
// floor(Q(x) / n).

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128Sqrt;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Rootn
{
    private static readonly d128 D128_ROOTN_ONE = d128.d128_fromInt64(1);

    // --- ladder ---

    internal static d128 d128_rootn_tte(d128 x, int n)
    {
        return d128_rootn_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_rootn_rnd(d128 x, int n, Round rnd)
    {
        return d128_rootn_rnd_ctxnull(x, n, rnd, null);
    }
    internal static d128 d128_rootn_ctx(d128 x, int n, context ctx)
    {
        return d128_rootn_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 rootn(x, n) = x^(1/n) for integer n != 0, correctly
    // rounded in every rounding direction.
    internal static d128 d128_rootn_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_rootn_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_rootn_rnd_ctxnull(x, n, rounding, ctxnull);
            }
        }
        if (n == 0)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);
        }
        bool xSign = d128.d128_signFlag(x);
        bool nIsOdd = (n & 1) != 0;

        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x))
            {
                // rootn(±0, n): n < 0 -> ±inf (divideByZero); n > 0 -> ±0. Sign carries
                // only for odd n.
                bool resultSign = nIsOdd && xSign;
                if (n < 0)
                {
                    return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
                }
                return d128.d128_zero(resultSign, 0);
            }
            // Finite non-zero.
            if (xSign && !nIsOdd)
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);   // even root of a negative
            }
            return rootnFNZ(x, n, rounding, ctxnull);
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isInfinite(x));
        // x = ±inf.
        if (xSign && nIsOdd)
        {
            return (n < 0) ? d128.d128_zero(true, 0) : d128.D128_NEG_INFINITY;    // -inf, odd n
        }
        if (xSign)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);   // -inf, even n
        }
        return (n < 0) ? d128.d128_zero(false, 0) : d128.D128_POS_INFINITY;        // +inf
    }

    private static d128 rootnFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        switch (n)
        {
            case 1:
                return x;
            case 2:
                return d128_sqrt_rnd_ctxnull(x, rounding, ctxnull);
            case -1:
                return d128_divide_rnd_ctxnull(D128_ROOTN_ONE, x, rounding, ctxnull);
            default:
                break;
        }
        return roundUnroundedResult_ctxnull(multiPrecisionRootn128(unpackedFromD128(x), n), rounding, ctxnull);
    }
}

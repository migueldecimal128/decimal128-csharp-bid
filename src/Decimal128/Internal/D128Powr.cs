// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 powr(x, y) = x^y as exp(y log(x)): no negative x, and its own special
// cases (9.2.1); otherwise pow, correctly rounded in every rounding direction, an exact result
// with the preferred exponent floor(y Q(x)).
//
// Ported from decimal128-c (core/src/D128Powr.c): its domain excludes negative x, and its special
// cases are its own (9.2.1). For a finite x above zero and a finite nonzero y it is pow, whose
// value and preferred exponent floor(y Q(x)) it shares.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Powr
{
    private static readonly d128 D128_POWR_ONE = d128_fromInt64(1);

    private static d128 powrInvalid(context? ctxnull)
    {
        return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_POWER_OF_NEG_BASE_NON_INTEGER_EXPONENT,
                                                 D128_QNAN0);
    }

    // --- ladder ---

    internal static d128 d128_powr_tte(d128 x, d128 y)
    {
        return d128_powr_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_powr_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_powr_rnd_ctxnull(x, y, rnd, null);
    }
    internal static d128 d128_powr_ctx(d128 x, d128 y, context ctx)
    {
        return d128_powr_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    internal static d128 d128_powr_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_powr_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y))
        {
            x = d128_canonicalized(x);
            y = d128_canonicalized(y);
            if (d128_isFinite(x) && d128_isFinite(y))
            {
                return d128_powr_rnd_ctxnull(x, y, rounding, ctxnull);
            }
        }
        // powr(qNaN, y) and powr(x, qNaN) are qNaN; a signaling NaN signals invalid.
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool xZero = d128_isZero(x), xInf = d128_isInfinite(x);
        if (d128_signFlag(x) && !xZero)
        {
            return powrInvalid(ctxnull); // x < 0, -inf included
        }
        if (d128_isZero(y))
        {
            // powr(+-0, +-0) and powr(+inf, +-0) are invalid; powr(x, +-0) is 1 for finite x > 0.
            return (xZero || xInf) ? powrInvalid(ctxnull) : d128_fromInt64(1);
        }
        bool yNeg = d128_signFlag(y), yInf = d128_isInfinite(y);
        if (xZero)
        {
            if (yNeg)
            {
                // powr(+-0, -inf) is +inf; powr(+-0, y) for finite y < 0 is +inf, a pole: divideByZero.
                return yInf ? D128_POS_INFINITY : ctxSignalDivByZero_ctxnull(ctxnull, false);
            }
            // powr(+-0, y) is +0 for y > 0: exact, with the preferred exponent floor(y Q(x)) for a
            // finite y.
            if (yInf)
            {
                return d128_zero(false, 0);
            }
            long e = multiPrecisionPreferredPowerExponent(unpackedFromD128(y), d128_qExp(x));
            return d128_zero(false, (int)e); // within +-2^24 + 1; d128_zero clamps it to the range
        }
        if (xInf)
        {
            if (yInf && !yNeg)
            {
                return D128_POS_INFINITY;
            }
            return yNeg ? d128_zero(false, 0) : D128_POS_INFINITY;
        }
        // x is finite and above zero.
        if (yInf)
        {
            int cmp = cmpMagFnzFnz(x, D128_POWR_ONE);
            if (cmp == 0)
            {
                return powrInvalid(ctxnull); // powr(+1, +-inf)
            }
            return ((cmp < 0) == yNeg) ? D128_POS_INFINITY : d128_zero(false, 0);
        }
        return d128_pow_rnd_ctxnull(x, y, rounding, ctxnull);
    }
}

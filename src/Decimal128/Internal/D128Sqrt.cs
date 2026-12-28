// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 5.4.1 squareRoot. The dispatch handles the special classes;
// the finite non-zero magnitude is computed by sqrtMagnitudeFnz_ctxnull as an exact
// integer square root in the unsigned-integer domain, which yields a correctly-rounded
// result for every input. An exact (perfect-square) result is then reduced toward the
// GDAS ideal exponent floor(Q/2).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Sqrt;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U256DivMG;
using static Decimal128.Internal.D128StripTrailingZeros;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

internal static class D128Sqrt
{
    internal static d128 d128_sqrt_tte(d128 x)
    {
        return d128_sqrt_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }

    internal static d128 d128_sqrt_rnd(d128 x, Round rnd)
    {
        return d128_sqrt_rnd_ctxnull(x, rnd, null);
    }

    internal static d128 d128_sqrt_ctx(d128 x, context ctx)
    {
        return d128_sqrt_rnd_ctxnull(x, ctx.round, ctx);
    }

    internal static d128 d128_sqrt_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_sqrt_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_sqrt_rnd_ctxnull(x, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x))
            {
                // §6.3: squareRoot(±0) = ±0, sign preserved; qExp = floor(Q/2).
                return d128.d128_zero(d128.d128_signFlag(x), d128.d128_qExp(x) >> 1);
            }
            if (d128.d128_signFlag(x))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_SQUARE_ROOT_OF_NEG_FINITE_NON_ZERO, d128.D128_QNAN0);
            }
            return sqrtMagnitudeFnz_ctxnull(x, rounding, ctxnull);
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isInfinite(x));
        if (d128.d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_SQUARE_ROOT_OF_NEG_INFINITY, d128.D128_QNAN0);
        }
        return d128.D128_POS_INFINITY;
    }

    // Square root of a positive, finite, non-zero value, correctly rounded.
    //
    // The coefficient is scaled to a 75-76 digit integer `R` (parity chosen so
    // `(scaleUp - rQExp)` is even, keeping the exponent halving exact). Its exact
    // integer floor root `s = floor(sqrtR)` then has 38 digits -- 34 for the result
    // plus 4 guard digits -- and the exact remainder `rem = R - s^2` gives the
    // residue for the final round. `R`, `s^2` and the Newton intermediates all
    // stay below U256's 1.157*10^77 ceiling.
    private static d128 sqrtMagnitudeFnz_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        sqrtFloor f = sqrtFloorScaled(d128.d128_u128(x), d128.d128_qExp(x), d128.d128_digitLen(x));
        d128 result = finalize_256_ctxnull(false, f.resultQExp, f.s, f.residue, rounding, ctxnull);

        // GDAS ideal exponent floor(Q/2): reduce toward it ONLY for exact results
        // (a perfect square whose root fits in <=34 digits). Inexact results keep
        // full precision — their trailing zeros are significant.
        bool isExact = f.residue == Residue.RESIDUE_EXACT && isMultipleOfPow10_4(f.s);
        if (isExact)
        {
            int maxToStrip = (d128.d128_qExp(x) >> 1) - d128.d128_qExp(result);
            if (maxToStrip > 0)
            {
                return d128_stripTrailingZeros(result, maxToStrip);
            }
        }
        return result;
    }

    // True iff `s` is divisible by 10^4. Since `s` is always exactly 38 digits,
    // this holds exactly when its root reduces to <=34 significant digits.
    private static bool isMultipleOfPow10_4(U256 s)
    {
        ulong rem = 0;
        udiv128_pow10(rem, (ulong)s.dw3, 4, out rem);
        udiv128_pow10(rem, (ulong)s.dw2, 4, out rem);
        udiv128_pow10(rem, (ulong)s.dw1, 4, out rem);
        udiv128_pow10(rem, (ulong)s.dw0, 4, out rem);
        return rem == 0;
    }
}

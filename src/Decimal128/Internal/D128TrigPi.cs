// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 sinPi, cosPi and tanPi: sin, cos and tan of pi x, x in
// half-revolutions, correctly rounded in every rounding direction. The exact results are the zeros
// and poles of 9.2.1 and the values 1 and -1, with the preferred exponent 0 (9.2.2). Every other
// result is inexact: for a rational x, sin pi x is rational only at 0, +-1/2 and +-1 (Niven), and
// +-1/2 needs an x of the form n + 1/6, which is not a decimal; tan pi x likewise only at 0 and +-1.
//
// Ported from decimal128-c (core/src/D128TrigPi.c and core/include/D128TrigPi.h). x = c 10^-k is
// reduced exactly, in integers: its fraction of a revolution (2 half-revolutions; 1 for tanPi) is
// N / 10^k, which the symmetries fold to g in (0, 1/4], and the result is sin, cos, tan or cot of
// pi g. An integer x (k at most 0) and the folds that land on 0, 1/4 or 1/2 are the exact results;
// the rest go to the fixed-point kernels (FixedPointTrig.cs) or, when their error bound does not
// decide the rounding, to the base-2 float kernel (Base2FloatKernel.cs).
//
// In C#: C's unsigned __int128 is UInt128; C's TRIG_PI_ENTRIES macro is written out for each
// function. The entries canonicalize their operand first, as the others do.

using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.FixedPointTrig;
using static Decimal128.Internal.Base2FloatKernel;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128TrigPi
{

    private static d128 kernel(TrigPiFunction fn, bool neg, UInt128 n, int k, int a, Round rounding, context? ctxnull)
    {
        if ((fn == TrigPiFunction.TRIG_PI_FUNCTION_COS) && (digitLen_u128((ulong)n, (ulong)(n >> 64)) - k <= -18))
        {
            // cos pi g = 1 - (pi g)^2/2 + ..., g below 10^-18: less than a tenth of a unit below 1
            return fixedNudge(neg, UInt128.One, 0, false, rounding, ctxnull);
        }
        if (fixedPointTrigPi(out d128 r, fn, neg, n, k, a, rounding, ctxnull))
        {
            return r;
        }
        return base2FloatTrigPi(fn, neg, n, k, a, rounding, ctxnull);
    }

    private static d128 one(bool neg, context? ctxnull)
    {
        return D128LogBScaleB.d128_fromInt64QExp_ctxnull(neg ? -1 : 1, 0, ctxnull);
    }

    private static d128 trigPiImpl(TrigPiFunction fn, d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = trigPiImpl(fn, x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return trigPiImpl(fn, x, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        if (d128.d128_isInfinite(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_OUTSIDE_DOMAIN, d128.D128_QNAN0);
        }
        bool xneg = d128.d128_signFlag(x);
        UInt128 c = d128.d128_u128(x).Value;
        int k = -d128.d128_qExp(x);
        if ((c == UInt128.Zero) || (k <= 0)) // an integer: its multiples of 10 are even
        {
            bool isOdd = (k == 0) && (((ulong)c & 1) != 0);
            if (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS)
            {
                return one(isOdd, ctxnull);
            }
            return d128.d128_zero((fn == TrigPiFunction.TRIG_PI_FUNCTION_TAN) ? (xneg != isOdd) : xneg, 0); // 9.2.1
        }
        if (k > 34) // |x| below 1/10
        {
            return kernel(fn, (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS) ? false : xneg, c, k, 0, rounding, ctxnull);
        }
        // |x| = m + lo / 10^k, m odd or even
        UInt128 d = powerOfTen128(k), lo = fixedFractionOfTen(out bool odd, c, k);
        if (lo == UInt128.Zero)
        {
            if (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS)
            {
                return one(odd, ctxnull);
            }
            return d128.d128_zero((fn == TrigPiFunction.TRIG_PI_FUNCTION_TAN) ? (xneg != odd) : xneg, 0);
        }
        UInt128 lo2 = lo + lo;
        UInt128 lo4;
        if (fn == TrigPiFunction.TRIG_PI_FUNCTION_TAN)
        {
            if (lo2 == d)
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, xneg != odd); // 9.2.1
            }
            bool tneg = xneg;
            if (d < lo2) // tan pi (1 - f) = -tan pi f
            {
                lo = d - lo;
                lo2 = lo + lo;
                tneg = !tneg;
            }
            lo4 = lo2 + lo2;
            if (lo4 == d)
            {
                return one(tneg, ctxnull);
            }
            if (lo4 < d)
            {
                return kernel(TrigPiFunction.TRIG_PI_FUNCTION_TAN, tneg, lo, k, 0, rounding, ctxnull);
            }
            return kernel(TrigPiFunction.TRIG_PI_FUNCTION_COT, tneg, d - lo2, k, 1, rounding, ctxnull); // tan pi f = cot pi (1/2 - f)
        }
        // sin pi (m + f) = (-1)^m sin pi f, cos pi (m + f) = (-1)^m cos pi f
        bool neg = (fn == TrigPiFunction.TRIG_PI_FUNCTION_SIN) ? (xneg != odd) : odd;
        if (d < lo2) // sin pi (1 - f) = sin pi f, cos pi (1 - f) = -cos pi f
        {
            lo = d - lo;
            lo2 = lo + lo;
            if (fn == TrigPiFunction.TRIG_PI_FUNCTION_COS)
            {
                neg = !neg;
            }
        }
        if (!(lo2 < d)) // f = 1/2
        {
            return (fn == TrigPiFunction.TRIG_PI_FUNCTION_SIN) ? one(neg, ctxnull) : d128.d128_zero(false, 0);
        }
        lo4 = lo2 + lo2;
        bool near = !(d < lo4); // f at most 1/4: the kernel of the function itself
        TrigPiFunction kf = ((fn == TrigPiFunction.TRIG_PI_FUNCTION_SIN) == near) ? TrigPiFunction.TRIG_PI_FUNCTION_SIN
                            : TrigPiFunction.TRIG_PI_FUNCTION_COS;
        if (near)
        {
            return kernel(kf, neg, lo, k, 0, rounding, ctxnull);
        }
        return kernel(kf, neg, d - lo2, k, 1, rounding, ctxnull); // sin pi f = cos pi (1/2 - f)
    }

    // --- sinPi ---

    internal static d128 d128_sinPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_SIN, x, rounding, ctxnull);
    }
    internal static d128 d128_sinPi_tte(d128 x)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_SIN, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_sinPi_rnd(d128 x, Round rnd)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_SIN, x, rnd, null);
    }
    internal static d128 d128_sinPi_ctx(d128 x, context ctx)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_SIN, x, ctx.round, ctx);
    }

    // --- cosPi ---

    internal static d128 d128_cosPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_COS, x, rounding, ctxnull);
    }
    internal static d128 d128_cosPi_tte(d128 x)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_COS, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_cosPi_rnd(d128 x, Round rnd)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_COS, x, rnd, null);
    }
    internal static d128 d128_cosPi_ctx(d128 x, context ctx)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_COS, x, ctx.round, ctx);
    }

    // --- tanPi ---

    internal static d128 d128_tanPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_TAN, x, rounding, ctxnull);
    }
    internal static d128 d128_tanPi_tte(d128 x)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_TAN, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_tanPi_rnd(d128 x, Round rnd)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_TAN, x, rnd, null);
    }
    internal static d128 d128_tanPi_ctx(d128 x, context ctx)
    {
        return trigPiImpl(TrigPiFunction.TRIG_PI_FUNCTION_TAN, x, ctx.round, ctx);
    }
}

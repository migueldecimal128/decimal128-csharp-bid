// exp / exp10 over the 48-digit D48 domain: range reduction, then exp(r) = exp(r/8)^8
// via the [12/12] Pade kernel (D48ExpConstants) and three squarings; exp's reduction
// uses ln10 at 90 digits in U320. Then the rounding of the result into D128
// (finalizeScaled), with the tiny-argument rule behind the boundary test.
//
// In C#: imports only the D48 constants (CS-14).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48AddSub;
using static Decimal128.Internal.D48Div;
using static Decimal128.Internal.D48Fma;
using static Decimal128.Internal.D48RoundToIntegral;
using static Decimal128.Internal.D48Decide;
using static Decimal128.Internal.D48ExpConstants;
using static Decimal128.Internal.D128LogD48;

namespace Decimal128.Internal;

// A D48 value z scaled by 10^n: the exp / exp10 result before the final round.
internal readonly struct Scaled
{
    public readonly D48 z;
    public readonly int n;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Scaled(D48 z, int n)
    {
        this.z = z;
        this.n = n;
    }
}

internal static class D128ExpD48
{
    // exp(x) = z*10^n via range reduction + [12/12] Pade of r/8 + three squarings.
    // The caller has checked sciExp(x) < 6, so n = round(x/ln10) is small.
    public static Scaled expScaled_d48(d128 x)
    {
        D48 xd = d48_fromD128(x, d128.d128_signFlag(x));

        // Range reduction: n = round(x/ln10), r = x - n*ln10 (ln10 at 90 digits).
        D48 nDec = d48_roundToIntegralTiesToAway(d48_divide(xd, D48LogConstants.D48_LN10));
        int n = (int)d48_toLongOrMin(nDec);
        D48 r = xd;
        if (n != 0)
        {
            // n*ln10 < 10^96 for |n| <= 4.4e5; r = x - n*ln10 via the wide signed add.
            U320 nLn10 = mul_320_320x64(U320_LN10_WIDE_COEFF, Math.Abs((long)n));
            r = d48_addWide(d48_signFlag(xd), d48_qExp(xd), d48_u320(xd), n > 0, LN10_WIDE_QEXP, nLn10);
        }

        // exp(r) = exp(r/8)^8 -- three squarings.
        D48 rPrime = d48_divide(r, D48_EIGHT);
        D48 e = d48_padeEval(rPrime, padeExpPWeights, padeExpQWeights);
        e = d48_square(e);
        e = d48_square(e);
        e = d48_square(e);
        return new Scaled(e, n);
    }

    // 10^xd = z*10^n for a non-integer xd with |round(xd)| <= 6200.
    public static Scaled exp10Scaled_d48(D48 xd)
    {
        D48 nDec = d48_roundToIntegralTiesToAway(xd);
        int nLong = (int)d48_toLongOrMin(nDec);
        D48 r = d48_subtract(xd, nDec);
        D48 rPrime = d48_divide(r, D48_EIGHT);
        D48 z = d48_padeEval(rPrime, padeExp10PWeights, padeExp10QWeights);
        z = d48_square(z);
        z = d48_square(z);
        z = d48_square(z);
        return new Scaled(z, nLong);
    }

    // ----- Rounding into D128 -----

    // Error bound of the D48 exp / exp10 kernels in units of the last digit: the
    // measured maximum on transc_truth.txt is 42 (D48BoundsTests); x250 slack.
    public static readonly U320 E_EXP_D48 = new U320(10_000L);

    // +/-exp(z)^8 scaled by 10^n, rounded once into decimal128; a non-special exp /
    // exp10 / pow / large-n pown result is irrational, hence Inexact. `sign` is the
    // result's sign: false except for pown of a negative base to an odd large n
    // (PownLargeNWorkOrder.md LN-5).
    public static d128 finalizeScaled(bool sign, D48 e, int n, Round rounding, context? ctxnull)
    {
        d128 result = finalize_256_ctxnull(sign, d48_qExp(e) + n, new U256(e.coeffDw0, e.coeffDw1, e.coeffDw2, 0L),
                                           Residue.EXACT, rounding, ctxnull);
        return d48_forceInexact(result, ctxnull);
    }

    public static bool ambiguousScaled(Scaled s, U320 e)
    {
        return d48_ambiguous(d48_u320(s.z), d48_qExp(s.z) + s.n, e);
    }

    // +/-10^xd when it needs no kernel: an exact integer power, or certain overflow /
    // underflow. nil otherwise. `sign` as for finalizeScaled.
    public static d128? exp10Trivial(bool sign, D48 xd, Round rounding, context? ctxnull)
    {
        long l = d48_toLongOrMin(xd);
        if (l != long.MinValue)
        {
            if (l > 6144) { return finalizeOverflow_ctxnull(sign, rounding, ctxnull); }
            if (l < -6176) { return finalizeUnderflowFullySwamped(sign, rounding, ctxnull); }
            return finalize_128_ctxnull(sign, (int)l, U128Arith.fromLoHi_128_64x64(1L, 0L), Residue.EXACT, rounding, ctxnull);
        }
        long nLong = d48_toLongOrMin(d48_roundToIntegralTiesToAway(xd));
        if (nLong == long.MinValue)
        {
            return d48_signFlag(xd) ? finalizeUnderflowFullySwamped(sign, rounding, ctxnull)
                                    : finalizeOverflow_ctxnull(sign, rounding, ctxnull);
        }
        if (nLong > 6200) { return finalizeOverflow_ctxnull(sign, rounding, ctxnull); }
        if (nLong < -6200) { return finalizeUnderflowFullySwamped(sign, rounding, ctxnull); }
        return null;
    }

    // exp(x) for a finite non-zero x. Results within 10^4 units of a rounding boundary
    // go to the tiny-argument rule; one it doesn't decide is rounded as is (the
    // documented 1-ulp gap, CrossPlatformArchitecture.md).
    public static d128 expImplFNZ_d48(d128 x, Round rounding, context? ctxnull)
    {
        // |x| >= 10^6: exp certainly overflows (x > 0) or underflows to 0 (x < 0).
        if (d128.d128_sciExp(x) >= 6)
        {
            return d128.d128_signFlag(x) ? finalizeUnderflowFullySwamped(false, rounding, ctxnull)
                                         : finalizeOverflow_ctxnull(false, rounding, ctxnull);
        }
        Scaled s = expScaled_d48(x);
        if (ambiguousScaled(s, E_EXP_D48) && (d128.d128_sciExp(x) < TINY_SCI_EXP))
        {
            return d48_forceInexact(d48_onePlusTiny(!d128.d128_signFlag(x), rounding, ctxnull), ctxnull);
        }
        return finalizeScaled(false, s.z, s.n, rounding, ctxnull);
    }

    // 10^xd for a D48 argument, rounded once (the exp10 entry; also tests).
    public static d128 d128_exp10_from_d48(D48 xd, Round rounding, context? ctxnull)
    {
        d128? t = exp10Trivial(false, xd, rounding, ctxnull);
        if (t.HasValue)
        {
            return t.Value;
        }
        Scaled s = exp10Scaled_d48(xd);
        return finalizeScaled(false, s.z, s.n, rounding, ctxnull);
    }

    // exp10(x) for a finite non-zero x; the tiny rule as for exp, on u = x*ln10.
    public static d128 exp10ImplFNZ_d48(d128 x, Round rounding, context? ctxnull)
    {
        D48 xd = d48_fromD128(x, d128.d128_signFlag(x));
        d128? t = exp10Trivial(false, xd, rounding, ctxnull);
        if (t.HasValue)
        {
            return t.Value;
        }
        Scaled s = exp10Scaled_d48(xd);
        if (ambiguousScaled(s, E_EXP_D48) && (d128.d128_sciExp(x) < TINY_SCI_EXP - 1))
        {
            return d48_forceInexact(d48_onePlusTiny(!d128.d128_signFlag(x), rounding, ctxnull), ctxnull);
        }
        return finalizeScaled(false, s.z, s.n, rounding, ctxnull);
    }
}

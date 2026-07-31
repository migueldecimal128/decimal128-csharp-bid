// IEEE 754-2019 §9.2 pown(x, n): x raised to a signed integer power. Left-to-right
// binary exponentiation in the 38-digit D38 domain (4 guard digits over decimal128,
// single final round), with exact fast paths for n in {0,1,2} and |x| in {1,10} and
// the special classes. Transliterated from the Swift Core D128Pown.swift.

using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.D128ArithMul;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.D38;

namespace Decimal128.Internal;

internal static class D128Pown
{
    private static readonly d128 D128_ONE = d128_fromInt64(1);
    private static readonly d128 D128_TEN = d128_fromInt64(10);

    private const int POWN_QEXP_OVER = 6200;
    private const int POWN_QEXP_UNDER = -6250;

    // --- ladder ---
    public static d128 d128_pown_tte(d128 x, int n) => d128_pown_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_pown_rnd(d128 x, int n, Round rnd) => d128_pown_rnd_ctxnull(x, n, rnd, null);
    public static d128 d128_pown_ctx(d128 x, int n, context ctx) => d128_pown_rnd_ctxnull(x, n, ctx.round, ctx);

    public static d128 d128_pown_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128_isFIN(x))
        {
            if (d128_isZER(x))
            {
                return pownZER(x, n, ctxnull);
            }
            return pownFNZ(x, n, rounding, ctxnull);
        }
        if (d128_isNAN(x))
        {
            // pown(x, 0) is 1 unless x is a signaling NaN.
            if (n == 0 && d128_isQNAN(x))
            {
                return d128_fromInt64(1);
            }
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128_isINF(x));
        return pownINF(x, n);
    }

    // --- special classes ---
    private static d128 pownINF(d128 x, int n)
    {
        bool resultSign = d128_signFlag(x) && (n & 1) != 0;
        if (n > 0) { return d128_infinity(resultSign); }
        if (n < 0) { return d128_zero(resultSign, 0); }
        return d128_fromInt64(1);
    }

    private static d128 pownZER(d128 x, int n, context? ctxnull)
    {
        bool resultSign = d128_signFlag(x) && (n & 1) != 0;
        if (n > 0)
        {
            int pClamp = System.Math.Min(n, 9999);
            return d128_zero(resultSign, d128_qExp(x) * pClamp);
        }
        if (n < 0)
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
        }
        return d128_fromInt64(1);
    }

    // --- finite non-zero magnitude ---
    private static d128 pownFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (n == 0) { return d128_fromInt64(1); }
        if (n == 1) { return x; }
        if (n == 2) { return d128_square_rnd_ctxnull(x, rounding, ctxnull); }

        bool negative = d128_signFlag(x) && (n & 1) != 0;

        // |x| == 1: result is ±1 carrying the preferred exponent n*Q(x), clamped to [-33, 0].
        if (cmpMagFnzFnz(x, D128_ONE) == 0)
        {
            int resultQExp = (int)System.Math.Max(System.Math.Min((long)n * (long)d128_qExp(x), 0L), -33L);
            return d128_oneWithQExp(negative, resultQExp);
        }

        // |x| == 10: an exact power of ten, carrying the preferred cohort exponent.
        if (cmpMagFnzFnz(x, D128_TEN) == 0)
        {
            if (n > 6144) { return finalizeOverflow_ctxnull(negative, rounding, ctxnull); }
            if (n < -6176) { return finalizeUnderflowFullySwamped(negative, rounding, ctxnull); }
            long preferredQExpLong = (long)n * (long)d128_qExp(x);
            long minPreferredQExp = System.Math.Min(System.Math.Max((long)n - 33, -32L), 0L);
            int preferredQExp = (int)System.Math.Max(preferredQExpLong, minPreferredQExp);
            return tenPowN(negative, n, preferredQExp, rounding, ctxnull);
        }

        // Negative power: raise to |n| then reciprocate (order chosen to avoid a
        // spurious subnormal underflow on the intermediate).
        if (n < 0)
        {
            int absPow = -n;
            long estimatedResultExp = (long)d128_sciExp(x) * (long)absPow;
            if (estimatedResultExp < 6100)
            {
                d128 raised = pownFNZ(x, absPow, rounding, ctxnull);
                return d128_divide_rnd_ctxnull(D128_ONE, raised, rounding, ctxnull);
            }
            d128 reciprocal = d128_divide_rnd_ctxnull(D128_ONE, x, rounding, ctxnull);
            return pownFNZ(reciprocal, absPow, rounding, ctxnull);
        }

        return pownFNZ_powGE3(x, n, rounding, ctxnull);
    }

    private static d128 pownFNZ_powGE3(d128 x, int n, Round rounding, context? ctxnull)
    {
        verify("", n >= 3);
        bool resultSign = d128_signFlag(x) && (n & 1) != 0;
        // Left-to-right binary exponentiation in the 38-digit D38 domain (4 guard
        // digits over decimal128), lowered with a single final round.
        D38 m = new D38(d128_signFlag(x), d128_qExp(x), d128_coeffLo64(x), d128_hi49(x));
        D38 z = m;
        long bit = 1L << (62 - System.Numerics.BitOperations.LeadingZeroCount((ulong)(long)n));
        while (bit != 0)
        {
            z = d38_square(z);
            if (((long)n & bit) != 0)
            {
                z = d38_multiply(z, m);
            }
            if (d38_qExp(z) > POWN_QEXP_OVER) { return finalizeOverflow_ctxnull(resultSign, rounding, ctxnull); }
            if (d38_qExp(z) < POWN_QEXP_UNDER) { return finalizeUnderflowFullySwamped(resultSign, rounding, ctxnull); }
            bit >>= 1;
        }
        return finalize_128_ctxnull(d38_signFlag(z), d38_qExp(z), d38_u128(z), Residue.EXACT, rounding, ctxnull);
    }

    // --- exact builders ---

    /// ±1 carrying quantum exponent `qExp` (in [-33, 0]); coefficient is 10^(-qExp).
    private static d128 d128_oneWithQExp(bool sign, int qExp)
    {
        int p = -qExp;
        U128 coeff = U128.fromLoHi_128_64x64(pow10_128_dw0(p), pow10_128_dw1(p));
        return d128.decimalFNZ_64x64(sign, qExp, coeff.dw0, coeff.dw1);
    }

    /// ±10^n with the preferred cohort exponent `preferredQExp`.
    private static d128 tenPowN(bool sign, int n, int preferredQExp, Round rounding, context? ctxnull)
    {
        int coeffExp = n - preferredQExp;
        if (coeffExp <= 0 || coeffExp > 33)
        {
            return finalize_128_ctxnull(sign, n, U128.fromLoHi_128_64x64(1, 0), Residue.EXACT, rounding, ctxnull);
        }
        U128 coeff = U128.fromLoHi_128_64x64(pow10_128_dw0(coeffExp), pow10_128_dw1(coeffExp));
        return finalize_128_ctxnull(sign, preferredQExp, coeff, Residue.EXACT, rounding, ctxnull);
    }
}

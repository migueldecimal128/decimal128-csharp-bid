// IEEE 754-2019 §9.2 rootn(x, n) = x^(1/n) for integer n != 0. When |n| is a
// power of two, take sqrt repeatedly (then reciprocal for n < 0); otherwise
// |x|^(1/n) via pow, restoring the sign for odd n. (Intermediate sqrt steps are
// done at the public correctly-rounded d128_sqrt.) Transliterated from the Swift
// Core D128Rootn.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128Sqrt;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.Finalize;

namespace Decimal128.Internal;

internal static class D128Rootn
{
    private static readonly d128 D128_ROOTN_ONE = d128.d128_fromInt64(1);

    // --- ladder ---
    public static d128 d128_rootn_tte(d128 x, int n) => d128_rootn_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_rootn_rnd(d128 x, int n, Round rnd) => d128_rootn_rnd_ctxnull(x, n, rnd, null);
    public static d128 d128_rootn_ctx(d128 x, int n, context ctx) => d128_rootn_rnd_ctxnull(x, n, ctx.round, ctx);

    public static d128 d128_rootn_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (n == 0)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS);
        }
        bool xSign = d128.d128_signFlag(x);
        bool nIsOdd = (n & 1) != 0;

        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x))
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
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS);   // even root of a negative
            }
            return rootnFNZ(x, n, rounding, ctxnull);
        }
        if (d128.d128_isNAN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isINF(x));
        // x = ±inf.
        if (xSign && nIsOdd)
        {
            return (n < 0) ? d128.d128_zero(true, 0) : d128.D128_NEG_INFINITY;    // -inf, odd n
        }
        if (xSign)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS);   // -inf, even n
        }
        return (n < 0) ? d128.d128_zero(false, 0) : d128.D128_POS_INFINITY;        // +inf
    }

    private static d128 rootnFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        // |n| as an unsigned magnitude (handles n == int.MinValue without overflow).
        ulong nAbs = (n < 0) ? (0UL - (ulong)(long)n) : (ulong)(long)n;

        if (System.Numerics.BitOperations.PopCount(nAbs) == 1)
        {
            // |n| is a power of two: x^(1/n) = sqrt applied `shifts` times. Intermediate
            // roots are quiet/ties-to-even; the last honors the caller's rounding+flags.
            int shifts = System.Numerics.BitOperations.TrailingZeroCount(nAbs);
            d128 z = x;
            int i = 0;
            while (i < shifts)
            {
                z = (i == shifts - 1) ? d128_sqrt_rnd_ctxnull(z, rounding, ctxnull) : d128_sqrt_tte(z);
                i += 1;
            }
            if (n < 0)
            {
                z = d128_divide_rnd_ctxnull(D128_ROOTN_ONE, z, rounding, ctxnull);
            }
            return z;
        }

        // General case: |x|^(1/n), with the sign restored for odd n.
        d128 absX = d128.d128_abs(x);
        d128 nReciprocal = d128_divide_tte(D128_ROOTN_ONE, d128.d128_fromInt64(n));
        d128 z2 = d128_pow_rnd_ctxnull(absX, nReciprocal, forMagnitude(rounding, d128.d128_signFlag(x)), ctxnull);
        return d128.d128_signFlag(x) ? d128.d128_negate(z2) : z2;
    }
}

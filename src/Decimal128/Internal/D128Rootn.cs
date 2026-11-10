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
            return D48Switch.USE_D48 ? rootnFNZ(x, n, rounding, ctxnull) : d38_rootnFNZ(x, n, rounding, ctxnull);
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
            // |n| is a power of two: x^(1/n) = sqrt applied `shifts` times. When that
            // would round more than once (two or more sqrt steps, or a sqrt followed by
            // 1/z), run the whole chain in D48 and round once. n = 2 and n = +-1 stay
            // single D128 operations (below). Intermediate roots there are quiet /
            // ties-to-even; the last honors the caller's rounding + flags.
            int shifts = System.Numerics.BitOperations.TrailingZeroCount(nAbs);
            int steps = shifts + ((n < 0) ? 1 : 0);
            if (steps >= 2)
            {
                return rootnChain_d48(x, shifts, n < 0, rounding, ctxnull);
            }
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

    // --- D48 chain for power-of-two n (Swift D128Rootn.swift) ---

    // x^(+-1/2^shifts) for x > 0 over D48, rounded once. The boundary test gates the
    // exactness check (rootnExact); a result it doesn't decide is rounded as is, and is
    // inexact. Error bound: each sqrt halves the error so far and adds 1/2 ulp (< 1 ulp
    // in total), 1/z adds 1/2: under 1.5 units; 40 leaves wide slack.
    private static d128 rootnChain_d48(d128 x, int shifts, bool invert, Round rounding, context? ctxnull)
    {
        D48 z = D128LogD48.d48_fromD128(x, false);
        for (int j = 0; j < shifts; j++) { z = D48Sqrt.d48_sqrt(z); }
        if (invert) { z = D48Div.d48_divide(D48.d48_fromInt32(1), z); }
        if (D48Decide.d48_ambiguous(D48.d48_u320(z), D48.d48_qExp(z), new U320(40L)))
        {
            // Near a boundary. An exact root lands on a 34-digit point: check it exactly.
            d128 candidate = D48Decide.finalizeD48_ctxnull(z, Round.ROUND_TIES_TO_EVEN, null);
            d128? exact = rootnExact(x, shifts, invert, candidate, rounding, ctxnull);
            if (exact.HasValue)
            {
                return exact.Value;
            }
        }
        return D48Decide.d48_forceInexact(D48Decide.finalizeD48_ctxnull(z, rounding, ctxnull), ctxnull);
    }

    // (c, q) with c free of trailing zeros: the same value c*10^q.
    private static (System.UInt128 c, int q) stripTens(System.UInt128 cIn, int qIn)
    {
        System.UInt128 c = cIn;
        int q = qIn;
        while ((c != 0) && (c % 10 == 0))
        {
            c /= 10;
            q += 1;
        }
        return (c, q);
    }

    // c = 2^a * 5^b exactly, or null.
    private static (int a, int b)? twoFive(System.UInt128 cIn)
    {
        int a = (int)System.UInt128.TrailingZeroCount(cIn);
        System.UInt128 c = cIn >> a;
        int b = 0;
        while (c % 5 == 0) { c /= 5; b += 1; }
        return (c == 1) ? (a, b) : null;
    }

    // If y = candidate is exactly x^(+-1/2^shifts), return it at the exponent closest to
    // the preferred one the D128 chain would give (sqrt: floor(Q/2) per step; 1/z:
    // -Q(z)). Exact test in integers: y^(2^s) == x, or y^(2^s)*x == 1.
    //
    // y^(2^s) == x needs the power to equal x's coefficient (< 2^113), so it is computed
    // in 128 bits and abandoned on overflow; y^(2^s)*x = 10^k needs both stripped
    // coefficients to be 2^a*5^b, which reduces it to exponent arithmetic. shifts is up
    // to 31 (n = int.MinValue), so q*2^shifts and a*2^shifts are long (CS-9).
    private static d128? rootnExact(d128 x, int shifts, bool invert, d128 candidate, Round rounding, context? ctxnull)
    {
        if (!d128.d128_isFNZ(candidate)) { return null; }
        var ys = stripTens(d128.d128_u128(candidate).Value, d128.d128_qExp(candidate));
        var xs = stripTens(d128.d128_u128(x).Value, d128.d128_qExp(x));
        long qPow = (long)ys.q << shifts;
        if (!invert)
        {
            System.UInt128 p = ys.c;
            for (int j = 0; j < shifts; j++)
            {
                U256 t = U256Mul.mul_256_128x128((long)(ulong)p, (long)(ulong)(p >> 64), (long)(ulong)p, (long)(ulong)(p >> 64));
                if ((t.dw2 | t.dw3) != 0L) { return null; }   // overflow
                p = t.lo;
            }
            if ((p != xs.c) || (qPow != xs.q)) { return null; }
        }
        else
        {
            // y^(2^s) * x = P*c_x * 10^(qPow + q_x) must equal 1.
            long k = -(qPow + xs.q);
            if ((k < 0) || (k > 231)) { return null; }
            var fy = twoFive(ys.c);
            var fx = twoFive(xs.c);
            if (!fy.HasValue || !fx.HasValue) { return null; }
            if ((((long)fy.Value.a << shifts) + fx.Value.a != k) || (((long)fy.Value.b << shifts) + fx.Value.b != k))
            {
                return null;
            }
        }
        int preferred = d128.d128_qExp(x);
        for (int j = 0; j < shifts; j++)
        {
            preferred >>= 1;   // floor(Q/2) (arithmetic shift)
        }
        if (invert) { preferred = -preferred; }
        return D48Decide.d48_exactWithPreferred(false, new U128(ys.c), ys.q, preferred, rounding, ctxnull);
    }

    // --- D38 (deleted at the switch, Phase 4) ---

    private static d128 d38_rootnFNZ(d128 x, int n, Round rounding, context? ctxnull)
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

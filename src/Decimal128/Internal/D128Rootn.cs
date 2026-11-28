// IEEE 754-2019 Section 9.2 rootn(x, n) = x^(1/n) for integer n != 0. When |n| is a
// power of two, take sqrt repeatedly (then the reciprocal for n < 0): in D48 with one
// final round when that is two or more steps, as single D128 operations for n = 2 and
// n = +-1. Otherwise 10^(log10|x| / n) in D48, rounded once with the result's sign
// (rootnGeneral_d48). Correctly rounded except in the documented 1-ulp gap near 1 in
// directed modes (CrossPlatformArchitecture.md Section 12, "Transcendental Accuracy").

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128Sqrt;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Rootn
{
    private static readonly d128 D128_ROOTN_ONE = d128.d128_fromInt64(1);

    // --- ladder ---

    public static d128 d128_rootn_tte(d128 x, int n)
    {
        return d128_rootn_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_rootn_rnd(d128 x, int n, Round rnd)
    {
        return d128_rootn_rnd_ctxnull(x, n, rnd, null);
    }
    public static d128 d128_rootn_ctx(d128 x, int n, context ctx)
    {
        return d128_rootn_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 rootn(x, n) = x^(1/n) for integer n != 0.
    // Correctly rounded, except within the documented 1-ulp gap
    // (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_rootn_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_rootn_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (n == 0)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);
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
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);   // even root of a negative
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
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_ROOTN_BAD_ARGS, d128.D128_QNAN0);   // -inf, even n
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

        return rootnGeneral_d48(x, n, rounding, ctxnull);
    }

    // --- D48 route for general n (RootnGeneralNWorkOrder.md) ---

    // x^(1/n) for |n| >= 3 not a power of two (x < 0 only for odd n): 10^u with
    // u = log10|x| / n in D48 -- n is exact and 1/n is never formed, so no rounded exponent
    // gets magnified by |ln(result)| -- rounded once with the result's sign. |u| <= 2,059,
    // so 10^u never over- or underflows and keeps about 8 guard digits (pow's bound). An
    // integer u, or a result too close to a rounding boundary, goes to the exact rule; then
    // the tiny rule; anything left is rounded as is: the documented 1-ulp gap near 1.
    private static d128 rootnGeneral_d48(d128 x, int n, Round rounding, context? ctxnull)
    {
        bool sign = d128.d128_signFlag(x);
        D48 u = D48Div.d48_divide(D128LogD48.d48_logMagnitude(D128LogD48.d48_fromD128(x, false), true), D48.d48_fromInt32(n));
        long l = D48RoundToIntegral.d48_toLongOrMin(u);
        if (l != long.MinValue)
        {
            // 10^u is a power of ten (rootn(1000, 3) = 10): exact iff (10^u)^n == |x|.
            d128? exact = rootnExactGeneral(x, n, 1, l, rounding, ctxnull);
            if (exact.HasValue)
            {
                return exact.Value;
            }
            d128 r = finalize_128_ctxnull(sign, (int)l, U128Arith.fromLoHi_128_64x64(1L, 0L), Residue.EXACT, rounding, ctxnull);
            return D48Decide.d48_forceInexact(r, ctxnull);
        }
        Scaled s = D128ExpD48.exp10Scaled_d48(u);
        U320 uMag = U320Mul.mulPow10_320(new U320(1000L), System.Math.Max(0, D48.d48_sciExp(u) + 1));
        if (D128ExpD48.ambiguousScaled(s, U320.add_320_320x320(D128ExpD48.E_EXP_D48, uMag)))
        {
            // An exact root lands on a 34-digit point: test the ties-to-even candidate.
            d128 candidate = finalize_256_ctxnull(false, D48.d48_qExp(s.z) + s.n, new U256(s.z.coeffDw0, s.z.coeffDw1, s.z.coeffDw2, 0L),
                                                  Residue.EXACT, Round.ROUND_TIES_TO_EVEN, null);
            if (d128.d128_isFNZ(candidate))
            {
                d128? r = rootnExactGeneral(x, n, d128.d128_u128(candidate).Value, d128.d128_qExp(candidate), rounding, ctxnull);
                if (r.HasValue)
                {
                    return r.Value;
                }
            }
            if (D48.d48_sciExp(u) < D48Decide.TINY_SCI_EXP - 1)
            {
                // 10^u = 1 +- tiny, decided by u's sign; the magnitude rounds in the mode
                // that gives the signed result the caller's rounding.
                d128 r = D48Decide.d48_onePlusTiny(!D48.d48_signFlag(u), forMagnitude(rounding, sign), ctxnull);
                return D48Decide.d48_forceInexact(sign ? D128NonComputational.d128_negate(r) : r, ctxnull);
            }
        }
        return D128ExpD48.finalizeScaled(sign, s.z, s.n, rounding, ctxnull);
    }

    // If y = cy*10^qy is exactly |x|^(1/n), return +/-y at the exponent nearest the
    // preferred floor(Q(x)/n) (RootnGeneralNWorkOrder.md RN-3); nil otherwise. Integers
    // only, with x and y stripped of trailing zeros: n > 0 needs qx = n*qy and
    // cy^n = cx (cx < 10^34, so the power is abandoned once it passes cx); n < 0
    // needs cx*cy^|n| = 10^k with k = n*qy - qx, so both coefficients are 2^a*5^b
    // and it reduces to exponent arithmetic.
    private static d128? rootnExactGeneral(d128 x, int n, System.UInt128 cy, long qy, Round rounding, context? ctxnull)
    {
        var ys = stripTens(cy, (int)qy);
        var xs = stripTens(d128.d128_u128(x).Value, d128.d128_qExp(x));
        long nqy = (long)n * ys.q;   // |n| < 2^31, |qy| < 2^14: no overflow
        if (n > 0)
        {
            if (nqy != xs.q) { return null; }
            System.UInt128 p = 1;
            if (ys.c != 1)
            {
                int j = 0;
                while (p < xs.c)   // cy >= 2: at most 113 rounds
                {
                    U256 t = U256Mul.mul_256_128x128((long)(ulong)p, (long)(ulong)(p >> 64), (long)(ulong)ys.c, (long)(ulong)(ys.c >> 64));
                    if ((t.dw2 | t.dw3) != 0L) { return null; }   // overflow
                    p = t.lo;
                    j += 1;
                }
                if (j != n) { return null; }
            }
            if (p != xs.c) { return null; }
        }
        else
        {
            long k = nqy - xs.q;
            var fy = twoFive(ys.c);
            var fx = twoFive(xs.c);
            if (!fy.HasValue || !fx.HasValue) { return null; }
            // cx*cy^m = 2^(fx.a + m*fy.a) * 5^(fx.b + m*fy.b); both exponents must be k.
            long m = Math.Abs((long)n);
            long a = fx.Value.a;
            long b = fx.Value.b;
            if (ys.c != 1)
            {
                if (m > 400) { return null; }   // cy >= 2: cy^m would dwarf any 10^k in range
                a += m * fy.Value.a;
                b += m * fy.Value.b;
            }
            if ((a != k) || (b != k)) { return null; }
        }
        int q = d128.d128_qExp(x);
        int preferred = q / n;
        if (((q % n) != 0) && ((q < 0) != (n < 0))) { preferred -= 1; }   // floor(Q(x)/n)
        return D48Decide.d48_exactWithPreferred(d128.d128_signFlag(x), new U128(ys.c), ys.q, preferred, rounding, ctxnull);
    }

    // --- D48 chain for power-of-two n (Swift D128Rootn.swift) ---

    // x^(+/-1/2^shifts) for x > 0 over D48, rounded once. The boundary test gates the
    // exactness check (rootnExact); a result it doesn't decide is rounded as is, and
    // is inexact. Error bound: each sqrt halves the error so far and adds 1/2 ulp (< 1
    // ulp in total), 1/z adds 1/2: under 1.5 units; 40 leaves wide slack.
    private static d128 rootnChain_d48(d128 x, int shifts, bool invert, Round rounding, context? ctxnull)
    {
        D48 z = D128LogD48.d48_fromD128(x, false);
        int j = 0;
        while (j < shifts) { z = D48Sqrt.d48_sqrt(z); j += 1; }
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

    // If y = candidate is exactly x^(+/-1/2^shifts), return it at the exponent
    // closest to the preferred one the D128 chain would give (sqrt: floor(Q/2) per step;
    // 1/z: -Q(z)). Exact test in integers: y^(2^s) == x, or y^(2^s)*x == 1.
    //
    // y^(2^s) == x needs the power to equal x's coefficient (< 2^113), so it is
    // computed in U128 and abandoned on overflow; y^(2^s)*x = 10^k needs both
    // stripped coefficients to be 2^a*5^b, which reduces it to exponent arithmetic.
    private static d128? rootnExact(d128 x, int shifts, bool invert, d128 candidate, Round rounding, context? ctxnull)
    {
        int j;
        if (!d128.d128_isFNZ(candidate)) { return null; }
        var ys = stripTens(d128.d128_u128(candidate).Value, d128.d128_qExp(candidate));
        var xs = stripTens(d128.d128_u128(x).Value, d128.d128_qExp(x));
        // ys.q * 2^shifts, shifts <= 63 (|n| <= 2^63). An exact root has |ys.q * 2^shifts|
        // within a few thousand, so a product that doesn't fit long is not exact: `<<` would
        // drop its high bits silently, hence the round-trip check.
        long qPow = (long)ys.q << shifts;
        if ((qPow >> shifts) != ys.q) { return null; }
        if (!invert)
        {
            System.UInt128 p = ys.c;
            j = 0;
            while (j < shifts)
            {
                U256 t = U256Mul.mul_256_128x128((long)(ulong)p, (long)(ulong)(p >> 64), (long)(ulong)p, (long)(ulong)(p >> 64));
                if ((t.dw2 | t.dw3) != 0L) { return null; }   // overflow
                p = t.lo;
                j += 1;
            }
            if ((p != xs.c) || (qPow != xs.q)) { return null; }
        }
        else
        {
            // y^(2^s) * x = P*c_x * 10^(qPow + q_x) must equal 1.
            long qSum = qPow + xs.q;
            bool qSumOverflow = ((qPow ^ qSum) & (xs.q ^ qSum)) < 0;   // addingReportingOverflow
            if (qSumOverflow) { return null; }
            long k = 0 - qSum;
            bool kOverflow = (qSum & k) < 0;                            // 0 - long.MinValue
            if (kOverflow) { return null; }
            if ((k < 0) || (k > 231)) { return null; }
            var fy = twoFive(ys.c);
            var fx = twoFive(xs.c);
            if (!fy.HasValue || !fx.HasValue) { return null; }
            // fy.a, fy.b <= 113 (cy < 2^113): past k <= 231 once shifted, unless they are 0.
            long ya = (long)fy.Value.a << shifts;
            long yb = (long)fy.Value.b << shifts;
            if (((ya >> shifts) != fy.Value.a) || ((yb >> shifts) != fy.Value.b)) { return null; }
            long a = ya + fx.Value.a;
            long b = yb + fx.Value.b;
            bool aOverflow = ((ya ^ a) & ((long)fx.Value.a ^ a)) < 0;
            bool bOverflow = ((yb ^ b) & ((long)fx.Value.b ^ b)) < 0;
            if (aOverflow || bOverflow || (a != k) || (b != k)) { return null; }
        }
        int preferred = d128.d128_qExp(x);
        j = 0;
        while (j < shifts)
        {
            preferred >>= 1;   // floor(Q/2) (arithmetic shift)
            j += 1;
        }
        if (invert) { preferred = -preferred; }
        return D48Decide.d48_exactWithPreferred(false, new U128(ys.c), ys.q, preferred, rounding, ctxnull);
    }
}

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
            return D48Switch.USE_D48 ? pownFNZ(x, n, rounding, ctxnull) : d38_pownFNZ(x, n, rounding, ctxnull);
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

    // --- finite non-zero magnitude over D48 (Swift D128Pown.swift) ---
    //
    // n stays int (CS-9); |n| is a long (-(long)n), never -n on an int, and every
    // product with n or |n| is long.

    private static d128 pownFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (n == 0) { return d128_fromInt64(1); }
        if (n == 1) { return x; }
        if (n == 2) { return d128_square_rnd_ctxnull(x, rounding, ctxnull); }

        bool negative = d128_signFlag(x) && (n & 1) != 0;

        // |x| == 1: result is +-1 carrying the preferred exponent n*Q(x), clamped to [-33, 0].
        if (cmpMagFnzFnz(x, D128_ONE) == 0)
        {
            int resultQExp = (int)System.Math.Max(System.Math.Min((long)n * (long)d128.d128_qExp(x), 0L), -33L);
            return d128_oneWithQExp(negative, resultQExp);
        }

        // |x| == 10: an exact power of ten, carrying the preferred cohort exponent.
        if (cmpMagFnzFnz(x, D128_TEN) == 0)
        {
            if (n > 6144) { return finalizeOverflow_ctxnull(negative, rounding, ctxnull); }
            if (n < -6176) { return finalizeUnderflowFullySwamped(negative, rounding, ctxnull); }
            long preferredQExpLong = (long)n * (long)d128.d128_qExp(x);
            long minPreferredQExp = System.Math.Min(System.Math.Max((long)n - 33L, -32L), 0L);
            int preferredQExp = (int)System.Math.Max(preferredQExpLong, minPreferredQExp);
            return tenPowN(negative, n, preferredQExp, rounding, ctxnull);
        }

        // n <= -2: |x|^|n| and the reciprocal in D48, rounded once (pownFNZ_negative_d48).
        // n = -1 is a single correctly rounded divide, so it keeps the D128 path below.
        if (n < -1)
        {
            return pownFNZ_negative_d48(x, n, rounding, ctxnull);
        }
        // n = -1: raise to |n| then reciprocate. Choosing raise-first vs
        // reciprocate-first by the estimated result exponent avoids a spurious
        // subnormal underflow on the intermediate.
        if (n < 0)
        {
            int absPow = -n;   // n == -1 here
            long estimatedResultExp = (long)d128.d128_sciExp(x) * (long)absPow;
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

    // Quantum-exponent guard band on the running D48 ladder value (Swift): a D48
    // coefficient is at most 48 digits, so a value with qExp > OVER has magnitude
    // >= 10^6200 and one with qExp < UNDER has magnitude < 10^-6203 -- both
    // unrepresentable in every decimal128 cohort. The ladder magnitude is monotonic, so
    // the first band crossing is terminal. (The D38 ladder uses the same two values,
    // POWN_QEXP_OVER / POWN_QEXP_UNDER.)

    private static d128 pownFNZ_powGE3(d128 x, int n, Round rounding, context? ctxnull)
    {
        verify("", n >= 3);
        bool resultSign = d128.d128_signFlag(x) && (n & 1) != 0;
        // Left-to-right binary exponentiation in the 48-digit D48 domain, rounded once
        // into the result (the round-once discipline of pow).
        D48 m = D128LogD48.d48_fromD128(x, d128.d128_signFlag(x));
        D48 z = m;
        long bit = 1L << (62 - System.Numerics.BitOperations.LeadingZeroCount((ulong)(long)n));
        while (bit != 0)
        {
            z = D48.d48_square(z);
            if (((long)n & bit) != 0)
            {
                z = D48.d48_multiply(z, m);
            }
            if (D48.d48_qExp(z) > POWN_QEXP_OVER) { return finalizeOverflow_ctxnull(resultSign, rounding, ctxnull); }
            if (D48.d48_qExp(z) < POWN_QEXP_UNDER) { return finalizeUnderflowFullySwamped(resultSign, rounding, ctxnull); }
            bit >>= 1;
        }
        // No boundary test: pown n >= 3 has no exact rule to gate (an exact x^n never
        // leaves 48 digits, so the ladder never rounded it), so z is rounded as is (the
        // documented 1-ulp gap near 1). Its tail can still fall below 48 digits and land
        // z on a decimal128 point: Inexact comes from the operands, not z.
        d128 r = D48Decide.finalizeD48_ctxnull(z, rounding, ctxnull);
        return pownPositiveExact(x, n) ? r : D48Decide.d48_forceInexact(r, ctxnull);
    }

    private static readonly System.UInt128 POW10_34 = new System.UInt128(0x0001_ED09_BEAD_87C0UL, 0x378D_8E64_0000_0000UL);

    // True if x^n (n >= 3) has at most 34 significant digits, i.e. is exact in
    // decimal128 before range limits: c'^n < 10^34 with c' the coefficient of x
    // stripped of trailing zeros (c' not a multiple of 10, so neither is c'^n).
    private static bool pownPositiveExact(d128 x, int n)
    {
        System.UInt128 c = d128.d128_u128(x).Value;
        while (c % 10 == 0) { c /= 10; }
        if (c == 1) { return true; }
        System.UInt128 p = 1;
        for (int i = 0; i < n; i++)   // c >= 2: at most 113 rounds before p >= 10^34
        {
            U256 t = U256Mul.mul_256_128x128((long)(ulong)p, (long)(ulong)(p >> 64), (long)(ulong)c, (long)(ulong)(c >> 64));
            if (((t.dw2 | t.dw3) != 0L) || (t.lo >= POW10_34)) { return false; }
            p = t.lo;
        }
        return true;
    }

    private static int saturate(long v)
    {
        return (int)System.Math.Max(-1_000_000_000L, System.Math.Min(1_000_000_000L, v));
    }

    // Exact 1/x^m (m >= 2) when it exists in decimal128, else null. Strip x's trailing
    // zeros: x = c'*10^e. 1/x^m is a terminating decimal iff c' = 2^a or 5^b (or 1), and
    // fits 34 digits iff a*m <= 48 (5^48 < 10^34) or b*m <= 112 (2^112 < 10^34). The
    // result takes the exponent closest to the preferred n*Q(x). m is |n| as a long
    // (CS-9: up to 2^31).
    private static d128? pownNegativeExact(d128 x, long m, Round rounding, context? ctxnull)
    {
        System.UInt128 c = d128.d128_u128(x).Value;
        int p2 = (int)System.UInt128.TrailingZeroCount(c);
        System.UInt128 odd = c >> p2;
        int q5 = 0;
        while (odd % 5 == 0) { odd /= 5; q5 += 1; }
        if (odd != 1) { return null; }           // c' has a prime factor other than 2 and 5
        int t = System.Math.Min(p2, q5);
        long a = p2 - t;                         // power of two left after stripping tens
        long b = q5 - t;                         // power of five left (a and b are not both > 0)
        long e = (long)d128.d128_qExp(x) + t;
        System.UInt128 coeff = 1;
        long k = 0;                              // 1/x^m = coeff * 10^(-k - e*m)
        if (a > 0)
        {
            if (a * m > 48) { return null; }
            for (long i = 0; i < a * m; i++) { coeff *= 5; }
            k = a * m;
        }
        else if (b > 0)
        {
            if (b * m > 112) { return null; }
            coeff = (System.UInt128)1 << (int)(b * m);
            k = b * m;
        }
        bool sign = d128.d128_signFlag(x) && ((m & 1) != 0);
        return D48Decide.d48_exactWithPreferred(sign, new U128(coeff), saturate(-k - e * m),
                                                saturate(-m * (long)d128.d128_qExp(x)), rounding, ctxnull);
    }

    // pown for n <= -2 over D48: ladder on |n|, one D48 divide 1/z, one final rounding.
    // The guard bands are inverted: a huge z means 1/z fully underflows, a tiny z means
    // 1/z overflows.
    private static d128 pownFNZ_negative_d48(d128 x, int n, Round rounding, context? ctxnull)
    {
        verify("", n <= -2);
        long absPow = -(long)n;   // int.MinValue safe (CS-9)
        d128? exact = pownNegativeExact(x, absPow, rounding, ctxnull);
        if (exact.HasValue)
        {
            return exact.Value;
        }
        bool resultSign = d128.d128_signFlag(x) && (absPow & 1) != 0;
        D48 m = D128LogD48.d48_fromD128(x, d128.d128_signFlag(x));
        D48 z = m;
        long bit = 1L << (62 - System.Numerics.BitOperations.LeadingZeroCount((ulong)absPow));
        while (bit != 0)
        {
            z = D48.d48_square(z);
            if ((absPow & bit) != 0)
            {
                z = D48.d48_multiply(z, m);
            }
            if (D48.d48_qExp(z) > POWN_QEXP_OVER) { return finalizeUnderflowFullySwamped(resultSign, rounding, ctxnull); }
            if (D48.d48_qExp(z) < POWN_QEXP_UNDER) { return finalizeOverflow_ctxnull(resultSign, rounding, ctxnull); }
            bit >>= 1;
        }
        // The exact rule ran first, so 1/x^m is inexact.
        d128 r = D48Decide.finalizeD48_ctxnull(D48Div.d48_divide(D48.d48_fromInt32(1), z), rounding, ctxnull);
        return D48Decide.d48_forceInexact(r, ctxnull);
    }

    // --- finite non-zero magnitude over D38 (deleted at the switch, Phase 4) ---
    private static d128 d38_pownFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (n == 0) { return d128.d128_fromInt64(1); }
        if (n == 1) { return x; }
        if (n == 2) { return d128_square_rnd_ctxnull(x, rounding, ctxnull); }

        bool negative = d128.d128_signFlag(x) && (n & 1) != 0;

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
                d128 raised = d38_pownFNZ(x, absPow, rounding, ctxnull);
                return d128_divide_rnd_ctxnull(D128_ONE, raised, rounding, ctxnull);
            }
            d128 reciprocal = d128_divide_rnd_ctxnull(D128_ONE, x, rounding, ctxnull);
            return d38_pownFNZ(reciprocal, absPow, rounding, ctxnull);
        }

        return d38_pownFNZ_powGE3(x, n, rounding, ctxnull);
    }

    private static d128 d38_pownFNZ_powGE3(d128 x, int n, Round rounding, context? ctxnull)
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

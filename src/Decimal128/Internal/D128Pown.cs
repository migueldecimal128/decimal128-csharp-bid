// IEEE 754-2019 Section 9.2 pown(x, n): x raised to a signed integer power.
// Left-to-right binary exponentiation in the 48-digit D48 domain with a single final
// round (n >= 3 and n <= -2; n <= -2 first tries the exact 2^a / 5^b rule), exact fast
// paths for n in {0, +-1, 2} and |x| in {1, 10}, plus the special classes (zero /
// infinity / NaN). For |n| > 2^31 the result comes from pown_largeN's log route, whose
// error does not grow with n (PownLargeNWorkOrder.md). Correctly rounded except in the
// documented 1-ulp gap for bases very close to 1 in directed modes
// (CrossPlatformArchitecture.md Section 12, "Transcendental Accuracy").

using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128ArithMul;
using static Decimal128.Internal.D128ArithDiv;
using System.Numerics;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48AddSub;
using static Decimal128.Internal.D48Compare;
using static Decimal128.Internal.D48Decide;
using static Decimal128.Internal.D48Div;
using static Decimal128.Internal.D48Fma;
using static Decimal128.Internal.D48RoundToIntegral;
using static Decimal128.Internal.D48ExpConstants;
using static Decimal128.Internal.D48LogConstants;
using static Decimal128.Internal.D128LogD48;
using static Decimal128.Internal.D128ExpD48;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.D128Log;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.D128LogP1ExpM1;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Pown
{
    private static readonly d128 D128_ONE = d128_fromInt64(1);
    private static readonly d128 D128_TEN = d128_fromInt64(10);

    private const int POWN_QEXP_OVER = 6200;
    private const int POWN_QEXP_UNDER = -6250;

    // --- ladder ---

    public static d128 d128_pown_tte(d128 x, int n)
    {
        return d128_pown_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_pown_rnd(d128 x, int n, Round rnd)
    {
        return d128_pown_rnd_ctxnull(x, n, rnd, null);
    }
    public static d128 d128_pown_ctx(d128 x, int n, context ctx)
    {
        return d128_pown_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 pown(x, n): x raised to a signed integer power.
    // Correctly rounded, except within the documented 1-ulp gap
    // (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_pown_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_pown_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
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

    // --- finite non-zero magnitude (D48) ---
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
    // the first band crossing is terminal.

    private static d128 pownFNZ_powGE3(d128 x, int n, Round rounding, context? ctxnull)
    {
        verify("", n >= 3);
        return pown_d48Positive(D128LogD48.d48_fromD128(x, d128_signFlag(x)), n, pownPositiveExact(x, n), rounding, ctxnull);
    }

    // --- D48-base bodies (shared with compound, CompoundD48OnePlusXWorkOrder.md CX-2) ---

    // Left-to-right binary exponentiation m^n (n >= 1) in the 48-digit D48 domain.
    // Stops at the first guard-band crossing and returns that value: the caller
    // tests d48_qExp against POWN_QEXP_OVER / POWN_QEXP_UNDER.
    internal static D48 pown_d48Ladder(D48 m, long n)
    {
        if (n == 1L) { return m; }   // the top-bit shift needs n >= 2
        D48 z = m;
        long bit = 1L << (62 - System.Numerics.BitOperations.LeadingZeroCount((ulong)n));
        while (bit != 0)
        {
            z = D48.d48_square(z);
            if ((n & bit) != 0)
            {
                z = D48.d48_multiply(z, m);
            }
            if ((D48.d48_qExp(z) > POWN_QEXP_OVER) || (D48.d48_qExp(z) < POWN_QEXP_UNDER)) { return z; }
            bit >>= 1;
        }
        return z;
    }

    // m^n for n >= 2 over D48, rounded once into decimal128. `exact` says the true
    // power is exact in decimal128 (pownPositiveExact): no exact rule gates the ladder
    // (an exact power never leaves 48 digits, so the ladder never rounded it), so z is
    // rounded as is -- the documented 1-ulp gap near 1. Its tail can still fall below
    // 48 digits and land z on a decimal128 point: Inexact comes from the operands, not z.
    internal static d128 pown_d48Positive(D48 m, long n, bool exact, Round rounding, context? ctxnull)
    {
        verify("", n >= 2);
        bool resultSign = D48.d48_signFlag(m) && (n & 1) != 0;
        D48 z = pown_d48Ladder(m, n);
        if (D48.d48_qExp(z) > POWN_QEXP_OVER) { return finalizeOverflow_ctxnull(resultSign, rounding, ctxnull); }
        if (D48.d48_qExp(z) < POWN_QEXP_UNDER) { return finalizeUnderflowFullySwamped(resultSign, rounding, ctxnull); }
        d128 r = D48Decide.finalizeD48_ctxnull(z, rounding, ctxnull);
        return exact ? r : D48Decide.d48_forceInexact(r, ctxnull);
    }

    // 1/m^absPow (absPow >= 1) over D48: ladder on absPow, one D48 divide 1/z, one
    // final rounding. The caller has already run the exact rule, so the result is
    // inexact. The guard bands are inverted: a huge z means 1/z fully underflows, a
    // tiny z means 1/z overflows.
    internal static d128 pown_d48Negative(D48 m, long absPow, Round rounding, context? ctxnull)
    {
        verify("", absPow >= 1);
        bool resultSign = D48.d48_signFlag(m) && (absPow & 1) != 0;
        D48 z = pown_d48Ladder(m, absPow);
        if (D48.d48_qExp(z) > POWN_QEXP_OVER) { return finalizeUnderflowFullySwamped(resultSign, rounding, ctxnull); }
        if (D48.d48_qExp(z) < POWN_QEXP_UNDER) { return finalizeOverflow_ctxnull(resultSign, rounding, ctxnull); }
        d128 r = D48Decide.finalizeD48_ctxnull(D48Div.d48_divide(D48.d48_fromInt32(1), z), rounding, ctxnull);
        return D48Decide.d48_forceInexact(r, ctxnull);
    }

    // log1p(eps) for |eps| < 10^-5: eps*sum (-1)^(k+1)*eps^(k-1)/k, Horner in D48. Ten terms
    // reach 48 digits relative to eps however small eps is; the general
    // d48_logMagnitude is only absolutely accurate near 1.
    internal static D48 d48_log1pSeries(D48 eps)
    {
        D48[] w = D48_LOG1P_WEIGHTS;
        D48 acc = w[w.Length - 1];
        int k = w.Length - 2;
        while (k >= 0) { acc = d48_fma(acc, eps, w[k]); k -= 1; }
        return d48_multiply(acc, eps);
    }

    private static readonly System.UInt128 POW10_34 = new System.UInt128(0x0001_ED09_BEAD_87C0UL, 0x378D_8E64_0000_0000UL);

    // True if x^n (n >= 2) has at most 34 significant digits, i.e. is exact in
    // decimal128 before range limits: c'^n < 10^34 with c' the coefficient of x
    // stripped of trailing zeros (c' not a multiple of 10, so neither is c'^n).
    private static bool pownPositiveExact(d128 x, int n)
    {
        return pown_positiveExactCoeff(d128_u128(x).Value, n);
    }

    // pownPositiveExact on a coefficient: c^n has at most 34 significant digits.
    internal static bool pown_positiveExactCoeff(System.UInt128 cIn, long n)
    {
        System.UInt128 c = cIn;
        while (c % 10 == 0) { c /= 10; }
        if (c == 1) { return true; }
        System.UInt128 p = 1;
        long i = 0;
        while (i < n) // c >= 2: at most 113 rounds before p >= 10^34
        {
            U256 t = U256Mul.mul_256_128x128((long)(ulong)p, (long)(ulong)(p >> 64), (long)(ulong)c, (long)(ulong)(c >> 64));
            if (((t.dw2 | t.dw3) != 0L) || (t.lo >= POW10_34)) { return false; }
            p = t.lo;
            i += 1;
        }
        return true;
    }

    // Clamps an exponent to +/-10^9; finalize turns it into the overflow or
    // underflow it stands for.
    private static int saturate(long v)
    {
        return (int)System.Math.Max(-1_000_000_000L, System.Math.Min(1_000_000_000L, v));
    }

    // Exact 1/x^m (m >= 1) when it exists in decimal128, else nil. Strip x's
    // trailing zeros: x = c'*10^e. 1/x^m is a terminating decimal iff c' = 2^a or
    // 5^b (or 1), and fits 34 digits iff a*m <= 48 (5^48 < 10^34) or b*m <= 112
    // (2^112 < 10^34). The result takes the exponent closest to the preferred n*Q(x).
    private static d128? pownNegativeExact(d128 x, long m, Round rounding, context? ctxnull)
    {
        return pown_negativeExactCoeff(d128_signFlag(x), d128_u128(x).Value, d128_qExp(x), d128_qExp(x), m, rounding, ctxnull);
    }

    // pownNegativeExact on a value c*10^qExp with sign `xSign` (m >= 1); an exact
    // result takes the exponent nearest -m*`preferredBaseQExp` (the base's quantum
    // exponent before any trailing zeros were stripped).
    internal static d128? pown_negativeExactCoeff(bool xSign, System.UInt128 c, int qExp, int preferredBaseQExp, long m,
                                                  Round rounding, context? ctxnull)
    {
        int p2 = (int)System.UInt128.TrailingZeroCount(c);
        System.UInt128 odd = c >> p2;
        int q5 = 0;
        while (odd % 5 == 0) { odd /= 5; q5 += 1; }
        if (odd != 1) { return null; }           // c' has a prime factor other than 2 and 5
        int t = System.Math.Min(p2, q5);
        long a = p2 - t;                         // power of two left after stripping tens
        long b = q5 - t;                         // power of five left (a and b are not both > 0)
        long e = (long)qExp + t;
        System.UInt128 coeff = 1;
        long k = 0;                              // 1/x^m = coeff * 10^(-k - e*m)
        if (a > 0)
        {
            if (a * m > 48) { return null; }
            long i = 0;
            while (i < a * m) { coeff *= 5; i += 1; }
            k = a * m;
        }
        else if (b > 0)
        {
            if (b * m > 112) { return null; }
            coeff = (System.UInt128)1 << (int)(b * m);
            k = b * m;
        }
        bool sign = xSign && ((m & 1) != 0);
        return D48Decide.d48_exactWithPreferred(sign, new U128(coeff), saturate(-k - e * m),
                                                saturate(-m * (long)preferredBaseQExp), rounding, ctxnull);
    }

    // pown for n <= -2: the exact rule, else pown_d48Negative.
    private static d128 pownFNZ_negative_d48(d128 x, int n, Round rounding, context? ctxnull)
    {
        verify("", n <= -2);
        long absPow = -(long)n;   // int.MinValue safe (CS-9)
        d128? exact = pownNegativeExact(x, absPow, rounding, ctxnull);
        if (exact.HasValue)
        {
            return exact.Value;
        }
        return pown_d48Negative(D128LogD48.d48_fromD128(x, d128_signFlag(x)), absPow, rounding, ctxnull);
    }

    // --- exact builders ---

    /// +/-1 carrying quantum exponent `qExp` (in [-33, 0]); coefficient is 10^(-qExp).
    internal static d128 d128_oneWithQExp(bool sign, int qExp)
    {
        int p = -qExp;
        U128 coeff = U128Arith.fromLoHi_128_64x64(pow10_128_dw0(p), pow10_128_dw1(p));
        return d128.d128Pack(sign, qExp, coeff.dw0, coeff.dw1);
    }

    /// +/-10^n with the preferred cohort exponent `preferredQExp`; `finalize` clamps
    /// the exponent into range / overflows in the large-n branch.
    private static d128 tenPowN(bool sign, int n, int preferredQExp, Round rounding, context? ctxnull)
    {
        int coeffExp = n - preferredQExp;
        if (coeffExp <= 0 || coeffExp > 33)
        {
            return finalize_128_ctxnull(sign, n, U128Arith.fromLoHi_128_64x64(1, 0), Residue.EXACT, rounding, ctxnull);
        }
        U128 coeff = U128Arith.fromLoHi_128_64x64(pow10_128_dw0(coeffExp), pow10_128_dw1(coeffExp));
        return finalize_128_ctxnull(sign, preferredQExp, coeff, Residue.EXACT, rounding, ctxnull);
    }
}

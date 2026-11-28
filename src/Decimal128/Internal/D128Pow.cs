// IEEE 754-2019 Section 9.2 pow(x, y): x raised to a decimal power. Integer exponents
// in int delegate to d128_pown; a larger integer y keeps x's sign iff y is odd
// (powHugeIntegerY). The finite-nonzero transcendental core computes
// x^y = exp10(y * log10(x)) entirely in the 48-digit D48 intermediate (a single final
// round), with an integer exactness test for results that are exact decimals; an exact
// result takes the GDAS preferred exponent floor(y * Q(x)), an inexact one keeps all 34
// digits (IEEE 754-2019 Section 5.2). Correctly rounded except in the documented 1-ulp
// gap for results very close to 1 in directed modes (CrossPlatformArchitecture.md
// Section 12, "Transcendental Accuracy").

using System;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128Pow
{
    private static readonly d128 D128_POW_ONE = d128_fromInt64(1);

    private const int Q_MAX = 6111;
    private const int Q_TINY = -6176;

    // --- ladder ---

    public static d128 d128_pow_tte(d128 x, d128 y)
    {
        return d128_pow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }
    public static d128 d128_pow_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_pow_rnd_ctxnull(x, y, rnd, null);
    }
    public static d128 d128_pow_ctx(d128 x, d128 y, context ctx)
    {
        return d128_pow_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 pow(x, y): x raised to a decimal power. An integer
    // y delegates to pown (or, beyond 32 bits, to powHugeIntegerY); the
    // finite-nonzero core computes x^y = 10^(y * log10(x)) in D48 with one final
    // rounding, then applies the GDAS preferred exponent floor(y * Q(x)).
    // Correctly rounded, except within the documented 1-ulp gap
    // (CrossPlatformArchitecture.md, "Transcendental accuracy").
    public static d128 d128_pow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_pow_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        // Integer exponent -> pown (covers y = 0, every integer power, and
        // zero/inf/nan bases with integer y).
        if (d128_isExactIntegral(y))
        {
            long n = d128_toInt64TowardZero_ctxnull(y, null);
            if (n > (long)int.MinValue && n <= (long)int.MaxValue)
            {
                return d128_pown_rnd_ctxnull(x, (int)n, rounding, ctxnull);
            }
            return powHugeIntegerY(x, y, rounding, ctxnull);
        }

        // NaN operands (y is not an exact integer here).
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            // pow(1, qNaN) = 1 with no exception.
            if (d128_isFNZ(x) && !d128_signFlag(x) && d128_isQNAN(y) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
            {
                return d128_fromInt64(1);
            }
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }

        // y is non-integer (y may be inf).
        if (d128_isZER(x))
        {
            if (d128_isINF(y))
            {
                // pow(±0, ±inf): y>0 -> +0, y<0 -> +inf (no divideByZero).
                return d128_signFlag(y) ? D128_POS_INFINITY : d128_zero(false, 0);
            }
            return powZerFnz(y, ctxnull);
        }
        if (d128_isINF(x))
        {
            if (d128_isINF(y))
            {
                return powFnzInf(x, y);
            }
            return powInfFnz(y);
        }
        // x finite non-zero.
        if (d128_isINF(y))
        {
            return powFnzInf(x, y);
        }
        return powFnzFnz(x, y, rounding, ctxnull);
    }

    // pow(x, y) for an integer y outside pown's int window (|y| >= 2^31): x's sign
    // survives iff y is odd (IEEE 754-2019 Section 9.2.1); +/-0 and +/-1 take pown's cohorts.
    // A finite non-zero |x| != 1 goes through powFromD48 with the result's sign; the
    // result is never an exact decimal128 (PowHugeIntegerExponentWorkOrder.md HY-3).
    private static d128 powHugeIntegerY(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (d128_isNAN(x))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool neg = d128_signFlag(x) && d128_isOddIntegral(y);
        bool yNeg = d128_signFlag(y);
        if (d128_isZER(x))
        {
            if (yNeg)
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, neg);    // ±∞, divideByZero
            }
            return d128_zero(neg, d128_qExp(x) * 9999);    // pownZER's cohort (clamped)
        }
        if (d128_isINF(x))
        {
            return yNeg ? d128_zero(neg, 0) : d128_infinity(neg);
        }
        // |x| == 1: pown's cohort, clamp(y*Q(x), -33, 0); |y| >= 2^31 and Q(x) <= 0.
        if (cmpMagFnzFnz(x, D128_POW_ONE) == 0)
        {
            int q = (d128_qExp(x) < 0 && !yNeg) ? -33 : 0;
            return d128_oneWithQExp(neg, q);
        }
        return powFromD48(x, y, 0, rounding, ctxnull, neg, true);
    }

    // --- special classes (non-integer y) ---

    // pow(+/-0, y), y finite non-integer. Sign is always positive (y can't be odd).
    private static d128 powZerFnz(d128 y, context? ctxnull)
    {
        if (d128_signFlag(y))
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, false);   // y<0 -> +inf, divideByZero
        }
        return d128_zero(false, 0);                         // y>0 -> +0
    }

    // pow(+/-inf, y), y finite non-integer.
    private static d128 powInfFnz(d128 y)
    {
        if (d128_signFlag(y))
        {
            return d128_zero(false, 0);                     // y<0 -> +0
        }
        return D128_POS_INFINITY;                           // y>0 -> +inf
    }

    // pow(x, +/-inf), x finite non-zero or +/-inf.
    private static d128 powFnzInf(d128 x, d128 y)
    {
        if (d128_isFNZ(x) && cmpMagFnzFnz(x, D128_POW_ONE) == 0)
        {
            return d128_fromInt64(1);                         // pow(±1, ±inf) = 1
        }
        bool xLessThanOne = d128_isFNZ(x) && d128_sciExp(x) < 0;
        bool yNeg = d128_signFlag(y);
        return (xLessThanOne != yNeg) ? d128_zero(false, 0) : D128_POS_INFINITY;
    }

    // --- finite non-zero core (D48) ---

    private static d128 powFnzFnz(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Negative base with non-integer exponent -> invalid.
        if (d128.d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_POWER_OF_NEG_BASE_NON_INTEGER_EXPONENT, d128.D128_QNAN0);
        }
        // GDAS preferred exponent floor(y*Q(x)), taken by exact results only.
        int preferred = powPreferredQExp(x, y);
        return powFromD48(x, y, preferred, rounding, ctxnull, false, false);
    }

    // --- huge integer y ---

    private static int powPreferredQExp(d128 x, d128 y)
    {
        int qX = d128.d128_qExp(x);
        if (qX == 0)
        {
            return 0;
        }
        if (d128.d128_sciExp(y) >= 5)
        {
            return d128.d128_signFlag(y) ? Q_TINY : Q_MAX;
        }
        // y*Q(x) is exact in D48 (34 + 5 digits).
        D48 prod = D48.d48_multiply(D128LogD48.d48_fromD128(y, d128.d128_signFlag(y)), D48.d48_fromInt32(qX));
        D48 floored = D48RoundToIntegral.d48_roundToIntegralTowardNegative(prod);
        long l = D48RoundToIntegral.d48_toLongOrMin(floored);
        return (int)System.Math.Max(System.Math.Min(l, (long)Q_MAX), (long)Q_TINY);
    }

    // pow(x, y) = 10^u, u = y*log10(x), over D48, rounded once. The D48 bound grows
    // with |u|: log10(x)'s relative error ~E_LOG_D48 units becomes an absolute error
    // |u|*1e-44 in u, a relative error ~= 2.3*|u|*1e-44 of 10^u: < 1000*|u| units.
    // An ambiguous result goes to the exact rules (powExact, then the tiny-argument
    // rule); one they don't decide is rounded as is (the documented 1-ulp gap).
    // `sign` is the result's sign (true only for a negative base to an odd huge
    // integer y). `integerY`: y is an integer with |y| >= 2^31, so x^y is never an
    // exact decimal128 -- no exact rules, and a D48 u that lands on an integer is
    // still Inexact (PowHugeIntegerExponentWorkOrder.md HY-3).
    private static d128 powFromD48(d128 x, d128 y, int preferred, Round rounding, context? ctxnull,
                                   bool sign, bool integerY)
    {
        D48 log10X48 = D128LogD48.d48_logMagnitude(D128LogD48.d48_fromD128(x, false), true);
        D48 u = D48.d48_multiply(D128LogD48.d48_fromD128(y, d128.d128_signFlag(y)), log10X48);
        if (integerY)
        {
            d128? ti = D128ExpD48.exp10Trivial(sign, u, rounding, ctxnull);
            if (ti.HasValue)
            {
                return D48Decide.d48_forceInexact(ti.Value, ctxnull);
            }
            Scaled si = D128ExpD48.exp10Scaled_d48(u);
            return D128ExpD48.finalizeScaled(sign, si.z, si.n, rounding, ctxnull);
        }
        // An integer u in range: x^y = 10^u exactly, at the preferred exponent
        // (pow(100, 0.5) = 10, not 1E+1). Non-integers read as long.MinValue.
        long l = D48RoundToIntegral.d48_toLongOrMin(u);
        if ((l >= -6176) && (l <= 6144))
        {
            return D48Decide.d48_exactWithPreferred(sign, new U128(UInt128.One), (int)l, preferred, rounding, ctxnull);
        }
        d128? t = D128ExpD48.exp10Trivial(sign, u, rounding, ctxnull);
        if (t.HasValue)
        {
            return t.Value;
        }
        Scaled s = D128ExpD48.exp10Scaled_d48(u);
        U320 uMag = U320Mul.mulPow10_320(new U320(1000L), System.Math.Max(0, D48.d48_sciExp(u) + 1));
        if (D128ExpD48.ambiguousScaled(s, U320.add_320_320x320(D128ExpD48.E_EXP_D48, uMag)))
        {
            d128? r = powExact(x, y, preferred, rounding, ctxnull);
            if (r.HasValue)
            {
                return r.Value;
            }
            if (!D48.d48_isZero(u) && (D48.d48_sciExp(u) < D48Decide.TINY_SCI_EXP - 1))
            {
                return D48Decide.d48_forceInexact(D48Decide.d48_onePlusTiny(!D48.d48_signFlag(u), rounding, ctxnull), ctxnull);
            }
        }
        return D128ExpD48.finalizeScaled(sign, s.z, s.n, rounding, ctxnull);
    }

    private static readonly UInt128 POW10_34 = new UInt128(0x0001_ED09_BEAD_87C0UL, 0x378D_8E64_0000_0000UL);

    // x^y when it is exactly a decimal128 value (D48ZigPrototypeWorkOrder.md Section 6.7),
    // for x > 0 and y not an integer; nil otherwise. Write y = m/n in lowest terms
    // (n = 2^a2*5^a5 >= 2) and x = 2^A*5^B*w with w coprime to 10. x^y is a finite
    // decimal iff n | A, n | B and w = r^n; then x^y = 2^(A*m/n)*5^(B*m/n)*r^m. For
    // w > 1, r >= 3 and r^m < 10^34 bound n and m by 71, and m must be positive (a
    // negative power of r doesn't terminate). Integer operations only; the result
    // takes the exponent closest to `preferred` (pow's preferred exponent).
    private static d128? powExact(d128 x, d128 y, int preferred, Round rounding, context? ctxnull)
    {
        int i;
        // y = +-cy*10^-k with cy free of trailing zeros, then reduced to m/n.
        UInt128 cy = d128.d128_u128(y).Value;
        int qy = d128.d128_qExp(y);
        while (cy % 10 == 0)
        {
            cy /= 10;
            qy += 1;
        }
        if (qy >= 0) { return null; }   // an integer y never reaches this path
        int k = -qy;
        int t2 = 0;
        while ((t2 < k) && ((cy & 1) == 0)) { cy >>= 1; t2 += 1; }
        int t5 = 0;
        while ((t5 < k) && (cy % 5 == 0)) { cy /= 5; t5 += 1; }
        UInt128 m = cy;
        int a2 = k - t2;
        int a5 = k - t5;
        // |A|, |B| < 2^14: a larger n divides them only when x = 1 (decided elsewhere).
        if ((a2 > 20) || (a5 > 10)) { return null; }
        int n = 1 << a2;
        i = 0;
        while (i < a5) { n *= 5; i += 1; }

        // x = 2^A*5^B*w.
        UInt128 cx = d128.d128_u128(x).Value;
        int p2 = (int)UInt128.TrailingZeroCount(cx);
        cx >>= p2;
        int p5 = 0;
        while (cx % 5 == 0) { cx /= 5; p5 += 1; }
        int bigA = p2 + d128.d128_qExp(x);
        int bigB = p5 + d128.d128_qExp(x);
        if (((bigA % n) != 0) || ((bigB % n) != 0)) { return null; }

        // r^m, with w = r^n checked one root at a time (each step must be exact).
        UInt128 rm = 1;
        if (cx != 1)
        {
            if ((n > 71) || d128.d128_signFlag(y) || (m > 71)) { return null; }
            UInt128 r = cx;
            i = 0;
            while (i < a5)
            {
                UInt128? root = iroot5(r);
                if (!root.HasValue) { return null; }
                r = root.Value;
                i += 1;
            }
            i = 0;
            while (i < a2)
            {
                UInt128 sq = isqrt_u128(r);
                if (sq * sq != r) { return null; }   // sq < 2^64: no overflow
                r = sq;
                i += 1;
            }
            UInt128 j = 0;
            while (j < m)
            {
                UInt128? t = mulBelow10e34(rm, r);
                if (!t.HasValue) { return null; }
                rm = t.Value;
                j += 1;
            }
        }

        // x^y = 2^ap*5^bp*r^m = coeff*10^min(ap, bp).
        Int128 mS = d128.d128_signFlag(y) ? -(Int128)m : (Int128)m;
        Int128 ap = (Int128)(bigA / n) * mS;
        Int128 bp = (Int128)(bigB / n) * mS;
        Int128 dd = ap - bp;
        if ((dd > 112) || (dd < -48)) { return null; }   // 2^dd or 5^-dd alone is over 34 digits
        Int128 e = Int128.Min(ap, bp);
        if ((e < -6176 - 40) || (e > 6144 + 40)) { return null; }   // fully out of range: the D48 path decides
        UInt128 f = 1;
        if (dd >= 0)
        {
            f = (UInt128)1 << (int)dd;
        }
        else
        {
            i = 0;
            while (i < (int)(-dd)) { f *= 5; i += 1; }
        }
        UInt128? coeff = mulBelow10e34(rm, f);
        if (!coeff.HasValue) { return null; }
        return D48Decide.d48_exactWithPreferred(false, new U128(coeff.Value), (int)e, preferred, rounding, ctxnull);
    }

    // a*b when the product is below 10^34; null on a wider product (Java's spelling of
    // Swift's multipliedReportingOverflow check).
    private static UInt128? mulBelow10e34(UInt128 a, UInt128 b)
    {
        U256 p = U256Mul.mul_256_128x128((long)(ulong)a, (long)(ulong)(a >> 64), (long)(ulong)b, (long)(ulong)(b >> 64));
        if ((p.dw2 | p.dw3) != 0L) { return null; }
        UInt128 lo = p.lo;
        if (lo >= POW10_34) { return null; }
        return lo;
    }

    // The exact integer fifth root of v, or null: binary search over r < 7*10^6
    // (r^5 < 10^34), so no floating point and at most 23 steps.
    private static UInt128? iroot5(UInt128 v)
    {
        if (v >= POW10_34) { return null; }
        UInt128 lo = 0;
        UInt128 hi = 7_000_000;
        while (lo < hi)
        {
            UInt128 mid = (lo + hi + 1) >> 1;
            if (mid * mid * mid * mid * mid <= v) { lo = mid; } else { hi = mid - 1; }
        }
        return (lo * lo * lo * lo * lo == v) ? lo : null;
    }

    // floor(sqrt(v)) for a U128, Newton from above.
    private static UInt128 isqrt_u128(UInt128 v)
    {
        // The 320-bit isqrt takes <= 128-bit radicands on its 128-bit Newton path.
        U192 s = U320Isqrt.isqrt_320(new U320((long)(ulong)v, (long)(ulong)(v >> 64), 0L, 0L, 0L));
        return ((UInt128)(ulong)s.dw1 << 64) | (ulong)s.dw0;
    }

    // --- integrality predicates ---

    /// True iff x is an exact integer (a finite value with no fractional part).
    public static bool d128_isExactIntegral(d128 x)
    {
        if (!d128_isFIN(x))
        {
            return false;
        }
        if (d128_isZER(x))
        {
            return true;
        }
        int q = d128_qExp(x);
        if (q >= 0)
        {
            return true;
        }
        int drop = -q;
        int digitLen = d128_digitLen(x);
        if (drop >= digitLen)
        {
            return false;                                 // |x| < 1, nonzero
        }
        var qr = div_128_pow10_q128res(d128_u128(x), drop);
        return qr.residue == Residue.EXACT;
    }

    /// True iff x is an odd integer. The caller guarantees x is an exact integer.
    public static bool d128_isOddIntegral(d128 x)
    {
        int q = d128_qExp(x);
        if (q > 0)
        {
            return false;                                 // a multiple of 10
        }
        U128 c = d128_u128(x);
        if (q == 0)
        {
            return (c.dw0 & 1) != 0;
        }
        var qr = div_128_pow10_q128res(c, -q);
        return (qr.quotDw0 & 1) != 0;
    }
}

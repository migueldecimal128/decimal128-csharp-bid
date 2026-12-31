// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 asin, acos, atan and atan2 in radians, and asinPi, acosPi, atanPi and
// atan2Pi in half-revolutions, correctly rounded in every rounding direction. Table 9.1's domains
// (asin, acos, asinPi, acosPi of |x| > 1 are invalid) and 9.2.1's special values; the exact
// results take the preferred exponent 0 (9.2.2). Only zeros and the half-revolution forms at
// their rational points are exact: asinPi(+-1) = +-1/2, acosPi(0) = 1/2, acosPi(-1) = 1,
// acosPi(1) = acos(1) = +0, atanPi(+-1) = +-1/4, atanPi(+-inf) = +-1/2, atan2Pi(y, x) at |y| = |x|
// (+-1/4, +-3/4), and 9.2.1's constants of atan2Pi. atan2(y, x) and atan2Pi(y, x) take y first.
//
// Ported from decimal128-c (core/src/D128InverseTrig.c and core/include/D128InverseTrig.h), after
// decimal128-c-libbid 648b420 (src/bid128_trig.c, arc, atan, atan2) for the special values and the
// tiny arguments, with the half-revolution forms added: the angle of a point, in fixed point
// (FixedPointTrig.cs) or, when its error bound does not decide the rounding, in the
// base-2 float kernel (Base2FloatKernel.cs). Tiny arguments: asin x = x + x^3/6 + ... is x
// nudged away from zero, atan x = x - x^3/3 + ... toward it; a tiny y/x makes atan2 a nudge of
// y/x, of pi or of pi/2.
//
// In C#: C's unsigned __int128 is UInt128; C's ONE_OPERAND_ENTRIES and TWO_OPERAND_ENTRIES
// macros are written out for each function. The entries canonicalize their operands first, as
// the others do.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointElementary;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.FixedPointTrig;
using static Decimal128.Internal.FixedPointTrigTables;
using static Decimal128.Internal.Base2FloatKernel;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128InverseTrig
{
    /// <summary>v times 10^q, an exact result: 1/4, 1/2, 3/4 or 1 (25, -2; 5, -1; 75, -2; 1,
    /// 0).</summary>
    private static d128 arcExact(bool neg, long v, int q, context? ctxnull)
    {
        return D128LogBScaleB.d128_fromInt64QExp_ctxnull(neg ? -v : v, q, ctxnull);
    }

    /// <summary>A constant c 10^q given by its first 34 digits and whether the rest is above a
    /// half: nudged (by less than a tenth of a unit) by a term too small to cross a half,
    /// rounded.</summary>
    private static d128 arcConstant(bool neg, UInt128 c, int q, bool aboveHalf, Round rounding, context? ctxnull)
    {
        if (aboveHalf)
        {
            return fixedNudge(neg, c + 1, q, false, rounding, ctxnull);
        }
        return fixedNudge(neg, c, q, true, rounding, ctxnull);
    }

    private static d128 arcHalfPi(bool neg, Round rounding, context? ctxnull)
    {
        return arcConstant(neg, TRIG_DEC_PI_OVER_2_C, -33, TRIG_DEC_PI_OVER_2_ABOVE_HALF, rounding, ctxnull);
    }

    private static d128 arcFullPi(bool neg, Round rounding, context? ctxnull)
    {
        return arcConstant(neg, TRIG_DEC_PI_C, -33, TRIG_DEC_PI_ABOVE_HALF, rounding, ctxnull);
    }

    /// <summary>y/x = yc 10^yq / (xc 10^xq) as z 10^e, z of 36 digits (35 if it is 10^35 less 1)
    /// and the remainder: true when the quotient is exact. Long division, digit by
    /// digit.</summary>
    private static bool arcQuotient(out UInt128 zOut, out int eOut, UInt128 yc, int yq, UInt128 xc, int xq)
    {
        Span<uint> digits = stackalloc uint[34];
        int ny = 0;
        for (UInt128 t = yc; t != UInt128.Zero; ny++)
        {
            UInt128 tq = divPow10_q128r64_128(out ulong digit, t, 1);
            digits[ny] = (uint)digit;
            t = tq;
        }
        UInt128 z = UInt128.Zero, r = UInt128.Zero, limit = powerOfTen128(35);
        int e = yq - xq;
        for (int i = ny - 1;; i--)
        {
            uint d = 0;
            if (i >= 0)
            {
                d = digits[i];
            }
            else if (!(z < limit))
            {
                break;
            }
            else
            {
                e--;
            }
            r = (r << 3) + (r << 1) + d; // below 10 xc, under 2^117
            uint qd = 0;
            while (!(r < xc))
            {
                r -= xc;
                qd++;
            }
            z = (z << 3) + (z << 1) + qd;
        }
        zOut = z;
        eOut = e;
        return r == UInt128.Zero;
    }

    /// <summary>z 10^e, a little more (when !exact: z is y/x cut short) or a little less (exact: z
    /// less 1 and above a half), rounded.</summary>
    private static d128 arcQuotientRounded(bool neg, UInt128 z, int e, bool exactQ, Round rounding, context? ctxnull)
    {
        if (exactQ)
        {
            z -= 1;
        }
        return finalize_128_ctxnull(neg, e, new U128(z), exactQ ? Residue.RESIDUE_GT_HALF : Residue.RESIDUE_LT_HALF, rounding, ctxnull);
    }

    /// <summary>The angle of the point ((-1)^left xc 10^xq, yc 10^yq), both nonzero and finite,
    /// with the sign neg, in radians or, if pi, in half-revolutions; not an exact result.</summary>
    private static d128 inverseTrigImpl(bool pi, bool neg, bool left, UInt128 yc, int yq, UInt128 xc, int xq, Round rounding,
                              context? ctxnull)
    {
        int ny = digitLen_u128((ulong)yc, (ulong)(yc >> 64)), nx = digitLen_u128((ulong)xc, (ulong)(xc >> 64));
        int delta = (yq + ny) - (xq + nx); // y/x in (10^(delta - 1), 10^(delta + 1))
        d128 r;
        if (delta >= 40) // pi/2 less (or, left, more) x/y, below 10^-39
        {
            if (pi)
            {
                return fixedNudge(neg, 5, -1, left, rounding, ctxnull);
            }
            return arcHalfPi(neg, rounding, ctxnull);
        }
        if (delta <= -40) // y/x below 10^-39
        {
            if (left) // pi less it
            {
                if (pi)
                {
                    return fixedNudge(neg, UInt128.One, 0, false, rounding, ctxnull);
                }
                return arcFullPi(neg, rounding, ctxnull);
            }
            if (!pi) // y/x less a relative 10^-78 at most: 36 digits leave it on the same side of each half
            {
                bool exactQ = arcQuotient(out UInt128 z, out int e, yc, yq, xc, xq);
                return arcQuotientRounded(neg, z, e, exactQ, rounding, ctxnull);
            }
            // (y/x)/pi, its series' second term below 10^-78 of the first: y/x moved to 10^-40, and the
            // power of ten after
            int q = -40 - ny + nx, e10 = (yq - xq) - q;
            if (fixedPointAngle(out r, true, neg, false, yc, xc, q, e10, rounding, ctxnull))
            {
                return r;
            }
            return base2FloatAngle(ArcFunction.ARC_FUNCTION_ATAN2, true, neg, false, yc, yq, xc, xq, rounding, ctxnull);
        }
        if (fixedPointAngle(out r, pi, neg, left, yc, xc, yq - xq, 0, rounding, ctxnull))
        {
            return r;
        }
        if (!pi && !left && (delta <= -3) && fixedPointArcNearZero(out r, false, neg, yc, xc, yq - xq, rounding, ctxnull))
        {
            return r;
        }
        if (!pi && !left && (delta <= -19))
        {
            // A y/x below 10^-18 that is exact in 36 digits leaves atan(y/x) = y/x (1 - (y/x)^2/3 + ...)
            // too near it for the fixed-point bound; it is y/x nudged down.
            if (arcQuotient(out UInt128 z, out int e, yc, yq, xc, xq))
            {
                return arcQuotientRounded(neg, z, e, true, rounding, ctxnull);
            }
        }
        return base2FloatAngle(ArcFunction.ARC_FUNCTION_ATAN2, pi, neg, left, yc, yq, xc, xq, rounding, ctxnull);
    }

    /// <summary>atan or atanPi</summary>
    private static d128 arcTangent(bool pi, d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = arcTangent(pi, x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return arcTangent(pi, x, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        bool neg = d128.d128_signFlag(x);
        if (d128.d128_isInfinite(x))
        {
            return pi ? arcExact(neg, 5, -1, ctxnull) : arcHalfPi(neg, rounding, ctxnull); // 9.2.1
        }
        if (d128.d128_isZero(x))
        {
            return d128.d128_zero(neg, 0);
        }
        UInt128 c = d128.d128_u128(x).Value;
        int q = d128.d128_qExp(x), n = digitLen_u128((ulong)c, (ulong)(c >> 64));
        if (pi && (q + n == 1) && (q <= 0) && (c == powerOfTen128(n - 1)))
        {
            return arcExact(neg, 25, -2, ctxnull); // atanPi(+-1)
        }
        if (!pi && (q + n <= -20))
        {
            return fixedNudge(neg, c, q, false, rounding, ctxnull); // x - x^3/3
        }
        return inverseTrigImpl(pi, neg, false, c, q, UInt128.One, 0, rounding, ctxnull);
    }

    /// <summary>asin, acos or their half-revolution forms</summary>
    private static d128 arcSineCosine(bool acos, bool pi, d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = arcSineCosine(acos, pi, x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return arcSineCosine(acos, pi, x, rounding, ctxnull);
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
        bool neg = d128.d128_signFlag(x);
        if (d128.d128_isZero(x))
        {
            if (!acos)
            {
                return d128.d128_zero(neg, 0);
            }
            return pi ? arcExact(false, 5, -1, ctxnull) : arcHalfPi(false, rounding, ctxnull);
        }
        UInt128 c = d128.d128_u128(x).Value;
        int q = d128.d128_qExp(x), n = digitLen_u128((ulong)c, (ulong)(c >> 64)), sci = q + n;
        d128 r;
        if (sci >= 1) // |x| at least 1
        {
            if ((sci > 1) || (q > 0) || (powerOfTen128(n - 1) < c))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_OUTSIDE_DOMAIN, d128.D128_QNAN0);
            }
            if (!acos)
            {
                return pi ? arcExact(neg, 5, -1, ctxnull) : arcHalfPi(neg, rounding, ctxnull); // +-1
            }
            if (!neg)
            {
                return d128.d128_zero(false, 0); // 9.2.1
            }
            return pi ? arcExact(false, 1, 0, ctxnull) : arcFullPi(false, rounding, ctxnull);
        }
        if (acos)
        {
            if (sci <= -36) // pi/2 less x, x below a thousandth of a unit of pi/2's last digit
            {
                if (pi)
                {
                    return fixedNudge(false, 5, -1, neg, rounding, ctxnull);
                }
                return arcHalfPi(false, rounding, ctxnull);
            }
        }
        else if (!pi && (sci <= -20))
        {
            return fixedNudge(neg, c, q, true, rounding, ctxnull); // x + x^3/6
        }
        else if (pi && (sci <= -40)) // x / pi: as atanPi, the terms in x^3 below 10^-78 of it
        {
            int qs = -40 - n, e10 = q - qs;
            if (fixedPointAngle(out r, true, neg, false, c, UInt128.One, qs, e10, rounding, ctxnull))
            {
                return r;
            }
            return base2FloatAngle(ArcFunction.ARC_FUNCTION_ASIN, true, neg, false, c, q, UInt128.Zero, 0, rounding,
                                   ctxnull);
        }
        if (fixedPointArcSinCos(out r, acos, pi, neg, c, q, rounding, ctxnull))
        {
            return r;
        }
        if (!acos && !pi && (sci <= -3) && fixedPointArcNearZero(out r, true, neg, c, UInt128.One, q, rounding, ctxnull))
        {
            return r;
        }
        if (acos)
        {
            return base2FloatAngle(ArcFunction.ARC_FUNCTION_ACOS, pi, false, neg, UInt128.Zero, 0, c, q, rounding,
                                   ctxnull);
        }
        return base2FloatAngle(ArcFunction.ARC_FUNCTION_ASIN, pi, neg, false, c, q, UInt128.Zero, 0, rounding, ctxnull);
    }

    /// <summary>c 10^k, below 10^34</summary>
    private static UInt128 scaleTen(UInt128 c, int k)
    {
        for (; k > 0; k -= 19)
        {
            ulong t = p10lo((k < 19) ? k : 19);
            c = (UInt128)(ulong)c * t + new UInt128((ulong)(c >> 64) * t, 0);
        }
        return c;
    }

    /// <summary>atan2 or atan2Pi of (y, x)</summary>
    private static d128 arcTangent2(bool pi, d128 y, d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = arcTangent2(pi, y, x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(y) || !d128.d128_isFiniteCanonical(x))
        {
            y = d128.d128_canonicalized(y);
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(y) && d128.d128_isFinite(x))
            {
                return arcTangent2(pi, y, x, rounding, ctxnull);
            }
        }
        if (d128.d128_isNaN(y) || d128.d128_isNaN(x))
        {
            return ctxNanOperand2_ctxnull(ctxnull, y, x);
        }
        bool neg = d128.d128_signFlag(y), left = d128.d128_signFlag(x);
        bool yinf = d128.d128_isInfinite(y), xinf = d128.d128_isInfinite(x);
        bool yzero = !yinf && d128.d128_isZero(y), xzero = !xinf && d128.d128_isZero(x);
        // 9.2.1's special cases: constants, inexact unless 0 in radians, exact in half-revolutions
        if (yzero)
        {
            if (!left)
            {
                return d128.d128_zero(neg, 0);
            }
            return pi ? arcExact(neg, 1, 0, ctxnull) : arcFullPi(neg, rounding, ctxnull);
        }
        if (yinf)
        {
            if (xinf)
            {
                if (pi)
                {
                    return arcExact(neg, left ? 75 : 25, -2, ctxnull);
                }
                if (left)
                {
                    return arcConstant(neg, TRIG_DEC_3PI_OVER_4_C, -33, TRIG_DEC_3PI_OVER_4_ABOVE_HALF, rounding, ctxnull);
                }
                return arcConstant(neg, TRIG_DEC_PI_OVER_4_C, -34, TRIG_DEC_PI_OVER_4_ABOVE_HALF, rounding, ctxnull);
            }
            return pi ? arcExact(neg, 5, -1, ctxnull) : arcHalfPi(neg, rounding, ctxnull);
        }
        if (xinf)
        {
            if (!left)
            {
                return d128.d128_zero(neg, 0);
            }
            return pi ? arcExact(neg, 1, 0, ctxnull) : arcFullPi(neg, rounding, ctxnull);
        }
        if (xzero)
        {
            return pi ? arcExact(neg, 5, -1, ctxnull) : arcHalfPi(neg, rounding, ctxnull);
        }
        UInt128 yc = d128.d128_u128(y).Value, xc = d128.d128_u128(x).Value;
        int yq = d128.d128_qExp(y), xq = d128.d128_qExp(x);
        if (pi) // |y| = |x|: +-1/4 or +-3/4
        {
            int ny = digitLen_u128((ulong)yc, (ulong)(yc >> 64)), nx = digitLen_u128((ulong)xc, (ulong)(xc >> 64));
            if (yq + ny == xq + nx)
            {
                // aligned: the one with the larger exponent times 10^(the difference), below 10^34
                int k = yq - xq;
                UInt128 a = (k > 0) ? scaleTen(yc, k) : yc, b = (k < 0) ? scaleTen(xc, -k) : xc;
                if (a == b)
                {
                    return arcExact(neg, left ? 75 : 25, -2, ctxnull);
                }
            }
        }
        return inverseTrigImpl(pi, neg, left, yc, yq, xc, xq, rounding, ctxnull);
    }

    // --- asin ---

    internal static d128 d128_asin_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcSineCosine(false, false, x, rounding, ctxnull);
    }
    internal static d128 d128_asin_tte(d128 x)
    {
        return arcSineCosine(false, false, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_asin_rnd(d128 x, Round rnd)
    {
        return arcSineCosine(false, false, x, rnd, null);
    }
    internal static d128 d128_asin_ctx(d128 x, context ctx)
    {
        return arcSineCosine(false, false, x, ctx.round, ctx);
    }

    // --- acos ---

    internal static d128 d128_acos_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcSineCosine(true, false, x, rounding, ctxnull);
    }
    internal static d128 d128_acos_tte(d128 x)
    {
        return arcSineCosine(true, false, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_acos_rnd(d128 x, Round rnd)
    {
        return arcSineCosine(true, false, x, rnd, null);
    }
    internal static d128 d128_acos_ctx(d128 x, context ctx)
    {
        return arcSineCosine(true, false, x, ctx.round, ctx);
    }

    // --- atan ---

    internal static d128 d128_atan_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcTangent(false, x, rounding, ctxnull);
    }
    internal static d128 d128_atan_tte(d128 x)
    {
        return arcTangent(false, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_atan_rnd(d128 x, Round rnd)
    {
        return arcTangent(false, x, rnd, null);
    }
    internal static d128 d128_atan_ctx(d128 x, context ctx)
    {
        return arcTangent(false, x, ctx.round, ctx);
    }

    // --- asinPi ---

    internal static d128 d128_asinPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcSineCosine(false, true, x, rounding, ctxnull);
    }
    internal static d128 d128_asinPi_tte(d128 x)
    {
        return arcSineCosine(false, true, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_asinPi_rnd(d128 x, Round rnd)
    {
        return arcSineCosine(false, true, x, rnd, null);
    }
    internal static d128 d128_asinPi_ctx(d128 x, context ctx)
    {
        return arcSineCosine(false, true, x, ctx.round, ctx);
    }

    // --- acosPi ---

    internal static d128 d128_acosPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcSineCosine(true, true, x, rounding, ctxnull);
    }
    internal static d128 d128_acosPi_tte(d128 x)
    {
        return arcSineCosine(true, true, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_acosPi_rnd(d128 x, Round rnd)
    {
        return arcSineCosine(true, true, x, rnd, null);
    }
    internal static d128 d128_acosPi_ctx(d128 x, context ctx)
    {
        return arcSineCosine(true, true, x, ctx.round, ctx);
    }

    // --- atanPi ---

    internal static d128 d128_atanPi_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return arcTangent(true, x, rounding, ctxnull);
    }
    internal static d128 d128_atanPi_tte(d128 x)
    {
        return arcTangent(true, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_atanPi_rnd(d128 x, Round rnd)
    {
        return arcTangent(true, x, rnd, null);
    }
    internal static d128 d128_atanPi_ctx(d128 x, context ctx)
    {
        return arcTangent(true, x, ctx.round, ctx);
    }

    // --- atan2 ---

    internal static d128 d128_atan2_rnd_ctxnull(d128 y, d128 x, Round rounding, context? ctxnull)
    {
        return arcTangent2(false, y, x, rounding, ctxnull);
    }
    internal static d128 d128_atan2_tte(d128 y, d128 x)
    {
        return arcTangent2(false, y, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_atan2_rnd(d128 y, d128 x, Round rnd)
    {
        return arcTangent2(false, y, x, rnd, null);
    }
    internal static d128 d128_atan2_ctx(d128 y, d128 x, context ctx)
    {
        return arcTangent2(false, y, x, ctx.round, ctx);
    }

    // --- atan2Pi ---

    internal static d128 d128_atan2Pi_rnd_ctxnull(d128 y, d128 x, Round rounding, context? ctxnull)
    {
        return arcTangent2(true, y, x, rounding, ctxnull);
    }
    internal static d128 d128_atan2Pi_tte(d128 y, d128 x)
    {
        return arcTangent2(true, y, x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_atan2Pi_rnd(d128 y, d128 x, Round rnd)
    {
        return arcTangent2(true, y, x, rnd, null);
    }
    internal static d128 d128_atan2Pi_ctx(d128 y, d128 x, context ctx)
    {
        return arcTangent2(true, y, x, ctx.round, ctx);
    }
}

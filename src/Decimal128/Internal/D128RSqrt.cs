// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 rSqrt(x) = 1/sqrt(x), correctly rounded in every rounding direction,
// in whole numbers as squareRoot is. An exact result takes the preferred exponent
// -floor(Q(x)/2). rSqrt(+-0) is +-inf with divideByZero; rSqrt(+inf) is +0.
//
// Ported from decimal128-c (core/src/D128RSqrt.c): rSqrt(x) = 1/sqrt(x), in whole numbers, as
// squareRoot is (U256Sqrt.cs): for x = c * 10^q with q even (an odd q gives 10c and q - 1),
// 1/sqrt(x) = sqrt(10^m / c) * 10^-((m + q)/2) for an even m chosen so that R = floor(10^m / c)
// has 75 or 76 digits. Its floor square root s has 38 or 39 digits, and the remainders of the
// division and of the root give where 1/sqrt(x) lies against s and s + 1/2 exactly: correctly
// rounded in every rounding direction, the exact results included. An exact result takes the
// preferred exponent -floor(Q(x)/2) (IEEE 754-2019 9.2.2), or as near to it as 34 digits allow.
// 1/sqrt(x) is between 10^-3073 and 10^3089, so it neither overflows nor underflows.
//
// In C#: C's unsigned __int128 is UInt128; the C's word buffers are stackalloc'd spans, as in
// FixedPointElementary.cs.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.U256Sqrt;
using static Decimal128.Internal.D128StripTrailingZeros;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.DivPow10U64Reciprocal;

namespace Decimal128.Internal;

internal static class D128RSqrt
{
    // --- ladder ---

    internal static d128 d128_rSqrt_tte(d128 x)
    {
        return d128_rSqrt_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_rSqrt_rnd(d128 x, Round rnd)
    {
        return d128_rSqrt_rnd_ctxnull(x, rnd, null);
    }
    internal static d128 d128_rSqrt_ctx(d128 x, context ctx)
    {
        return d128_rSqrt_rnd_ctxnull(x, ctx.round, ctx);
    }

    internal static d128 d128_rSqrt_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_rSqrt_rnd_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_rSqrt_rnd_ctxnull(x, rounding, ctxnull);
            }
        }
        if (d128.d128_isFinite(x))
        {
            if (d128.d128_isZero(x))
            {
                // rSqrt(+-0) = +-inf, a pole: divideByZero (IEEE 754-2019 9.2.1).
                return ctxSignalDivByZero_ctxnull(ctxnull, d128.d128_signFlag(x));
            }
            if (d128.d128_signFlag(x))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_SQUARE_ROOT_OF_NEG_FINITE_NON_ZERO,
                                                         d128.D128_QNAN0);
            }
            return rSqrtFnz(x, rounding, ctxnull);
        }
        if (d128.d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isInfinite(x));
        if (d128.d128_signFlag(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_SQUARE_ROOT_OF_NEG_INFINITY,
                                                     d128.D128_QNAN0);
        }
        return d128.d128_zero(false, 0); // rSqrt(+inf) = +0, no exception
    }

    // The number of words of w[0 ..< n] up to its top nonzero one, at least 1.
    private static int significantU64Indicator(ReadOnlySpan<ulong> w, int n)
    {
        while ((n > 1) && (w[n - 1] == 0))
        {
            n--;
        }
        return n;
    }

    // Whether w (n words) is a multiple of 10^k, k at most 19.
    private static bool isMultipleOfPow10(ReadOnlySpan<ulong> w, int n, int k)
    {
        ulong rem = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            udiv128_pow10(out rem, rem, w[i], k);
        }
        return rem == 0;
    }

    private static d128 rSqrtFnz(d128 x, Round rounding, context? ctxnull)
    {
        UInt128 cx = d128.d128_u128(x).Value;
        int q = d128.d128_qExp(x);
        Span<ulong> c = stackalloc ulong[2] { (ulong)cx, (ulong)(cx >> 64) };
        int qe = q;
        if ((q & 1) != 0) // 10c * 10^(q - 1), below 10^35 < 2^117
        {
            UInt128 ten = (cx << 3) + (cx << 1);
            c[0] = (ulong)ten;
            c[1] = (ulong)(ten >> 64);
            qe = q - 1;
        }
        int d = digitLen_u128(c[0], c[1]);
        int m = 74 + d + ((74 + d) & 1); // even; 10^m / c is in (10^(m - d), 10^(m - d + 1)]
        // N = 10^m, m at most 110: below 2^366.
        Span<ulong> t1 = stackalloc ulong[4];
        Span<ulong> t2 = stackalloc ulong[4];
        Span<ulong> n = stackalloc ulong[8];
        int m1 = (m > 77) ? 77 : m, m2 = m - m1;
        pow10_4(out t1[0], out t1[1], out t1[2], out t1[3], m1);
        pow10_4(out t2[0], out t2[1], out t2[2], out t2[3], m2);
        mul_u64Array(n, t1, 4, t2, 4);
        int nn = significantU64Indicator(n, 8), nc = significantU64Indicator(c, 2);
        // R = floor(N / c), below 10^76 < 2^253, and whether anything is left over.
        Span<ulong> quotient = stackalloc ulong[MultiPrecisionElementary.U64_STRING_MAX_COUNT];
        quotient.Clear();
        bool fraction = MultiPrecisionElementary.divideU64Strings(quotient, n, nn, c, nc);
        Span<ulong> r = stackalloc ulong[4] { quotient[0], quotient[1], quotient[2], quotient[3] };
        U256 bigR = new U256((long)r[0], (long)r[1], (long)r[2], (long)r[3]);
        U256 sU = isqrtFloor(bigR); // s^2 <= R < (s + 1)^2
        Span<ulong> s = stackalloc ulong[4] { (ulong)sU.dw0, (ulong)sU.dw1, (ulong)sU.dw2, (ulong)sU.dw3 };
        // rem = R - s^2, at most 2s
        Span<ulong> sq = stackalloc ulong[8];
        Span<ulong> rem = stackalloc ulong[4];
        ulong b = 0;
        sqr_u64Array(sq, s, 4);
        for (int i = 0; i < 4; i++)
        {
            rem[i] = sub64(out b, r[i], sq[i], b);
        }
        // N / c - s^2 = rem + f, with f = (N mod c) / c in [0, 1). Against (s + 1/2)^2 - s^2 =
        // s + 1/4: rem < s is below a half, rem > s above; at rem = s it is f against 1/4.
        int cmp = 0;
        for (int i = 3; i >= 0 && cmp == 0; i--)
        {
            cmp = (rem[i] < s[i]) ? -1 : ((rem[i] > s[i]) ? 1 : 0);
        }
        bool remZero = (rem[0] | rem[1] | rem[2] | rem[3]) == 0;
        Residue residue;
        if (remZero && !fraction)
        {
            residue = Residue.RESIDUE_EXACT;
        }
        else if (cmp < 0)
        {
            residue = Residue.RESIDUE_LT_HALF;
        }
        else if (cmp > 0)
        {
            residue = Residue.RESIDUE_GT_HALF;
        }
        else
        {
            // N mod c = N - R c, below c < 2^117; 4 (N mod c) against c.
            Span<ulong> rc = stackalloc ulong[6];
            mul_u64Array(rc, r, 4, c, 2);
            ulong left0 = sub64(out b, n[0], rc[0], 0);
            ulong left1 = sub64(out _, n[1], rc[1], b);
            UInt128 four = new UInt128(left1, left0) << 2, cc = new UInt128(c[1], c[0]);
            residue = (four < cc) ? Residue.RESIDUE_LT_HALF : ((cc < four) ? Residue.RESIDUE_GT_HALF : Residue.RESIDUE_HALF);
        }
        int resultQExp = -((qe + m) / 2); // qe and m even
        d128 result = finalize_256_ctxnull(false, resultQExp, sU, residue, rounding, ctxnull);
        if (residue == Residue.RESIDUE_EXACT)
        {
            // Exact if the digits the rounding dropped were zeros; then the preferred exponent
            // -floor(Q(x)/2), or as near as 34 digits allow.
            int sd = digitLen_u128(s[0], s[1]); // s <= 10^38 < 2^127
            if (sd > 34 && !isMultipleOfPow10(s, 2, sd - 34))
            {
                return result;
            }
            int maxToStrip = -(q >> 1) - d128.d128_qExp(result);
            if (maxToStrip > 0)
            {
                return d128_stripTrailingZeros(result, maxToStrip);
            }
        }
        return result;
    }
}

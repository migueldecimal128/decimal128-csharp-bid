// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 9.2 hypot(x, y) = sqrt(x^2 + y^2), correctly rounded in every rounding
// direction (decimal128-c-libbid's method: the exact whole-number root of the exact sum of
// squares). An exact result takes the preferred exponent min(Q(x), Q(y)).
//
// Ported from decimal128-c (core/src/D128Hypot.c), which ported it from decimal128-c-libbid
// 7180e91 (src/bid128_hypot.c, d128bid_hypot): both operands as whole numbers of a common power
// of ten, below 10^54, their squares summed exactly, and the whole-number square root of the sum
// with whether it is exact. That decides every result, rounded once: correctly rounded in every
// rounding direction. An exact result takes the preferred exponent min(Q(x), Q(y)) (IEEE
// 754-2019 9.2.2), or as near to it as 34 digits allow.
//
// In C#: C's unsigned __int128 is UInt128; the C's word buffers are stackalloc'd spans, as in
// FixedPointElementary.cs.

using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.FixedPointExpLog;
using static Decimal128.Internal.context;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

internal static class D128Hypot
{
    // 2^64 and 2^-64, exactly.
    private const double TWO_TO_THE_64 = 18446744073709551616.0;
    private const double TWO_TO_THE_MINUS_64 = 1.0 / 18446744073709551616.0;

    // --- ladder ---

    internal static d128 d128_hypot_tte(d128 x, d128 y)
    {
        return d128_hypot_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_hypot_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_hypot_rnd_ctxnull(x, y, rnd, null);
    }
    internal static d128 d128_hypot_ctx(d128 x, d128 y, context ctx)
    {
        return d128_hypot_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    internal static d128 d128_hypot_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_hypot_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x) || !d128.d128_isFiniteCanonical(y))
        {
            x = d128.d128_canonicalized(x);
            y = d128.d128_canonicalized(y);
            if (d128.d128_isFinite(x) && d128.d128_isFinite(y))
            {
                return d128_hypot_rnd_ctxnull(x, y, rounding, ctxnull);
            }
        }
        if (d128.d128_isFiniteNonzero(x) && d128.d128_isFiniteNonzero(y))
        {
            return hypotFnzFnz(x, y, rounding, ctxnull);
        }
        return hypotSpecial(x, y, ctxnull);
    }

    // NaNs, infinities and zeros (IEEE 754-2019 9.2.1): hypot(+-inf, qNaN) and hypot(qNaN, +-inf)
    // are +inf; a signaling NaN signals invalid; hypot(+-0, +-0) is +0. A zero gives the other
    // operand's magnitude, exactly.
    private static d128 hypotSpecial(d128 x, d128 y, context? ctxnull)
    {
        if (d128.d128_isNaN(x) || d128.d128_isNaN(y))
        {
            if ((d128.d128_isInfinite(x) && d128.d128_isQuietNaN(y)) || (d128.d128_isQuietNaN(x) && d128.d128_isInfinite(y)))
            {
                return d128.D128_POS_INFINITY;
            }
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128.d128_isInfinite(x) || d128.d128_isInfinite(y))
        {
            return d128.D128_POS_INFINITY;
        }
        // A zero: the other operand's magnitude, with the smaller of the two exponents, or as near
        // to it as 34 digits allow.
        int qx = d128.d128_qExp(x), qy = d128.d128_qExp(y);
        int low = (qx < qy) ? qx : qy;
        if (d128.d128_isZero(x) && d128.d128_isZero(y))
        {
            return d128.d128_zero(false, low);
        }
        d128 other = d128.d128_isZero(x) ? y : x;
        UInt128 c = d128.d128_u128(other).Value;
        int q = d128.d128_qExp(other);
        int pad = q - low;
        int room = 34 - digitLen_u128((ulong)c, (ulong)(c >> 64));
        pad = (pad > room) ? room : pad;
        UInt128 padded = c;
        if (pad > 0)
        {
            Span<ulong> t = stackalloc ulong[4];
            timesPow10(t, padded, pad);
            padded = new UInt128(t[1], t[0]);
        }
        return d128.d128Pack(false, q - pad, (long)(ulong)padded, (long)(ulong)(padded >> 64));
    }

    // r = c * 10^k, below 2^256.
    private static void timesPow10(Span<ulong> r, UInt128 c, int k)
    {
        Span<ulong> t = stackalloc ulong[4];
        Span<ulong> p = stackalloc ulong[6];
        Span<ulong> cw = stackalloc ulong[2] { (ulong)c, (ulong)(c >> 64) };
        pow10_4(k, out t[0], out t[1], out t[2], out t[3]);
        wordsMultiply(p, t, 4, cw, 2);
        for (int i = 0; i < 4; i++)
        {
            r[i] = p[i];
        }
    }

    // r = floor(sqrt(n)), of at most 188 bits, and whether it is exact.
    private static bool rootExact(Span<ulong> r, ReadOnlySpan<ulong> n)
    {
        int top = 5;
        while (n[top] == 0)
        {
            top--;
        }
        int sh = (384 - 64 * top - bitLen_u64(n[top])) & ~1; // n 2^sh / 2^384 is in [1/4, 1)
        Span<ulong> m = stackalloc ulong[6];
        for (int i = 5; i >= 0; i--)
        {
            int ws = sh >> 6, bs = sh & 63;
            ulong hiWord = (i >= ws) ? n[i - ws] : 0;
            ulong loWord = (i - 1 >= ws) ? n[i - ws - 1] : 0;
            m[i] = (bs == 0) ? hiWord : ((hiWord << bs) | (loWord >> (64 - bs)));
        }
        FixedThreeWords a = new FixedThreeWords(m[3], m[4], m[5]);
        // q = 1 / (2 sqrt a), in (1/2, 1]: from 50 bits by two Newton steps
        double d = 0.5 / Math.Sqrt((double)a.w2 * TWO_TO_THE_MINUS_64);
        FixedThreeWords q = new FixedThreeWords(0, 0, (d >= 0.99999999999999) ? ~0UL : (ulong)(d * TWO_TO_THE_64));
        FixedThreeWords quarter = new FixedThreeWords(0, 0, 1UL << 62);
        for (int i = 0; i < 2; i++)
        {
            FixedThreeWords u = fixedMultiply(fixedSquare(q), a); // near 1/4
            bool below = u.w2 < quarter.w2;
            FixedThreeWords t = below ? fixedSubtract(quarter, u) : fixedSubtract(u, quarter);
            t = fixedMultiply(t, q);
            t = fixedAdd(t, t, out _);
            q = below ? fixedAdd(q, t, out _) : fixedSubtract(q, t);
        }
        FixedThreeWords s = fixedMultiply(a, q); // sqrt(a) / 2, low by a few last bits
        Span<ulong> sw = stackalloc ulong[3] { s.w0, s.w1, s.w2 };
        wordsShiftRight(r, 3, sw, 3, sh / 2 - 1);
        Span<ulong> p = stackalloc ulong[6];
        Span<ulong> e = stackalloc ulong[6];
        while (true) // r is right, or off by one
        {
            wordsSquare(p, r, 3);
            ulong b = 0, any = 0;
            for (int i = 0; i < 6; i++)
            {
                e[i] = sub64(n[i], p[i], b, out b);
                any |= e[i];
            }
            if (b != 0)
            {
                r[0] = sub64(r[0], 1, 0, out b);
                r[1] = sub64(r[1], 0, b, out b);
                r[2] -= b;
                continue;
            }
            if (any == 0)
            {
                return true;
            }
            ulong two0 = r[0] << 1;
            ulong two1 = (r[1] << 1) | (r[0] >> 63);
            ulong two2 = (r[2] << 1) | (r[1] >> 63);
            if ((e[5] | e[4] | e[3]) == 0)
            {
                bool more = (e[2] != two2) ? (e[2] > two2) : ((e[1] != two1) ? (e[1] > two1) : (e[0] > two0));
                if (!more)
                {
                    return false;
                }
            }
            r[0] = add64(r[0], 1, 0, out b);
            r[1] = add64(r[1], 0, b, out b);
            r[2] += b;
        }
    }

    // z * 10^e, and residue for what follows it, rounded.
    private static d128 hypotResult(UInt128 z, int e, Residue residue, Round rounding, context? ctxnull)
    {
        return finalize_128_ctxnull(false, e, new U128(z), residue, rounding, ctxnull);
    }

    private static d128 hypotFnzFnz(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        UInt128 a = d128.d128_u128(x).Value, b = d128.d128_u128(y).Value;
        int qa = d128.d128_qExp(x), qb = d128.d128_qExp(y);
        // The power of ten just above each operand's first digit.
        int sa = qa + digitLen_u128((ulong)a, (ulong)(a >> 64));
        int sb = qb + digitLen_u128((ulong)b, (ulong)(b >> 64));
        if (sa < sb)
        {
            UInt128 t = a;
            a = b;
            b = t;
            int i = qa;
            qa = qb;
            qb = i;
            i = sa;
            sa = sb;
            sb = i;
        }
        if (sa - sb >= 20) // a, and a relative 10^-38 at most
        {
            int k = 34 - (sa - qa);
            Span<ulong> t = stackalloc ulong[4];
            timesPow10(t, a, k);
            return hypotResult(new UInt128(t[1], t[0]), qa - k, Residue.RESIDUE_LT_HALF, rounding, ctxnull);
        }
        // Both as whole numbers of 10^e, below 10^54, with at least 36 digits in the larger.
        int low = (qa < qb) ? qa : qb, e = low;
        if (sa - e < 36)
        {
            e = sa - 36;
        }
        Span<ulong> u = stackalloc ulong[4];
        Span<ulong> v = stackalloc ulong[4];
        Span<ulong> p = stackalloc ulong[6];
        Span<ulong> s = stackalloc ulong[6];
        Span<ulong> r = stackalloc ulong[3];
        ulong c = 0;
        timesPow10(u, a, qa - e);
        timesPow10(v, b, qb - e);
        wordsSquare(p, u, 3);
        wordsSquare(s, v, 3);
        for (int i = 0; i < 6; i++)
        {
            s[i] = add64(p[i], s[i], c, out c);
        }
        bool exact = rootExact(r, s);
        int drop = sa - e - 36; // the root has sa - e or sa - e + 1 digits; keep 36 or 37
        if (exact && (drop == 0))
        {
            // Back to the exponent 10^low, or as near as 34 digits allow
            UInt128 z = new UInt128(r[1], r[0]);
            while (e < low)
            {
                UInt128 q10 = unsignedDividePow10(z, 1, out ulong r10);
                if (r10 != 0)
                {
                    break;
                }
                z = q10;
                e++;
            }
            return hypotResult(z, e, Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        ulong sticky = exact ? 0UL : 1UL;
        for (; drop > 0; drop -= 18)
        {
            int t = (drop < 18) ? drop : 18;
            ulong rem = 0;
            for (int i = 2; i >= 0; i--)
            {
                r[i] = udiv128_pow10(rem, r[i], t, out rem);
            }
            sticky |= rem;
            e += (drop < 18) ? drop : 18;
        }
        return hypotResult(new UInt128(r[1], r[0]), e, (sticky != 0) ? Residue.RESIDUE_LT_HALF : Residue.RESIDUE_EXACT, rounding,
                           ctxnull);
    }
}

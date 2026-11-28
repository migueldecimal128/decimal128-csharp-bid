// IEEE 754 divide, divideInteger, and remainderTrunc / remainderNear.
// `d128_divide_rnd_ctxnull` is the general divide body; the `_tte`, `_rnd` and `_ctx`
// forms fold in rounding/context. divideInteger and the remainders never round: the
// result is exact or NaN.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ReciprocalDivMg;
using static Decimal128.Internal.U128Strip;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U256DivMG;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ToIntegral;
using static Decimal128.Internal.ResidueClassify;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128ArithDiv
{
    // d128_divide_tte is the ties-to-even divide without a context, in one frame for a
    // one-word divisor (GoUbdKernelGapWorkOrder.md L2, L3); everything else goes to
    // divideSlow_tte, which takes a two-word divisor in one more frame. Every other case (a
    // special or zero operand, an exponent that leaves the format, a quotient that rounds
    // up to 10^34) goes to d128_divide_rnd_ctxnull, which gives the same value there.
    //
    //   - A power-of-ten divisor moves the point: the dividend, stripped of up to
    //     digits(y) - 1 trailing zeros toward the preferred exponent.
    //   - Otherwise the dividend is scaled by 10^k so that the quotient has exactly 34
    //     digits (k from the digit counts and one branch-free compare), half of the
    //     divisor is added, and the division is two steps of two words by one. The rounded
    //     quotient is then the truncated one; a remainder equal to the half means the
    //     division was exact (the quotient is stripped back toward the preferred exponent),
    //     and a zero remainder with an even divisor is a tie (made even).
    //   - The two steps divide by 32-bit halves on the hardware divider for a divisor below
    //     2^32, and otherwise by the Moller-Granlund reciprocal (vReciprocal_64_64_mgNewton,
    //     no divide): a 128/64 divide is a software routine on arm64.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static d128 d128_divide_tte(d128 x, d128 y)
    {
        // csharp-bid: only plain canonical finite operands take the kernel, in UBD form.
        if (!admit(x) || !admit(y))
        {
            return divideSlow_tte(x, y);
        }
        long xUh = ubdHi(x.bidHi64), yUh = ubdHi(y.bidHi64);
        ulong a = (ulong)x.bidLo64, xhi = (ulong)(xUh & TTE_HI49), b = (ulong)y.bidLo64;
        if ((yUh & TTE_HI49) != 0 || b == 0 || (a | xhi) == 0)
        {
            return divideSlow_tte(x, y);
        }
        long signBit = (xUh ^ yUh) & (1L << 49); // the quotient's sign, at bit 49
        int exp = (int)(xUh >> 50) - (int)(yUh >> 50);     // the preferred exponent
        int db = digitLen_word(b);

        if (b == p10lo(db - 1))
        {
            // A power of ten.
            ulong pq0 = a, pq1 = xhi;
            int pe = exp - (db - 1);
            if (db > 1)
            {
                stripped128StripCount ss = strip_s128sc_128((long)a, (long)xhi, db - 1);
                pq0 = (ulong)ss.strippedDw0;
                pq1 = (ulong)ss.strippedDw1;
                pe = pe + (int)ss.stripCount;
            }
            if (pe < -6176 || pe > 6111)
            {
                return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
            }
            return fromUbd((long)pq0, ((long)pe << 50) | signBit | (long)pq1);
        }

        // An exact quotient of one-word operands, without the long division
        // (GoUbdKernelGapWorkOrder.md L3). With b = 2^tb * 5^fb * g, b divides a * 10^j for
        // some j exactly when g divides a; the least such j is then
        // max(tb - twos(a), fb - fives(a), 0), and a * 10^j / b is the result at j places
        // below the preferred exponent, already stripped. An inexact division leaves at the
        // test of g.
        if (xhi == 0)
        {
            int tb = System.Numerics.BitOperations.TrailingZeroCount(b);
            int fb = fives_64(b >> tb, out ulong g);
            if (a % g == 0)
            {
                int fa = fivesUpTo_128(a, 0, fb);
                int j = Math.Max(Math.Max(tb - System.Numerics.BitOperations.TrailingZeroCount(a), fb - fa), 0);
                if (j <= 19)
                {
                    ulong hi = mul64(a, p10lo(j), out ulong lo);
                    if (hi == 0)
                    {
                        int e = exp - j;
                        if (e >= -6176 && e <= 6111)
                        {
                            return fromUbd((long)(lo / b), ((long)e << 50) | signBit);
                        }
                    }
                }
            }
        }

        // The dividend scaled by 10^k, three words, with k such that the quotient has 34
        // digits: lt is 1 when the dividend's leading digits are below the divisor's once
        // both are aligned.
        ulong n0, n1, n2;
        int k;
        if (xhi == 0)
        {
            // One-word dividend: whichever coefficient is shorter is scaled by the
            // difference in digits, the other by 10^0.
            int e = db - digitLen_word(a);
            int ea = Math.Max(e, 0), eb = Math.Max(-e, 0);
            ulong ah = mul64(a, p10lo(ea), out ulong al);
            ulong bh = mul64(b, p10lo(eb), out ulong bl);
            sub64(al, bl, 0, out ulong lt);
            sub64(ah, bh, lt, out lt);
            k = 33 + e + (int)lt;
            ulong m = a;
            int p = k;
            if (k > 38)
            {
                // Past the last 128-bit power: a has at most digits(b) - 4 digits then, and
                // a * 10^(k - 38) fits one word.
                m = a * p10lo(k - 38);
                p = 38;
            }
            ulong h0 = mul64(m, p10lo(p), out n0);
            n2 = mul64(m, p10hi(p), out ulong l1);
            n1 = add64(h0, l1, 0, out ulong c);
            n2 += c;
        }
        else
        {
            // Two-word dividend: it is the longer by e >= 0 digits, and the divisor scaled
            // by 10^e still fits two words.
            int e = digitLen_int_128((long)a, (long)xhi) - db;
            ulong bh = mul64(b, p10lo(e), out ulong bl);
            bh += b * p10hi(e);
            sub64(a, bl, 0, out ulong lt);
            sub64(xhi, bh, lt, out lt);
            k = 33 - e + (int)lt;
            ulong t0 = p10lo(k), t1 = p10hi(k);
            ulong h00 = mul64(a, t0, out ulong l00);
            ulong h01 = mul64(a, t1, out ulong l01);
            ulong h10 = mul64(xhi, t0, out ulong l10);
            n0 = l00;
            n1 = add64(h00, l01, 0, out ulong c1);
            n1 = add64(n1, l10, 0, out ulong c2);
            n2 = h01 + h10 + xhi * t1 + c1 + c2;
        }
        ulong half = b >> 1;
        n0 = add64(n0, half, 0, out ulong cc);
        n1 = add64(n1, 0, cc, out cc);
        n2 += cc;

        // The quotient is below 2^113, so n2 < b: each step's quotient is one word.
        ulong q1, q0, rem;
        if ((b >> 32) == 0)
        {
            // 32 bits at a time: each partial dividend is below b * 2^32.
            ulong w = (n2 << 32) | (n1 >> 32);
            ulong qa = w / b;
            w = ((w - qa * b) << 32) | (n1 & 0xFFFF_FFFFUL);
            ulong qb = w / b;
            w = ((w - qb * b) << 32) | (n0 >> 32);
            q1 = (qa << 32) | qb;
            qa = w / b;
            w = ((w - qa * b) << 32) | (n0 & 0xFFFF_FFFFUL);
            qb = w / b;
            q0 = (qa << 32) | qb;
            rem = w - qb * b;
        }
        else
        {
            int s = System.Numerics.BitOperations.LeadingZeroCount(b);
            ulong dn = b << s;
            ulong v = vReciprocal_64_64_mgNewton(dn);
            quot64Rem64 st = divRem_q64r64_128x64x64_v_mg((long)((n2 << s) | shr64(n1, 64 - s)),
                                                          (long)((n1 << s) | shr64(n0, 64 - s)), (long)dn, (long)v);
            q1 = (ulong)st.quotDw0;
            st = divRem_q64r64_128x64x64_v_mg(st.remDw0, (long)(n0 << s), (long)dn, (long)v);
            q0 = (ulong)st.quotDw0;
            rem = (ulong)st.remDw0 >> s;
        }

        int e2 = exp - k;
        if (rem == half)
        {
            // Exact: the zeros the scale put in go, as far as the preferred exponent.
            // q * b = x * 10^k, so q has k - j trailing zeros to strip, with j the least
            // power for which b divides x * 10^j (see the one-word test above): one exact
            // division by 10^(k - j).
            int tb = System.Numerics.BitOperations.TrailingZeroCount(b);
            int fb = fives_64(b >> tb, out _);
            int tx = System.Numerics.BitOperations.TrailingZeroCount(a);
            if (a == 0)
            {
                tx = 64 + System.Numerics.BitOperations.TrailingZeroCount(xhi);
            }
            int j = Math.Max(Math.Max(tb - tx, fb - fivesUpTo_128(a, xhi, fb)), 0);
            q0 = divExactPow10_128(q0, q1, k - j, out q1);
            e2 = exp - j;
        }
        else if (rem == 0 && (b & 1) == 0)
        {
            q0 &= ~1UL; // a tie: the even neighbour
        }
        if ((q1 == p10hi(34) && q0 == p10lo(34)) || e2 < -6176 || e2 > 6111)
        {
            return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        return fromUbd((long)q0, ((long)e2 << 50) | signBit | (long)q1);
    }

    // divideSlow_tte is what d128_divide_tte's one-word path does not take. A two-word
    // divisor (20 to 34 digits) with finite nonzero operands has the same scale, bias and
    // reading of the remainder as the one-word path, with the division as two
    // Moller-Granlund 3-by-2 steps (Alg. 5). Everything else goes to
    // d128_divide_rnd_ctxnull. It is a function of its own, reached from the one-word
    // path's fallback, as in every port (in Go the other placements slowed the one-word
    // bands).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 divideSlow_tte(d128 x, d128 y)
    {
        // csharp-bid: only plain canonical finite operands take the kernel, in UBD form.
        if (!admit(x) || !admit(y))
        {
            return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        long xUh = ubdHi(x.bidHi64), yUh = ubdHi(y.bidHi64);
        ulong a = (ulong)x.bidLo64, xhi = (ulong)(xUh & TTE_HI49);
        ulong b = (ulong)y.bidLo64, yhi = (ulong)(yUh & TTE_HI49);
        if (yhi == 0 || (a | xhi) == 0)
        {
            return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        long signBit = (xUh ^ yUh) & (1L << 49);
        int exp = (int)(xUh >> 50) - (int)(yUh >> 50);
        int dx = digitLen_u128(a, xhi), dy = digitLen_u128(b, yhi);
        // lt is 1 when x's leading digits are below y's once aligned: the shorter
        // coefficient is scaled by the difference, the other by 10^0.
        int e = dy - dx;
        int ex = Math.Max(e, 0), ey = Math.Max(-e, 0);
        ulong xh = mul64(a, p10lo(ex), out ulong xl);
        xh += a * p10hi(ex) + xhi * p10lo(ex);
        ulong yh = mul64(b, p10lo(ey), out ulong yl);
        yh += b * p10hi(ey) + yhi * p10lo(ey);
        sub64(xl, yl, 0, out ulong lt);
        sub64(xh, yh, lt, out lt);
        int k = 33 + e + (int)lt;

        // n = x * 10^k, four words. Past the last 128-bit power, x takes the excess first: it
        // has at most dy - 4 digits then, so the product still fits two words.
        ulong ml = a, mh = xhi;
        int kt = k;
        if (k > 38)
        {
            mh = mul64(a, p10lo(k - 38), out ml);
            mh += a * p10hi(k - 38) + xhi * p10lo(k - 38);
            kt = 38;
        }
        ulong t0 = p10lo(kt), t1 = p10hi(kt);
        ulong h00 = mul64(ml, t0, out ulong n0);
        ulong h01 = mul64(ml, t1, out ulong l01);
        ulong h10 = mul64(mh, t0, out ulong l10);
        ulong h11 = mul64(mh, t1, out ulong l11);
        ulong n1 = add64(h00, l01, 0, out ulong c1);
        n1 = add64(n1, l10, 0, out ulong c2);
        ulong n2 = add64(h01, h10, c1, out c1);
        n2 = add64(n2, l11, c2, out c2);
        ulong n3 = h11 + c1 + c2;

        // Biased by half the divisor.
        ulong hl = (b >> 1) | (yhi << 63), hh = yhi >> 1;
        n0 = add64(n0, hl, 0, out ulong c);
        n1 = add64(n1, hh, c, out c);
        n2 = add64(n2, 0, c, out c);
        n3 += c;

        // Normalized: the divisor's top bit set (s >= 15, since yhi < 2^49), the dividend
        // shifted with it. The quotient is below 2^113, so the first step's quotient word is
        // below 2^49 and its precondition (n2:n1) < (v1:v0) holds.
        int s = System.Numerics.BitOperations.LeadingZeroCount(yhi);
        int rs = 64 - s;
        ulong v1 = (yhi << s) | (b >> rs), v0 = b << s;
        ulong vv = vReciprocal_64_128_mgNewton(v1, v0);
        quot64Rem128 st = divRem_q64r128_192x128x64_v_mg((long)((n3 << s) | (n2 >> rs)),
                                                         (long)((n2 << s) | (n1 >> rs)),
                                                         (long)((n1 << s) | (n0 >> rs)),
                                                         (long)v1, (long)v0, (long)vv);
        ulong q1 = (ulong)st.quotDw0;
        st = divRem_q64r128_192x128x64_v_mg(st.remDw1, st.remDw0, (long)(n0 << s), (long)v1, (long)v0, (long)vv);
        ulong q0 = (ulong)st.quotDw0;
        ulong r0 = (ulong)st.remDw0, r1 = (ulong)st.remDw1;
        ulong remLo = (r0 >> s) | (r1 << rs), remHi = r1 >> s;
        int e2 = exp - k;
        if (remLo == hl && remHi == hh)
        {
            // Exact: q * y = x * 10^k, so q has k - j trailing zeros to strip, j the least
            // power for which y divides x * 10^j.
            int ty = System.Numerics.BitOperations.TrailingZeroCount(b);
            if (b == 0)
            {
                ty = 64 + System.Numerics.BitOperations.TrailingZeroCount(yhi);
            }
            int tx = System.Numerics.BitOperations.TrailingZeroCount(a);
            if (a == 0)
            {
                tx = 64 + System.Numerics.BitOperations.TrailingZeroCount(xhi);
            }
            ulong yol = (b >> (ty & 63)) | shl64(yhi, 64 - (ty & 63));
            ulong yoh = yhi >> (ty & 63);
            if (ty >= 64)
            {
                yol = yhi >> (ty - 64);
                yoh = 0;
            }
            int fy = fivesUpTo_128(yol, yoh, 64);
            int j = Math.Max(Math.Max(ty - tx, fy - fivesUpTo_128(a, xhi, fy)), 0);
            q0 = divExactPow10_128(q0, q1, k - j, out q1);
            e2 = exp - j;
        }
        else if ((remLo | remHi) == 0 && (b & 1) == 0)
        {
            q0 &= ~1UL; // a tie: the even neighbour
        }
        if ((q1 == p10hi(34) && q0 == p10lo(34)) || e2 < -6176 || e2 > 6111)
        {
            return d128_divide_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        return fromUbd((long)q0, ((long)e2 << 50) | signBit | (long)q1);
    }

    // digitLen_word is the number of decimal digits of c (0 for 0): the estimate from the
    // bit length is the count or one short, and it is short exactly when c - 10^t does not
    // borrow.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int digitLen_word(ulong c)
    {
        int t = (bitLen_u64(c) * 1233) >> 12;
        sub64(c, p10lo(t), 0, out ulong b);
        return t + 1 - (int)b;
    }

    // fives_64 returns how many times 5 divides n (n != 0) and n without those factors in
    // rest. n is a multiple of 5 exactly when n times the inverse of 5 modulo 2^64 is at
    // most floor((2^64 - 1) / 5), and that product is then n / 5.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int fives_64(ulong n, out ulong rest)
    {
        int c = 0;
        while (true)
        {
            ulong m = n * 0xCCCC_CCCC_CCCC_CCCDUL;
            if (m > 0x3333_3333_3333_3333UL)
            {
                rest = n;
                return c;
            }
            n = m;
            c = c + 1;
        }
    }

    // fivesUpTo_128 returns how many times 5 divides (hi:lo), which is not zero, up to
    // limit: the 128-bit form of fives_64's test.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int fivesUpTo_128(ulong lo, ulong hi, int limit)
    {
        int c = 0;
        while (c < limit)
        {
            // m = (hi:lo) * (2^128 inverse of 5), modulo 2^128.
            ulong mh = mul64(lo, 0xCCCC_CCCC_CCCC_CCCDUL, out ulong ml);
            mh += lo * 0xCCCC_CCCC_CCCC_CCCCUL + hi * 0xCCCC_CCCC_CCCC_CCCDUL;
            if (mh > 0x3333_3333_3333_3333UL || (mh == 0x3333_3333_3333_3333UL && ml > 0x3333_3333_3333_3333UL))
            {
                return c;
            }
            lo = ml;
            hi = mh;
            c = c + 1;
        }
        return c;
    }

    // INV5POW_128[(s<<1)+0..1] is the inverse of 5^s modulo 2^128, lo/hi dwords, for s in
    // [0, 34]; the rest is padding for the index mask.
    private static readonly ulong[] INV5POW_128 = new ulong[128]
    {
        0x0000000000000001UL, 0x0000000000000000UL, 0xCCCCCCCCCCCCCCCDUL, 0xCCCCCCCCCCCCCCCCUL,
        0x8F5C28F5C28F5C29UL, 0x28F5C28F5C28F5C2UL, 0x1CAC083126E978D5UL, 0x6E978D4FDF3B645AUL,
        0xD288CE703AFB7E91UL, 0x495182A9930BE0DEUL, 0x5D4E8FB00BCBE61DUL, 0xDB76B3BB83CF2CF9UL,
        0x790FB65668C26139UL, 0xC57E23F24D8FD5CBUL, 0xE5032477AE8D46A5UL, 0xC1193A63A91CC45BUL,
        0xC767074B22E90E21UL, 0xF36B7213EE9F5A78UL, 0x8E47CE423A2E9C6DUL, 0x97157D372FB9787EUL,
        0x4FA7F60D3ED61F49UL, 0x516AB2A4A3251819UL, 0x0FEE64690C913975UL, 0x76AEF08753D43805UL,
        0x3662E0E1CF503EB1UL, 0xB156301B10C40B34UL, 0xA47A2CF9F6433FBDUL, 0x2377A3389CF4023DUL,
        0x54186F653140A659UL, 0x0717ED71B8FD9A0CUL, 0x7738164770402145UL, 0xCE37FC49F1CC5202UL,
        0xE4A4D1417CD9A041UL, 0xF60B3275305C1066UL, 0xC75429D9E5C5200DUL, 0x6468A3B109AC0347UL,
        0xC1773B91FAC10669UL, 0xE0E1BA569B88CD74UL, 0x26B172506559CE15UL, 0x93605877B8B4F5E4UL,
        0xD489E3A9ADDEC2D1UL, 0x83E011B18B576460UL, 0x90E860BB892C8D5DUL, 0x4D9336BD1BDE4746UL,
        0x502E79BF1B6F4F79UL, 0xDC50A48C38C60E41UL, 0xDCD618596BE30FE5UL, 0x9276874F3E8E02D9UL,
        0x2C2AD1AB7BFA3661UL, 0xEA17B4A972E933C5UL, 0x08D55D224BFED7ADUL, 0xFB9E575516FB70C1UL,
        0x01C445D3A8CC9189UL, 0x658611776AFF168DUL, 0xCD27412A54F5B6B5UL, 0xE11AD04B156637B5UL,
        0x8F6E403BAA978AF1UL, 0xF9D229A89DE13E57UL, 0xE97C733F221E4EFDUL, 0x31F6D521B92D0C77UL,
        0x2EB27D7306D2DC99UL, 0xA397C439F1D5CF4BUL, 0x6FBD4C4A34909285UL, 0xED84C0D863912975UL,
        0x16590F420A835081UL, 0x62B42691AD836EB1UL, 0x9E11CFDA021A434DUL, 0x46F0D483891A4956UL,
        0xB936C32B9A0540A9UL, 0xA7C9C41A4E9EDB77UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
    };

    // divExactPow10_128 returns (hi:lo) / 10^s for a quotient known to be exact, s in
    // [0, 34]: the low word, the high in qhi. The factor 2^s is a shift, and the factor
    // 5^s a multiply by its inverse modulo 2^128.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong divExactPow10_128(ulong lo, ulong hi, int s, out ulong qhi)
    {
        lo = shr64(lo, s) | shl64(hi, 64 - s);
        hi = shr64(hi, s);
        ulong i0 = INV5POW_128[(s << 1) & 127];
        ulong i1 = INV5POW_128[((s << 1) | 1) & 127];
        qhi = mul64(lo, i0, out ulong ql);
        qhi += lo * i1 + hi * i0;
        return ql;
    }

    public static d128 d128_divide_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_divide_rnd_ctxnull(x, y, rnd, null);
    }

    public static d128 d128_divide_ctx(d128 x, d128 y, context ctx)
    {
        return d128_divide_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Cold entry: non-canonical, special, zero, and out-of-window cases.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_divide_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Classify at entry (work order §2): the fast gate consumed only
        // provably-canonical operands, so the full ingress classification
        // happens here.
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        bool resultSign = d128_signFlag(x) != d128_signFlag(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return divFnzFnz_rnd_ctx(x, y, resultSign, rounding, ctxnull);
            }
            if (d128_isZER(x) && d128_isZER(y))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO, d128.D128_QNAN0);
            }
            if (d128_isZER(x))
            {
                return d128_zero(resultSign, d128_qExp(x) - d128_qExp(y));
            }
            return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isINF(x) && d128_isINF(y))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF, d128.D128_QNAN0);
        }
        if (d128_isINF(y))
        {
            return d128_zero(resultSign, -6176);
        }
        return d128_infinity(resultSign);
    }

    // divideInteger never rounds: trunc(x/y) is exact (or NaN/Inf).

    // divideInteger never rounds -- `trunc(x/y)` is exact (or NaN/Inf), so there
    // is no `_rnd`/`_tte` rung. `_ctxnull` is the general body; `_ctx` forwards
    // with a flag sink, and the bare form forwards with none. Mirrors remainder.
    public static d128 d128_divideInteger(d128 x, d128 y)
    {
        return d128_divideInteger_ctxnull(x, y, null);
    }

    public static d128 d128_divideInteger_ctx(d128 x, d128 y, context ctx)
    {
        return d128_divideInteger_ctxnull(x, y, ctx);
    }

    public static d128 d128_divide_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_divide_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // Fast entry: both operands in the Section 3.2 window with coefficients below
        // 2^112 and nonzero go straight to the FNZ/FNZ core on their raw bits;
        // everything else tail-calls the cold slow entry. The window is
        // placement-unconstrained for divide -- quotient exponents SUBTRACT, so the
        // placement constant cancels -- and the shared mul-window constants are reused
        // unchanged. The gate proves canonicality: in-window excludes specials and Case
        // B (their E prefix sits far above any 4096-wide finite window), and the hi49
        // fold excludes Case A (10^34 > 2^112), so the slow entry's classifier preamble
        // is not needed here. Canonical coefficients in [2^112, 10^34) route slow by
        // design -- same conservative trade the mul window gate makes.
        long windowOr = d128_qExpWindowOffset(d128_qExpAndSignBit(x)) |
            d128_qExpWindowOffset(d128_qExpAndSignBit(y));
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if ((ushr_64_64(xHi49 | yHi49, 48) | ushr_64_64(windowOr, 12)) == 0)
        {
            if ((d128_rawLo64(x) | xHi49) != 0 && (d128_rawLo64(y) | yHi49) != 0)
            {
                bool fastSign = d128_signFlag(x) != d128_signFlag(y);
                return divFnzFnz_rnd_ctx(x, y, fastSign, rounding, ctxnull);
            }
        }
        return d128_divide_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Remainder never rounds: |r| < |y| (trunc) or |r| <= |y|/2 (near), exact or NaN.

    public static d128 d128_remainderTrunc(d128 x, d128 y)
    {
        return d128_remainderTrunc_ctxnull(x, y, null);
    }

    public static d128 d128_remainderTrunc_ctx(d128 x, d128 y, context ctx)
    {
        return d128_remainderTrunc_ctxnull(x, y, ctx);
    }

    public static d128 d128_remainderTrunc_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return remainderTruncFnzFnz(x, y);
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        return x;
    }

    public static d128 d128_remainderNear(d128 x, d128 y)
    {
        return d128_remainderNear_ctxnull(x, y, null);
    }

    public static d128 d128_remainderNear_ctx(d128 x, d128 y, context ctx)
    {
        return d128_remainderNear_ctxnull(x, y, ctx);
    }

    public static d128 d128_remainderNear_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return remainderNearFnzFnz(x, y);
            }
            if (d128_isZER(x) && d128_isNotZER(y))
            {
                return d128_zero(d128_signFlag(x), Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_BY_ZERO_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        if (d128_isINF(x))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_INF_NUMERATOR_IN_REMAINDER_OP, d128.D128_QNAN0);
        }
        return x;
    }

    public static d128 d128_divideInteger_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            if (d128_isNotZER(x) && d128_isNotZER(y))
            {
                return divIntFnzFnz_rnd_ctx(x, y, ctxnull);
            }
            bool resultSign = d128_signFlag(x) != d128_signFlag(y);
            if (d128_isZER(x) && d128_isZER(y))
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_ZERO_BY_ZERO, d128.D128_QNAN0);
            }
            if (d128_isZER(x))
            {
                return d128_zero(resultSign, 0);
            }
            return ctxSignalDivByZero_ctxnull(ctxnull, resultSign);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool resultSign2 = d128_signFlag(x) != d128_signFlag(y);
        verify("", d128_isINF(x) || d128_isINF(y));
        if (d128_isINF(x) && d128_isINF(y))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INF_BY_INF, d128.D128_QNAN0);
        }
        if (d128_isINF(x))
        {
            return d128_infinity(resultSign2);
        }
        return d128_zero(resultSign2, 0);
    }

    private static d128 divFnzFnz_rnd_ctx(d128 x, d128 y, bool resultSign, Round rounding, context? ctxnull)
    {
        // Power-of-ten divisor fast path (PT). When y is a power of ten,
        // x / y = Cx * 10^(qExp(x) - qExp(y) - m) is exact and coefficient-preserving
        // (m = digitLen(y) - 1), so skip the dividend scale + 256/128 divide and reuse
        // the exact trailing-zero strip + finalize. "Divisor coefficient is a power of ten"
        // is cohort-invariant, so one dword compare detects every representation of y.
        int m = d128_digitLen(y) - 1;
        U128 yCoeff = d128_u128(y);
        int qPreferred = d128_qExp(x) - d128_qExp(y);
        if (yCoeff.dw0 == pow10_128_dw0(m) && yCoeff.dw1 == pow10_128_dw1(m))
        {
            return divPow10Divisor_rnd_ctx(x, resultSign, qPreferred, m, rounding, ctxnull);
        }

        // Quotient-first path for a CD-width divisor (digitLen(y) <= 4, so m <= 3; ET is
        // drawn at CD width too): integer-divide the coefficients, then fill the fractional
        // digits from the remainder only. The dividend stays 128 bits in the integer step,
        // and an exact quotient (R0 == 0) terminates with no rounding and no strip. Wider
        // divisors (WD/XD) keep the scaled-numerator divide below: there the extra integer
        // divide is pure overhead (the result is rarely exact and the fractional divide is
        // no cheaper). A sub-unit quotient (xCoeff < yCoeff) also falls through.
        if (m <= 3)
        {
            U128 xCoeff = d128_u128(x);
            quot128Rem64 qr = divRem_q128r64_128x64(xCoeff.dw0, xCoeff.dw1, yCoeff.dw0);
            if (!isZero_bool_128(qr.quotDw0, qr.quotDw1))
            {
                return divQuotientFirstFinish_rnd_ctx(qr, yCoeff.dw0, resultSign, qPreferred, rounding, ctxnull);
            }
        }

        int digitLenDelta = d128_digitLen(x) - (m + 1);
        int numeratorScale = 34 - digitLenDelta;
        verify("", numeratorScale > 0);

        U256 scaledNumerator = mulPow10_256_128(d128_coeffLo64(x), d128_hi49(x), numeratorScale);
        quot128Residue qr2 = u256DivResidue_128(scaledNumerator, yCoeff);
        U128 coefficient = U128Arith.fromLoHi_128_64x64(qr2.quotDw0, qr2.quotDw1);
        Residue res = qr2.residue;

        int qZ = qPreferred - numeratorScale;

        if (res == Residue.EXACT && qZ < qPreferred)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, qPreferred - qZ);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, res, rounding, ctxnull);
    }

    // PT fast path: divide by a power of ten (value 10^(m + qExp(y))).
    // The result is exact and keeps the dividend's coefficient: `Cx * 10^(qPreferred - m)`,
    // where `qPreferred = qExp(x) - qExp(y)`. As in the general exact case, the natural
    // exponent sits `m` below the preferred exponent, so strip up to `m` trailing zeros
    // from `Cx` back toward it (no-op when `Cx` has none), then let `finalize` apply the
    // usual range/clamp/subnormal handling. Never rounds.
    private static d128 divPow10Divisor_rnd_ctx(d128 x, bool resultSign, int qPreferred, int m, Round rounding, context? ctxnull)
    {
        int qZ = qPreferred - m;
        U128 coefficient = d128_u128(x);
        if (m > 0)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, m);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, Residue.EXACT, rounding, ctxnull);
    }

    private static d128 divIntFnzFnz_rnd_ctx(d128 x, d128 y, context? ctxnull)
    {
        d128 q1 = d128_divide_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, null); // quiet
        verify("", d128_isFIN(q1));
        d128 q2 = d128_roundToIntegralTowardZeroSignalInexact_ctxnull(q1, null);
        verify("", d128_isFIN(q2));
        int q2Q = d128_qExp(q2);
        verify("", q2Q >= 0);
        if (q2Q == 0)
        {
            return q2;
        }
        if (d128_isZER(q2))
        {
            return d128_zero(d128_signFlag(q2), 0);
        }
        int zQ = q2Q;
        int headroom = 34 - d128_digitLen(q2);
        if (headroom < zQ)
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_DIV_INT_OVERFLOWS_COEFFICIENT, d128.D128_QNAN0);
        }
        bool sign = d128_signFlag(q2);
        U128 scaled = mulPow10_128_128(d128_coeffLo64(q2), d128_hi49(q2), zQ);
        return d128.decimalFNZ_128(sign, 0, scaled.dw0, scaled.dw1);
    }

    // RemainderExactWorkOrder.md §2. Both remainders are exact for every finite
    // non-zero x and y, however large the quotient x/y (IEEE 754-2019 §5.3.1).
    // Everything happens on coefficients at the common exponent
    // e = min(qExp(x), qExp(y)):
    //
    //   X = |x|'s coefficient at e,  h = |y|'s coefficient at e,  r2 = X mod 2h
    //
    // r2 gives both the truncated remainder (r2 or r2 - h) and the parity of the
    // truncated quotient (odd iff r2 >= h), which remainderNear needs for ties.
    // When qExp(x) > qExp(y), X = xCoeff * 10^k is never formed: r2 = xCoeff * (10^k mod 2h)
    // mod 2h. No quotient is ever formed, and the result's coefficient is below h
    // (or below xCoeff when qExp(x) < qExp(y)), so it always fits 34 digits at e.
    // Signs are applied last: the result takes the sign of x, or its negation
    // when remainderNear rounds the quotient away from zero.

    // Whether qExp(x) < qExp(y) and the digit lengths alone show |y| > 2|x|:
    // both quotients are 0 and both remainders are x itself.
    private static bool remQuotientIsZero(d128 x, d128 y)
    {
        int d = d128.d128_qExp(y) - d128.d128_qExp(x);
        return (d > 0) && (d128.d128_digitLen(y) + d > d128.d128_digitLen(x) + 1);
    }

    // h: |y|'s coefficient at e = min(qExp(x), qExp(y)). Below 10^35 once
    // remQuotientIsZero has been ruled out.
    private static U128 remDivisorAtMinExp(d128 x, d128 y)
    {
        int d = d128.d128_qExp(y) - d128.d128_qExp(x);
        if (d <= 0)
        {
            return d128.d128_u128(y);
        }
        verify("", d <= 34);
        return mulPow10_128_128(d128_coeffLo64(y), d128.d128_hi49(y), d);
    }

    // a mod m.
    private static U128 remMod(U128 a, U128 m)
    {
        quot128Rem128 qr = u256DivRem_128(new U256(a.dw0, a.dw1, 0L, 0L), m);
        return U128Arith.fromLoHi_128_64x64(qr.remDw0, qr.remDw1);
    }

    // (a * b) mod m. The caller guarantees a * b / m < 2^128 (the u256DivRem_128
    // contract): here always a < 2^128 and b < m, or a, b < m.
    private static U128 remMulMod(U128 a, U128 b, U128 m)
    {
        U256 p = mul_256_128x128(a.dw0, a.dw1, b.dw0, b.dw1);
        quot128Rem128 qr = u256DivRem_128(p, m);
        return U128Arith.fromLoHi_128_64x64(qr.remDw0, qr.remDw1);
    }

    // 10^k mod m, k in 1...12287, m >= 2. k <= 38 reads the table; larger k
    // runs left-to-right over 5-bit windows of k: acc <- acc^32 * 10^w mod m.
    // Each squaring has acc < m, and each window multiply has 10^w < 2^103, so
    // every quotient stays below 2^128.
    private static U128 remPow10Mod(int k, U128 m)
    {
        if (k <= 38)
        {
            return remMod(pow10U128(k), m);
        }
        int shift = 0;
        while ((k >> shift) > 31)
        {
            shift += 5;
        }
        U128 acc = remMod(pow10U128(k >> shift), m);
        while (shift > 0)
        {
            shift -= 5;
            int i = 0;
            while (i < 5)
            {
                acc = remMulMod(acc, acc, m);
                i += 1;
            }
            int w = (k >> shift) & 31;
            if (w != 0)
            {
                acc = remMulMod(pow10U128(w), acc, m);
            }
        }
        return acc;
    }

    // r2 = X mod 2h, X = |x|'s coefficient at e = min(qExp(x), qExp(y)).
    private static U128 remCoeffMod2H(d128 x, d128 y, U128 h)
    {
        U128 m = shl_128_128(h.dw0, h.dw1, 1);
        int k = d128.d128_qExp(x) - d128.d128_qExp(y);
        if (k <= 0)
        {
            return remMod(d128.d128_u128(x), m);
        }
        return remMulMod(d128.d128_u128(x), remPow10Mod(k, m), m);
    }

    // The finite result sign * r * 10^e; a zero r gives a zero of that sign.
    private static d128 remResult(bool sign, int e, U128 r)
    {
        if (isZero_bool_128(r.dw0, r.dw1))
        {
            return d128.d128_zero(sign, e);
        }
        return d128.decimalFNZ_128(sign, e, r.dw0, r.dw1);
    }

    // x - trunc(x/y) * y, exact.
    private static d128 remainderTruncFnzFnz(d128 x, d128 y)
    {
        if (remQuotientIsZero(x, y))
        {
            return x;
        }
        U128 h = remDivisorAtMinExp(x, y);
        U128 r2 = remCoeffMod2H(x, y, h);
        int e = Math.Min(d128.d128_qExp(x), d128.d128_qExp(y));
        if (cmp_int_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) >= 0)
        {
            return remResult(d128.d128_signFlag(x), e, sub_128_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1));
        }
        return remResult(d128.d128_signFlag(x), e, r2);
    }

    // x - n * y, n = x/y rounded to the nearest integer, ties to even; exact.
    private static d128 remainderNearFnzFnz(d128 x, d128 y)
    {
        if (remQuotientIsZero(x, y))
        {
            return x;
        }
        U128 h = remDivisorAtMinExp(x, y);
        U128 r2 = remCoeffMod2H(x, y, h);
        int e = Math.Min(d128.d128_qExp(x), d128.d128_qExp(y));
        bool truncIsOdd = (cmp_int_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) >= 0);
        U128 r = (truncIsOdd) ? sub_128_128x128(r2.dw0, r2.dw1, h.dw0, h.dw1) : r2;
        // Round the quotient away from zero when r > h/2, or r == h/2 and the
        // truncated quotient is odd: the remainder becomes -(h - r), 0 < h - r < h.
        U128 twoR = shl_128_128(r.dw0, r.dw1, 1);
        int cmp = cmp_int_128x128(twoR.dw0, twoR.dw1, h.dw0, h.dw1);
        if ((cmp > 0) || ((cmp == 0) && truncIsOdd))
        {
            bool sign = !d128.d128_signFlag(x);
            U128 hr = sub_128_128x128(h.dw0, h.dw1, r.dw0, r.dw1);
            return d128.decimalFNZ_128(sign, e, hr.dw0, hr.dw1);
        }
        return remResult(d128.d128_signFlag(x), e, r);
    }

    private static d128 divQuotientFirstFinish_rnd_ctx(quot128Rem64 qr, long yCoeffDw0, bool resultSign, int qPreferred, Round rounding, context? ctxnull)
    {
        // Exact: qI is already at the preferred exponent -- no strip, no fraction.
        if (qr.remDw0 == 0)
        {
            return finalize_128_ctxnull(resultSign, qPreferred, U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), Residue.EXACT, rounding, ctxnull);
        }

        int qILen = digitLen_int_128(qr.quotDw0, qr.quotDw1);
        int fracScale = 34 - qILen;
        if (fracScale == 0)
        {
            // qI fills all 34 digits (yCoeffDw0 is a single digit), so R0 < yCoeffDw0 <= 9 -- within the
            // 64-bit residue classifier's range. The integer remainder is the whole residue.
            Residue res = residueFromRemainderDivisor_64(qr.remDw0, yCoeffDw0);
            return finalize_128_ctxnull(resultSign, qPreferred, U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1), res, rounding, ctxnull);
        }

        // Fractional digits from the remainder only: (R0 * 10^fracScale) / yCoeffDw0.
        U256 scaledRemainder = mulPow10_256_128(qr.remDw0, 0, fracScale);
        quot128Residue frac = u256DivResidue_128(scaledRemainder, U128Arith.fromLoHi_128_64x64(yCoeffDw0, 0));
        U128 qIscaled = mulPow10_128_128(qr.quotDw0, qr.quotDw1, fracScale);
        U128 coefficient = add_128_128x128(qIscaled.dw0, qIscaled.dw1, frac.quotDw0, frac.quotDw1);
        int qZ = qPreferred - fracScale;
        // A terminating fraction (remF == 0) is exact but fracScale digits below the preferred
        // exponent with trailing zeros -- strip them back toward preferred (capped at fracScale).
        if (frac.residue == Residue.EXACT)
        {
            stripped128StripCount ss = strip_s128sc_128(coefficient.dw0, coefficient.dw1, fracScale);
            coefficient = U128Arith.fromLoHi_128_64x64(ss.strippedDw0, ss.strippedDw1);
            qZ += (int)ss.stripCount;
        }
        return finalize_128_ctxnull(resultSign, qZ, coefficient, frac.residue, rounding, ctxnull);
    }
}

// The reciprocals of 10^j, j in [1, 76], for the ties-to-even roundings that divide a
// wide value by a power of ten in one multiply (d128_multiply_tte, d128_add_tte,
// d128_fma_tte; GoUbdKernelGapWorkOrder.md L1, L5, FMA).
//
// The division by d = 10^j (1 <= j <= 76) is by a reciprocal. With l = bitLen(d) - 1,
// s = max(l - 6, 0) and m = floor(2^(128+s) / d), for a dividend p < d * 2^120 and
// a = floor(p / 2^s), the estimate qe = floor(a * m / 2^128) is q = floor(p / d) or
// q - 1:
//   - a < 2^127: for s = l - 6, a < d * 2^(120-s) < 2^(l+1+120-l+6); for s = 0,
//     d <= 100 < 2^7 and a = p < 2^127.
//   - m < 2^125, since m <= 2^(128+s) / 2^l.
//   - qe <= p / d, since a <= p / 2^s and m <= 2^(128+s) / d.
//   - p / d - a * m / 2^128 < (a + m + 1) / 2^128 < 1, so q < qe + 2.
// For j <= 34 the remainder p - qe * d is in [0, 2d), below 2^128 (2 * 10^34 < 2^115),
// so it is exact from the low 128 bits alone, and one comparison with d corrects qe.
// Past j = 34 (divRemPow10_256) the divisor and the remainder take four words; the
// bound on m and the proof are unchanged. The quotients here are below
// 10^34 + 1 < 2^120, inside the bound.
//
// The helpers are AggressiveInlining: Go writes them into their callers by hand (its
// inliner stops at cost 80); C# keeps them shared (WorkOrder section 5). mul64 / add64
// / sub64 are Go's bits.Mul64 / Add64 / Sub64, so the ties-to-even kernels read as the
// Go reference does; shl64 / shr64 give 0 for a shift by 64, as Go's shifts do (C#'s
// mask the count).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class FinalizeTte
{
    // csharp-bid: the kernels are the UBD-form ports' (C#, decimal128-csharp), run on a
    // UBD-form high word [qExp:14 | sign:1 | coeffHi:49] decoded from an admitted operand.
    // An operand is admitted when it is a plain canonical finite: not the 11-steering
    // form (specials and the large-coefficient encoding, which is non-canonical) and a
    // coefficient below 10^34 (a non-canonical one is a zero, IEEE 754-2019 3.5.2).
    // Everything else goes to the general path with the operands as given.
    internal const long TTE_HI49 = (1L << 49) - 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool admit(d128 x)
    {
        ulong h = (ulong)x.bidHi64;
        ulong c1 = h & (ulong)TTE_HI49;
        return ((h >> 61) & 3) != 3
            && (c1 < (ulong)pow10_128_dw1(34) || (c1 == (ulong)pow10_128_dw1(34) && (ulong)x.bidLo64 < (ulong)pow10_128_dw0(34)));
    }

    /// <summary>The UBD-form high word of an admitted operand's BID high word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long ubdHi(long bidHi)
    {
        long e = (long)(((ulong)bidHi >> 49) & 0x3FFF) - 6176;
        return (e << 50) | ((long)((ulong)bidHi >> 63) << 49) | (bidHi & TTE_HI49);
    }

    /// <summary>The BID128 value of a UBD-form result (lo, uh), uh's exponent in range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 fromUbd(long lo, long uh)
    {
        return new d128(lo, (((uh >> 49) & 1) << 63) | (((uh >> 50) + 6176) << 49) | (uh & TTE_HI49));
    }

    // RECIP10_128_M[(j<<1)+0..1] is m = floor(2^(128+s) / 10^j), lo/hi dwords, for j in
    // [1, 76]; RECIP10_128_S[j] is its s. Index 0 and the padding are unused; every index
    // is masked, so each read is provably in bounds.
    internal static readonly ulong[] RECIP10_128_M = new ulong[256]
    {
        0x0000000000000000UL, 0x0000000000000000UL, 0x9999999999999999UL, 0x1999999999999999UL,
        0x28F5C28F5C28F5C2UL, 0x028F5C28F5C28F5CUL, 0xED916872B020C49BUL, 0x020C49BA5E353F7CUL,
        0xAF4F0D844D013A92UL, 0x0346DC5D63886594UL, 0x8C3F3E0370CDC875UL, 0x029F16B11C6D1E10UL,
        0xD698FE69270B06C4UL, 0x0218DEF416BDB1A6UL, 0xF0F4CA41D811A46DUL, 0x035AFE535795E90AUL,
        0xF3F70834ACDAE9F0UL, 0x02AF31DC4611873BUL, 0x5CC5A02A23E254C0UL, 0x0225C17D04DAD296UL,
        0xFAD5CD10396A2134UL, 0x036F9BFB3AF7B756UL, 0xFBDE3DA69454E75DUL, 0x02BFAFFC2F2C92ABUL,
        0x2FE4FE1EDD10B917UL, 0x0232F33025BD4223UL, 0x4CA19697C81AC1BEUL, 0x0384B84D092ED038UL,
        0x3D4E1213067BCE32UL, 0x02D09370D4257360UL, 0x643E74DC052FD828UL, 0x024075F3DCEAC2B3UL,
        0x6D30BAF9A1E626A6UL, 0x039A5652FB113785UL, 0x2426FBFAE7EB521FUL, 0x02E1DEA8C8DA92D1UL,
        0x1CEBFCC8B9890E7FUL, 0x024E4BBA3A487574UL, 0x94ACC7A78F41B0CBUL, 0x03B07929F6DA5586UL,
        0xAA23D2EC729AF3D6UL, 0x02F394219248446BUL, 0xBB4FDBF05BAF2978UL, 0x025C768141D369EFUL,
        0xC54C931A2C4B758CUL, 0x03C7240202EBDCB2UL, 0x9DD6DC14F03C5E0AUL, 0x0305B66802564A28UL,
        0x4B1249AA59C9E4D5UL, 0x026AF8533511D4EDUL, 0x44EA0F76F60FD488UL, 0x03DE5A1EBB4FBB15UL,
        0x6A54D92BF80CAA06UL, 0x0318481895D96277UL, 0x21DD7A89933D54D1UL, 0x0279D346DE4781F9UL,
        0x362F2A75B862214FUL, 0x03F61ED7CA0C0328UL, 0xF825BB91604E810CUL, 0x032B4BDFD4D668ECUL,
        0xC684960DE6A5340AUL, 0x0289097FDD7853F0UL, 0xD203AB3E521DC33BUL, 0x02073ACCB12D0FF3UL,
        0xE99F7863B696052BUL, 0x033EC47AB514E652UL, 0x87B2C6B62BAB3756UL, 0x02989D2EF743EB75UL,
        0xD2F56BC4EFBC2C44UL, 0x0213B0F25F69892AUL, 0x1E55793B192D13A1UL, 0x0352B4B6FF0F41DEUL,
        0x4B77942F475742E7UL, 0x02A8909265A5CE4BUL, 0xD5F9435905DF68B9UL, 0x022073A8515171D5UL,
        0x565B9EF4D6324128UL, 0x03671F73B54F1C89UL, 0xDEAFB25D78283420UL, 0x02B8E5F62AA5B06DUL,
        0x188C8EB12CECF680UL, 0x022D84C4EEEAF38BUL, 0x8DADB11B7B14BD9AUL, 0x037C07A17E44B8DEUL,
        0x7157C0E2C8DD647BUL, 0x02C99FB46503C718UL, 0x8DDFCD823A4AB6C9UL, 0x023AE629EA696C13UL,
        0x1632E269F6DDF141UL, 0x0391704310A8ACECUL, 0x44F581EE5F17F434UL, 0x02DAC035A6ED5723UL,
        0x372ACE584C1329C3UL, 0x024899C4858AAC1CUL, 0xBEAAE3C079B842D2UL, 0x03A75C6DA27779C6UL,
        0x6555830061603575UL, 0x02EC49F14EC5FB05UL, 0xB7779C004DE6912AUL, 0x0256A18DD89E626AUL,
        0xF258F99A163DB511UL, 0x03BDCF495A9703DDUL, 0x5B7A614811CAF740UL, 0x02FE3F6DE212697EUL,
        0xAF951AA00E3BF900UL, 0x0264FF8B1B41EDFEUL, 0x7F54F7667D2CC19AUL, 0x03D4CC11C5364997UL,
        0x32AA5F8530F09AE2UL, 0x0310A3416A91D479UL, 0xF55519375A5A1581UL, 0x0273B5CDEEDB1060UL,
        0xBBBB5B8BC3C3559CUL, 0x03EC56164AF81A34UL, 0x2FC9160969691149UL, 0x03237811D593482AUL,
        0x596DAB3ABABA743BUL, 0x0282C674AADC39BBUL, 0x478AEF622EFB902FUL, 0x0202385D557CFAFCUL,
        0xD8DE4BD04B2C19E5UL, 0x0336C0955594C4C6UL, 0xAD7EA30D08F014B7UL, 0x029233AAAADD6A38UL,
        0x24654F3DA0C01092UL, 0x020E8FBBBBE454FAUL, 0x3A3BB1FC346680EAUL, 0x034A7F92C63A2190UL,
        0x94FC8E635D1ECD88UL, 0x02A1FFA89E94E7A6UL, 0xAA63A51C4A7F0AD3UL, 0x021B32ED4BAA52EBUL,
        0xDD6C3B607731AAECUL, 0x035EB7E212AA1E45UL, 0x1789C919F8F488BCUL, 0x02B22CB4DBBB4B6BUL,
        0xAC6E3A7B2D906D63UL, 0x022823C3E2FC3C55UL, 0x13E390C515B3E239UL, 0x03736C6C9E606089UL,
        0xDCB60D6A77C31B61UL, 0x02C2BD23B1E6B3A0UL, 0x7D5E7121F968E2B4UL, 0x0235641C8E52294DUL,
        0xC8971B698F0E3786UL, 0x0388A02DB0837548UL, 0xA078E2BAD8D82C6BUL, 0x02D3B357C0692AA0UL,
        0xE6C71BC8AD79BD23UL, 0x0242F5DFCD20EEE6UL, 0x0AD82C7448C2C838UL, 0x039E5632E1CE4B0BUL,
        0x3BE023903A356CF9UL, 0x02E511C24E3EA26FUL, 0x0000000000000000UL, 0x0000000000000000UL,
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

    internal static readonly byte[] RECIP10_128_S = new byte[128]
    {
        0, 0, 0, 3, 7, 10, 13, 17, 20, 23, 27, 30, 33, 37, 40, 43,
        47, 50, 53, 57, 60, 63, 67, 70, 73, 77, 80, 83, 87, 90, 93, 96,
        100, 103, 106, 110, 113, 116, 120, 123, 126, 130, 133, 136, 140, 143, 146, 150,
        153, 156, 160, 163, 166, 170, 173, 176, 180, 183, 186, 189, 193, 196, 199, 203,
        206, 209, 213, 216, 219, 223, 226, 229, 233, 236, 239, 243, 246, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    };

    /// <summary>a * b: returns the high word, the low word in lo (Go's bits.Mul64).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong mul64(ulong a, ulong b, out ulong lo) => Math.BigMul(a, b, out lo);

    /// <summary>a + b + c (c in {0, 1}), the carry in carry (Go's bits.Add64).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong add64(ulong a, ulong b, ulong c, out ulong carry)
    {
        ulong s1 = a + b;
        ulong s2 = s1 + c;
        carry = (s1 < a ? 1UL : 0UL) | (s2 < s1 ? 1UL : 0UL);
        return s2;
    }

    /// <summary>a - b - c (c in {0, 1}), the borrow in borrow (Go's bits.Sub64).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong sub64(ulong a, ulong b, ulong c, out ulong borrow)
    {
        ulong d1 = a - b;
        ulong d2 = d1 - c;
        borrow = (a < b ? 1UL : 0UL) | (d1 < c ? 1UL : 0UL);
        return d2;
    }

    /// <summary>The number of significant bits of w (0 for 0): Go's bits.Len64.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int bitLen_u64(ulong w) => 64 - System.Numerics.BitOperations.LeadingZeroCount(w);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong shl64(ulong x, int n) => (n >= 64) ? 0UL : x << n;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong shr64(ulong x, int n) => (n >= 64) ? 0UL : x >> n;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong p10lo(int p) => (ulong)pow10_128_dw0(p);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong p10hi(int p) => (ulong)pow10_128_dw1(p);

    /// <summary>pow10_4 returns 10^t, t in [0, 77], as four words.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void pow10_4(int t, out ulong w0, out ulong w1, out ulong w2, out ulong w3)
    {
        if (t <= 38)
        {
            w0 = p10lo(t);
            w1 = p10hi(t);
            w2 = 0;
            w3 = 0;
            return;
        }
        w0 = (ulong)pow10_256_dw0(t - 39);
        w1 = (ulong)pow10_256_dw1(t - 39);
        w2 = (ulong)pow10_256_dw2(t - 39);
        w3 = (ulong)pow10_256_dw3(t - 39);
    }

    /// <summary>digitLen_u128 is the number of decimal digits of (hi:lo) (0 for 0): the
    /// estimate from the bit length is the count or one short, and it is short exactly
    /// when the value less 10^t does not borrow. No data-dependent branch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int digitLen_u128(ulong lo, ulong hi)
    {
        int n = (hi != 0) ? 64 + bitLen_u64(hi) : bitLen_u64(lo);
        int t = (n * 1233) >> 12;
        sub64(lo, p10lo(t), 0, out ulong b);
        sub64(hi, p10hi(t), b, out b);
        return t + 1 - (int)b;
    }

    /// <summary>digitLen_u256 is the number of decimal digits of (p3:p2:p1:p0), at most 77
    /// (0 for 0): the estimate from the bit length is the count or one short, and it is
    /// short exactly when the value less 10^t does not borrow. The bit length is taken by
    /// selects: the values of one band vary in which word is the top one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int digitLen_u256(ulong p0, ulong p1, ulong p2, ulong p3)
    {
        int n = bitLen_u64(p0);
        n = (p1 != 0) ? 64 + bitLen_u64(p1) : n;
        n = (p2 != 0) ? 128 + bitLen_u64(p2) : n;
        n = (p3 != 0) ? 192 + bitLen_u64(p3) : n;
        int t = (n * 1233) >> 12;
        pow10_4(t, out ulong w0, out ulong w1, out ulong w2, out ulong w3);
        sub64(p0, w0, 0, out ulong b);
        sub64(p1, w1, b, out b);
        sub64(p2, w2, b, out b);
        sub64(p3, w3, b, out b);
        return t + 1 - (int)b;
    }

    /// <summary>divRemPow10_recip128 returns (hi:lo) / 10^j and its remainder, for j in
    /// [1, 34] and a quotient below 2^120, by the reciprocal above and one correction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void divRemPow10_recip128(ulong lo, ulong hi, int j,
                                              out ulong q0, out ulong q1, out ulong r0, out ulong r1)
    {
        ulong d0 = p10lo(j), d1 = p10hi(j);
        int s = RECIP10_128_S[j & 63];
        int sh = s & 63;
        ulong a0 = (lo >> sh) | shl64(hi, 64 - sh);
        ulong a1 = hi >> sh;
        if (s >= 64)
        {
            a0 = hi >> sh;
            a1 = 0;
        }
        ulong m0 = RECIP10_128_M[(j << 1) & 127];
        ulong m1 = RECIP10_128_M[((j << 1) | 1) & 127];
        ulong h00 = mul64(a0, m0, out _);
        ulong h01 = mul64(a0, m1, out ulong l01);
        ulong h10 = mul64(a1, m0, out ulong l10);
        ulong h11 = mul64(a1, m1, out ulong l11);
        ulong mid = add64(h00, l01, 0, out ulong c1);
        add64(mid, l10, 0, out ulong c2);
        q0 = add64(h01, h10, c1, out c1);
        q0 = add64(q0, l11, c2, out c2);
        q1 = h11 + c1 + c2;
        ulong rh = mul64(q0, d0, out ulong rl);
        rh += q0 * d1 + q1 * d0;
        r0 = sub64(lo, rl, 0, out ulong c);
        r1 = sub64(hi, rh, c, out _);
        sub64(r0, d0, 0, out ulong lt);
        sub64(r1, d1, lt, out lt);
        ulong ge = lt ^ 1; // 1 when the remainder reaches d
        q0 = add64(q0, ge, 0, out c);
        q1 += c;
        r0 = sub64(r0, d0 & (0 - ge), 0, out c);
        r1 = sub64(r1, d1 & (0 - ge), c, out _);
    }

    /// <summary>divRemPow10_256 returns (p3:p2:p1:p0) / 10^j and the remainder, for j in
    /// [1, 76] and a quotient below 2^120: the reciprocal above, with the divisor and the
    /// remainder in four words, and one correction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void divRemPow10_256(ulong p0, ulong p1, ulong p2, ulong p3, int j,
                                         out ulong q0, out ulong q1, out ulong r0, out ulong r1,
                                         out ulong r2, out ulong r3)
    {
        pow10_4(j, out ulong d0, out ulong d1, out ulong d2, out ulong d3);
        // a = p >> s, below 2^127: words w and w + 1 of p shifted by sh (s < 248, so
        // w <= 3; the words past p3 are zero).
        int s = RECIP10_128_S[j & 127];
        int w = s >> 6, sh = s & 63;
        ulong u0 = (w == 0) ? p0 : (w == 1) ? p1 : (w == 2) ? p2 : p3;
        ulong u1 = (w == 0) ? p1 : (w == 1) ? p2 : (w == 2) ? p3 : 0;
        ulong u2 = (w == 0) ? p2 : (w == 1) ? p3 : 0;
        ulong a0 = (u0 >> sh) | shl64(u1, 64 - sh);
        ulong a1 = (u1 >> sh) | shl64(u2, 64 - sh);
        ulong m0 = RECIP10_128_M[(j << 1) & 255];
        ulong m1 = RECIP10_128_M[((j << 1) | 1) & 255];
        ulong h00 = mul64(a0, m0, out _);
        ulong h01 = mul64(a0, m1, out ulong l01);
        ulong h10 = mul64(a1, m0, out ulong l10);
        ulong h11 = mul64(a1, m1, out ulong l11);
        ulong mid = add64(h00, l01, 0, out ulong c1);
        add64(mid, l10, 0, out ulong c2);
        q0 = add64(h01, h10, c1, out c1);
        q0 = add64(q0, l11, c2, out c2);
        q1 = h11 + c1 + c2;
        // r = p - q * d, modulo 2^256.
        ulong t1 = mul64(q0, d0, out ulong t0);
        ulong g1 = mul64(q0, d1, out ulong f1);
        ulong g2 = mul64(q0, d2, out ulong f2);
        ulong e1 = mul64(q1, d0, out ulong k1);
        ulong e2 = mul64(q1, d1, out ulong k2);
        ulong x1 = add64(t1, f1, 0, out ulong c);
        ulong x2 = add64(g1, f2, c, out ulong c3);
        ulong x3 = g2 + q0 * d3 + c3;
        x1 = add64(x1, k1, 0, out c);
        x2 = add64(x2, e1, c, out c3);
        x3 += c3;
        x2 = add64(x2, k2, 0, out c);
        x3 += e2 + q1 * d2 + c;
        r0 = sub64(p0, t0, 0, out c);
        r1 = sub64(p1, x1, c, out c);
        r2 = sub64(p2, x2, c, out c);
        r3 = sub64(p3, x3, c, out _);
        sub64(r0, d0, 0, out ulong lt);
        sub64(r1, d1, lt, out lt);
        sub64(r2, d2, lt, out lt);
        sub64(r3, d3, lt, out lt);
        ulong ge = lt ^ 1; // 1 when the remainder reaches d
        q0 = add64(q0, ge, 0, out c);
        q1 += c;
        ulong mask = 0 - ge;
        r0 = sub64(r0, d0 & mask, 0, out c);
        r1 = sub64(r1, d1 & mask, c, out c);
        r2 = sub64(r2, d2 & mask, c, out c);
        r3 = sub64(r3, d3 & mask, c, out _);
    }
}

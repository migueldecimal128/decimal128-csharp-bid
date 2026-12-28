// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// hashKey, a non-computational operation: the canonical hash key of a value
// (WrapperLayer.md Section 4.2). Two values have equal keys exactly when they
// compare equal under IEEE ==, or are both NaN. A hash is built over the key,
// never over the stored words.

using System.Numerics;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Strip;

namespace Decimal128.Internal;

// The canonical hash key of a value.
//
// A non-zero finite value has its coefficient with all trailing zeros removed and
// its exponent raised by their count, so every member of a cohort gives one key.
// A zero gives the key of +0E+0, an infinity its sign alone and a NaN its kind
// alone. The exponent is not capped by the format's range: the key is not an
// encoding. The kind and the sign share the one `tag` field, so the key has four
// fields.
internal readonly struct hashKey
{
    internal readonly long coeffDw0; // coefficient bits 63..0; zero for zero, infinities and NaN
    internal readonly long coeffDw1; // coefficient bits 112..64; zero for zero, infinities and NaN
    internal readonly int exp;       // exponent of the stripped coefficient; zero for zero, infinities and NaN
    internal readonly int tag;       // one of HASHKEY_POS .. HASHKEY_NAN

    internal hashKey(long coeffDw0, long coeffDw1, int exp, int tag)
    {
        this.coeffDw0 = coeffDw0;
        this.coeffDw1 = coeffDw1;
        this.exp = exp;
        this.tag = tag;
    }
}

internal static class D128HashKey
{
    // Tags of a hashKey: the kind and the sign in one field. A finite tag is the
    // sign bit, so it is HASHKEY_POS or HASHKEY_NEG; an infinity's tag is
    // HASHKEY_POS_INF plus the sign bit.
    internal const int HASHKEY_POS = 0;     // a positive finite value, or any zero
    internal const int HASHKEY_NEG = 1;     // a negative non-zero finite value
    internal const int HASHKEY_POS_INF = 2; // +inf
    internal const int HASHKEY_NEG_INF = 3; // -inf
    internal const int HASHKEY_NAN = 4;     // a NaN, quiet or signaling, of either sign

    // 5^-1 mod 2^64: n * INV5_64 mod 2^64 maps the multiples of 5 below 2^64 onto
    // [0, MAX_QUOT5_64] and nothing else there.
    private const ulong INV5_64 = 0xCCCC_CCCC_CCCC_CCCDUL;

    // floor((2^64-1)/5).
    private const ulong MAX_QUOT5_64 = 0x3333_3333_3333_3333UL;

    // floor((2^64-1)/10).
    private const ulong MAX_QUOT10_64 = 0x1999_9999_9999_9999UL;

    // Returns the canonical hash key of `x`: equal keys exactly when
    // `d128_isEqual(x, y)`, or both are NaN.
    //
    // Most coefficients end in a non-zero digit and are their own key, which one
    // modular-inverse divisibility test settles. A one-word coefficient `c` is a
    // multiple of 10 iff rotr(c * 5^-1 mod 2^64, 1) <= floor((2^64-1)/10): the rotate
    // moves bit 0 to bit 63, so an odd `c` fails the compare. A two-word coefficient
    // hi*2^64 + lo is = lo + hi + carry (mod 5), since 2^64 = 1 (mod 5) and a carry
    // out of lo + hi is 2^64 again; it is a multiple of 10 iff lo is even and that
    // sum is a multiple of 5. A multiple of 10 is stripped by
    // `u64StripAllTrailingZeroDigits` (one word) or `strip_s128sc_128` (two words).
    internal static hashKey d128_hashKey(d128 x)
    {
        // The operand is canonicalized at entry, so a non-canonical finite encoding
        // (an oversized coefficient) has the key of zero, as it compares equal to zero
        // (IEEE 754-2019 Section 3.5.2), and the coefficient is then Case A.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isFiniteCanonical(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_hashKey(x);
            }
        }
        if (!d128.d128_isFinite(x))
        {
            if (d128.d128_isNaN(x))
            {
                return new hashKey(0, 0, 0, HASHKEY_NAN);
            }
            return new hashKey(0, 0, 0, HASHKEY_POS_INF + d128.d128_signBit(x));
        }
        long cDw0 = d128.d128_coeffLo64(x);
        long cDw1 = d128.d128_hi49(x);
        if ((cDw0 | cDw1) == 0)
        {
            return new hashKey(0, 0, 0, HASHKEY_POS);
        }
        int tag = d128.d128_signBit(x);
        int exp = d128.d128_qExp(x);
        if (cDw1 == 0)
        {
            ulong c = (ulong)cDw0;
            ulong q = unchecked(c * INV5_64);
            if (((q >> 1) | (q << 63)) > MAX_QUOT10_64)
            {
                return new hashKey(cDw0, 0, exp, tag);
            }
            (ulong stripped, int count) = u64StripAllTrailingZeroDigits(c);
            return new hashKey((long)stripped, 0, exp + count, tag);
        }
        // Both tests are folded into one bit so the common exit takes no branch on
        // the parity of the coefficient.
        ulong sum = unchecked((ulong)cDw0 + (ulong)cDw1);
        ulong carry = (sum < (ulong)cDw0) ? 1UL : 0UL;
        long notMul5 = (unchecked((sum + carry) * INV5_64) > MAX_QUOT5_64) ? 1L : 0L;
        if ((notMul5 | (cDw0 & 1)) != 0)
        {
            return new hashKey(cDw0, cDw1, exp, tag);
        }
        stripped128StripCount ss = strip_s128sc_128(cDw0, cDw1, 33);
        return new hashKey(ss.strippedDw0, ss.strippedDw1, exp + (int)ss.stripCount, tag);
    }

    // Removes every trailing zero digit of `c0`, a non-zero multiple of 10, and
    // returns the stripped value and the count removed. After the first division by
    // 10 at most 18 zeros remain, and exact tests at 10^16, 10^8, 10^4, 10^2 and 10,
    // each taken when it divides, remove any such count. Every divisor is a
    // constant, so each test is a multiplication.
    internal static (ulong, int) u64StripAllTrailingZeroDigits(ulong c0)
    {
        verify("", (c0 != 0) && ((c0 % 10) == 0));
        ulong c = c0 / 10;
        int count = 1;
        if ((c % 10_000_000_000_000_000UL) == 0)
        {
            c /= 10_000_000_000_000_000UL;
            count += 16;
        }
        if ((c % 100_000_000UL) == 0)
        {
            c /= 100_000_000UL;
            count += 8;
        }
        if ((c % 10_000UL) == 0)
        {
            c /= 10_000UL;
            count += 4;
        }
        if ((c % 100UL) == 0)
        {
            c /= 100UL;
            count += 2;
        }
        if ((c % 10UL) == 0)
        {
            c /= 10UL;
            count += 1;
        }
        return (c, count);
    }

    // Returns a 64-bit hash of `x` consistent with IEEE equality: equal hashes when
    // `d128_isEqual(x, y)`, and one hash for every NaN. It is a fixed function of
    // the value: the four fields of `d128_hashKey(x)` mixed by the murmur3 64-bit
    // finalizer, the same function as decimal128-c's `d128_hash64`.
    internal static ulong d128_hash64(d128 x)
    {
        hashKey k = d128_hashKey(x);
        ulong expTag = ((ulong)(uint)k.exp << 32) | (uint)k.tag;
        ulong h = fmix64((ulong)k.coeffDw0);
        h = fmix64(h ^ (ulong)k.coeffDw1);
        return fmix64(h ^ expTag);
    }

    // The murmur3 64-bit finalizer: every input bit affects every output bit.
    private static ulong fmix64(ulong h)
    {
        h ^= h >> 33;
        h = unchecked(h * 0xFF51_AFD7_ED55_8CCDUL);
        h ^= h >> 33;
        h = unchecked(h * 0xC4CE_B9FE_1A85_EC53UL);
        h ^= h >> 33;
        return h;
    }
}

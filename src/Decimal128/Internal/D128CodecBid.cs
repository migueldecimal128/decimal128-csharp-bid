// BID (Binary Integer Decimal) encode/decode for decimal128 (IEEE 754-2019
// §3.5.2). The coefficient is a plain binary integer in the trailing significand
// T, with the top 3 coefficient bits in the G combination field (no declets).
//
// 128-bit layout: bit 127 sign; bits 126..110 the 17-bit G field; bits 109..0
// the 110-bit trailing significand T.
//
// The in-memory d128 IS raw BID128, so BID serde is the identity in BOTH
// directions (libbid posture, work order §2): arbitrary interchange bit
// patterns enter undecoded, and the computational operators classify
// non-canonical operands themselves at slow-path entry (d128_canonicalized).
// Computational results are always canonical; the §5.5.1 copy operations pass
// encodings through bit-string style (clause 5.5.2), so a non-canonical
// pattern can round-trip unchanged. bid128Decode remains as the explicit
// classify-from-interchange helper.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128CodecBid
{
    private const long coeff64Max = 9_999_999_999_999_999L; // 10^16 - 1, decimal64 coeff max (one word)
    private const long payload64Max = 999_999_999_999_999L; // 10^15 - 1, decimal64 NaN payload max

    // bid128Encode is the identity: the in-memory d128 is raw BID128, so the
    // stored words ARE the interchange encoding. No canonicality verify — a
    // non-canonical pattern carried through the §5.5.1 copy operations
    // legally round-trips unchanged.
    public static U128 bid128Encode(d128 d)
    {
        return U128Arith.fromLoHi_128_64x64(d128.d128_rawLo64(d), d128.d128_rawHi64(d));
    }

    // bid128Decode classifies an arbitrary 128-bit BID interchange pattern and
    // returns its canonical encoding. The in-memory format IS interchange BID,
    // so this is exactly d128_canonicalized on the raw words — ingress and the
    // slow-path classifier are the same code.
    public static d128 bid128Decode(long bidHi, long bidLo)
    {
        return d128.d128_canonicalized(new d128(bidLo, bidHi));
    }

    // Decode a D128 from a 128-bit BID-encoded value. Identity ingress: raw bits
    // in, undecoded (the flip; work order §2). The operators classify. bid128Decode
    // above is the explicit canonicalizing alternative for callers that want
    // classify-at-ingress.
    public static d128 d128_from_bid128(U256 bid) => new d128(bid.dw0, bid.dw1);

    // Decode a D128 from a 128-bit BID-encoded value (identity ingress, as above).
    public static d128 d128_from_bid128(U128 bid) => new d128(bid.dw0, bid.dw1);

    public static U128 d128_to_bid128(d128 x) => bid128Encode(x);

    // bid64Decode decodes a d128 from a 64-bit BID-encoded decimal64 value
    // (IEEE 754-2019 §3.5.2). Every decimal64 value is a strict subset of
    // decimal128, so this decode is exact and lossless — no rounding, no context,
    // no signaling. The coefficient (<= 16 digits, < 2^54) and NaN payload (<= 15
    // digits) each fit one long, so unlike bid128Decode this is entirely
    // single-word. Non-canonical finite coefficients (> 10^16 - 1) are treated as
    // zero; non-canonical NaN payloads (>= 10^15) are canonicalized to zero.
    public static d128 bid64Decode(long bid64)
    {
        const int bias = 398;
        const int w5 = 13; // combination field width
        const int t = 50;  // trailing significand width

        bool sign = ushr_64_64(bid64, 63) != 0;
        int combination = (int)ushr_64_64(bid64, t) & 0x1FFF;
        long coeffT = bid64 & ((1L << t) - 1L); // lower 50 bits of T

        int top2 = combination >> (w5 - 2);
        int top4 = combination >> (w5 - 4);
        int top5 = combination >> (w5 - 5);

        long coeffPrefix;
        int qExp;

        if (top2 != 0b11)
        {
            // Case A: biased exponent in top 10 bits, coeff prefix in low 3 bits.
            int biasedExponentE = combination >> 3;
            qExp = biasedExponentE - bias;
            coeffPrefix = (long)(combination & 0x07);
        }
        else if (top4 != 0b1111)
        {
            // Case B: biased exponent in middle 10 bits, coeff prefix = 8 + low bit.
            int biasedExponentE = (combination >> 1) & ((1 << 10) - 1);
            qExp = biasedExponentE - bias;
            coeffPrefix = 8L + (long)(combination & 1);
        }
        else if (top5 == 0b11110)
        {
            return d128.d128_infinity(sign);
        }
        else
        {
            verify("", top5 == 0b11111);
            bool isSignaling = ((combination >> (w5 - 6)) & 1) != 0;
            long payloadCanon;
            if (ucmp_int_64x64(coeffT, payload64Max) > 0)
            {
                payloadCanon = 0;
            }
            else
            {
                payloadCanon = coeffT;
            }
            return d128.d128_nan_64x64(sign, isSignaling, payloadCanon, 0);
        }

        // Finite: coefficient = prefix (bits 53..50) | T; fits one long, upper word 0.
        long coeff = (coeffPrefix << t) | coeffT;

        // Non-canonical finite coefficient (> 10^16 - 1) is treated as zero.
        if (coeff == 0 || ucmp_int_64x64(coeff, coeff64Max) > 0)
        {
            return d128.d128_zero(sign, qExp);
        }
        return d128.decimalFNZ_64x64(sign, qExp, coeff, 0);
    }

    // Decode a D128 from a 64-bit BID-encoded decimal64 value. The bit pattern is
    // taken as a ulong (the analog of BitConverter.DoubleToUInt64Bits), mirroring
    // the unsigned U128 seam of d128_from_bid128; the internal bid64Decode takes a
    // long.
    public static d128 d128_from_bid64(ulong bid64) => bid64Decode(unchecked((long)bid64));
}

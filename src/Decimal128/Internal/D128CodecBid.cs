// BID (Binary Integer Decimal) encode/decode for decimal128, plus a decimal64-BID
// decode (d128_from_bid64).
//
// Unlike DPD, BID stores the coefficient as a plain
// binary integer in the trailing significand T, with the top 3 coefficient
// bits encoded in the G combination field. There is no declet encoding.
//
// 128-bit BID layout (IEEE 754-2019 Section 3.5.2):
//   bit 127:    sign
//   bits 126..110: 17-bit G combination field (encodes biased exponent + top
//                  3 bits of coefficient, or non-finite tag)
//   bits 109..0:  110-bit trailing significand T
//
// Combination field encoding:
//   G[0:1]  = 00,01,10        Case A: exponent MSBs in G[0:9], MSD bits in G[10:12]
//   G[0:3]  = 1100,1101,1110  Case B: exponent MSBs in G[2:11], MSD bits = 100<G12>
//   G[0:4]  = 11110           Infinity
//   G[0:4]  = 11111           NaN (G[5] = signaling flag)
//
// In C#: the in-memory d128 IS raw BID128, so BID serde is the identity in both
// directions (libbid posture, CSharpBidMigrationWorkOrder.md Section 2): arbitrary
// interchange bit patterns enter undecoded, and the computational operators classify
// non-canonical operands themselves at slow-path entry (d128_canonicalized).
// Computational results are always canonical; the Section 5.5.1 copy operations pass
// encodings through bit-string style (clause 5.5.2), so a non-canonical pattern can
// round-trip unchanged. bid128Decode remains as the explicit classify-from-interchange
// helper.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128CodecBid
{
    private const long coeff64Max = 9_999_999_999_999_999L; // 10^16 - 1, decimal64 coeff max (one word)
    private const long payload64Max = 999_999_999_999_999L; // 10^15 - 1, decimal64 NaN payload max

    // Encodes a `D128` value into its 128-bit BID representation.
    //
    // The high 64 bits hold the sign, 17-bit combination field G, and upper 46 bits
    // of the 110-bit trailing significand T. The low 64 bits hold the lower 64 bits
    // of T.
    public static U128 bid128Encode(d128 d)
    {
        // The identity: the in-memory d128 is raw BID128, so the stored words ARE the
        // interchange encoding. No canonicality verify -- a non-canonical pattern
        // carried through the Section 5.5.1 copy operations legally round-trips
        // unchanged.
        return U128Arith.fromLoHi_128_64x64(d128.d128_rawLo64(d), d128.d128_rawHi64(d));
    }

    // Decodes a `D128` from its 128-bit BID encoding (IEEE 754-2019 Section 3.5.2).
    //
    // Combination field decoding:
    // G[0:1] = 00,01,10        -- Case A: biased exponent E in G[0:9],
    // coefficient MSD bits in G[10:12]
    // G[0:3] = 1100,1101,1110  -- Case B: biased exponent E in G[2:11],
    // coefficient prefix = 100<G12>
    // G[0:4] = 11110           -- Infinity (lower bits discarded)
    // G[0:4] = 11111           -- NaN; G[5] selects signaling vs quiet,
    // T is the payload
    //
    // Non-canonical finite coefficients (those exceeding 10^34 - 1) are treated as
    // zero per the IEEE specification. Non-canonical NaN payloads (>= 10^33) are
    // zeroed by `D128.nan`.
    public static d128 bid128Decode(long bidHi, long bidLo)
    {
        // The in-memory format IS interchange BID, so this is exactly d128_canonicalized
        // on the raw words -- ingress and the slow-path classifier are the same code.
        return d128.d128_canonicalized(new d128(bidLo, bidHi));
    }

    // Decode a `D128` from a 128-bit BID-encoded value.
    public static d128 d128_from_bid128(U256 bid)
    {
        // Identity ingress: raw bits in, undecoded (the flip; work order Section 2). The
        // operators classify. bid128Decode is the explicit canonicalizing alternative for
        // callers that want classify-at-ingress.
        return new d128(bid.dw0, bid.dw1);
    }

    // Decode a D128 from a 128-bit BID-encoded value (identity ingress, as above).
    public static d128 d128_from_bid128(U128 bid)
    {
        return new d128(bid.dw0, bid.dw1);
    }

    // Encode this `D128` into a 128-bit BID-encoded value.
    public static U128 d128_to_bid128(d128 x)
    {
        return bid128Encode(x);
    }

    // Decodes a `D128` from a 64-bit BID-encoded decimal64 value (IEEE 754-2019
    // Section 3.5.2). Every decimal64 value is a strict subset of decimal128, so this decode
    // is exact and lossless -- there is no rounding, no context, and no signaling. The
    // coefficient (<= 16 digits, < 2^54) and NaN payload (<= 15 digits) each fit in a
    // single 64-bit word, so unlike `bid128Decode` this is entirely single-word.
    //
    // Non-canonical finite coefficients (those exceeding 10^16 - 1) are treated as
    // zero per the IEEE specification. Non-canonical NaN payloads (>= 10^15) are
    // canonicalized to zero.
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

    // Decode a `D128` from a 64-bit BID-encoded decimal64 value, its bit pattern
    // taken as one 64-bit word, mirroring the seam of `d128_from_bid128`.
    public static d128 d128_from_bid64(ulong bid64)
    {
        // The word is a ulong (the analog of BitConverter.DoubleToUInt64Bits), mirroring
        // the unsigned U128 seam of d128_from_bid128; the internal bid64Decode takes a long.
        return bid64Decode(unchecked((long)bid64));
    }
}

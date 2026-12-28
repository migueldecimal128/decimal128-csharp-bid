// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.D128CodecBid;
using static Decimal128.Internal.d128;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

/*
 Decode tests for the decimal64 (BID) decoder `d128_from_bid64`.

 decimal64 is a strict subset of decimal128, so decoding a 64-bit BID word is
 exact: the resulting D128 must be bitwise-equal to the same value built from the
 Core factories. There is no decimal64 ENCODER (decode-only scope), so each case
 pairs a hand-derived 64-bit BID pattern with its expected D128 rather than
 round-tripping.

 decimal64 field layout (IEEE 754-2019 §3.5.2, Table 3.6):
   bit 63:      sign
   bits 62..50: 13-bit G combination field (biased exp + top coeff bits, or
                non-finite tag). bias = 398.
   bits 49..0:  50-bit trailing significand T.
*/
public class Bid64DecodeTests
{
    private record TC(string name, long bid64, d128 expected);

    private static readonly TC[] TEST_CASES = {
            // ----- Case A finite (leading digit 0..7) -----
            // 0x31C0000000000001 = +1 (biased exp 398 = qExp 0, T = 1)
            new TC("one", 0x31C0_0000_0000_0001L, decimalFNZ_64x64(false, 0, 1, 0)),
            // sign bit set -> -1
            new TC("negOne", unchecked((long)0xB1C0_0000_0000_0001UL), decimalFNZ_64x64(true, 0, 1, 0)),
            // +100 (qExp 0)
            new TC("hundred_q0", 0x31C0_0000_0000_0064L, decimalFNZ_64x64(false, 0, 100, 0)),
            // 1.00 (biased exp 396 = qExp -2, coeff 100)
            new TC("oneDotZeroZero", 0x3180_0000_0000_0064L, decimalFNZ_64x64(false, -2, 100, 0)),
            // seven, still Case A
            new TC("seven", 0x31C0_0000_0000_0007L, decimalFNZ_64x64(false, 0, 7, 0)),

            // ----- Case B finite (leading digit 8, 9) -----
            // combination 6940 -> prefix 8, biased exp 398; coeff = 8*2^50 + 5.
            new TC("caseB_prefix8", (6940L << 50) | 5, decimalFNZ_64x64(false, 0, (8L << 50) | 5, 0)),

            // ----- non-canonical finite: prefix 9 (coeff >= 9*2^50 > 10^16-1) -> zero -----
            new TC("caseB_prefix9_noncanonical", (6941L << 50) | 0, d128_zero(false, 0)),

            // ----- zero preserves sign and quantum -----
            new TC("posZero_q0", 0x31C0_0000_0000_0000L, d128_zero(false, 0)),

            // ----- specials -----
            new TC("posInfinity", 0x7800_0000_0000_0000L, d128_infinity(false)),
            new TC("negInfinity", unchecked((long)0xF800_0000_0000_0000UL), d128_infinity(true)),
            new TC("posQNaN", 0x7C00_0000_0000_0000L, d128_nan_64x64(false, false, 0, 0)),
            new TC("posSNaN", 0x7E00_0000_0000_0000L, d128_nan_64x64(false, true, 0, 0)),
            new TC("negQNaN", unchecked((long)0xFC00_0000_0000_0000UL), d128_nan_64x64(true, false, 0, 0)),

            // NaN payloads
            new TC("qnan_payload_12345", 0x7C00_0000_0000_3039L, d128_nan_64x64(false, false, 12345, 0)),
            new TC("snan_payload_12345", 0x7E00_0000_0000_3039L, d128_nan_64x64(false, true, 12345, 0)),
            // 15-digit max canonical payload (10^15 - 1)
            new TC("qnan_payload_max15", 0x7C00_0000_0000_0000L | 999_999_999_999_999L, d128_nan_64x64(false, false, 999_999_999_999_999L, 0)),
            // non-canonical payload (10^15) canonicalizes to zero
            new TC("qnan_payload_noncanonical", 0x7C00_0000_0000_0000L | 1_000_000_000_000_000L, d128_nan_64x64(false, false, 0, 0)),
    };

    [Fact]
    public void decodeAllCases()
    {
        foreach (TC tc in TEST_CASES)
        {
            d128 decoded = d128_from_bid64((ulong)tc.bid64);
            Assert.True(d128_bitwiseEQ(decoded, tc.expected), "bid64 decode mismatch for " + tc.name);
            Check.Equal(d128_isNaN(tc.expected), d128_isNaN(decoded), "isNaN " + tc.name);
            Check.Equal(d128_isSignaling(tc.expected), d128_isSignaling(decoded), "isSignaling " + tc.name);
            Check.Equal(d128_isInfinite(tc.expected), d128_isInfinite(decoded), "isInfinite " + tc.name);
            Check.Equal(d128_isZero(tc.expected), d128_isZero(decoded), "isZero " + tc.name);
            Check.Equal(d128_signFlag(tc.expected), d128_signFlag(decoded), "signFlag " + tc.name);
            if (d128_isFiniteNonzero(tc.expected))
            {
                Check.Equal(d128_qExp(tc.expected), d128_qExp(decoded), "qExp " + tc.name);
            }
            if (d128_isNaN(tc.expected))
            {
                Check.Equal(d128_nanPayload(tc.expected), d128_nanPayload(decoded), "payload " + tc.name);
            }
        }
    }
}

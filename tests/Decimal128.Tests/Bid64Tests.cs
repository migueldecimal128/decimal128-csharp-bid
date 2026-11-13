// Decode tests for the decimal64 (BID) decoder d128_from_bid64.
//
// decimal64 is a strict subset of decimal128, so decoding a 64-bit BID word is
// exact: the resulting d128 must be bitwise-equal to the same value built from
// the Core factories. There is no decimal64 ENCODER (decode-only scope), so each
// hand case pairs a 64-bit BID pattern with its expected d128 rather than
// round-tripping. (The reference bid64_to_bid128 Intel oracle vectors are covered
// by the shared native rosetta corpus from_bid64.txt.)

using System.Collections.Generic;
using Xunit;
using Decimal128.Internal;
using static Decimal128.Internal.D128CodecBid;

namespace Decimal128.Tests;

public class Bid64Tests
{
    private readonly record struct Tc(string Name, ulong Bid64, d128 Expected);

    [Fact]
    public void Bid64Decode_HandVectors()
    {
        var cases = new List<Tc>
        {
            // Case A finite (leading digit 0..7)
            new("one", 0x31C0_0000_0000_0001UL, d128.decimalFNZ_64x64(false, 0, 1, 0)),
            new("negOne", 0xB1C0_0000_0000_0001UL, d128.decimalFNZ_64x64(true, 0, 1, 0)),
            new("hundred_q0", 0x31C0_0000_0000_0064UL, d128.decimalFNZ_64x64(false, 0, 100, 0)),
            new("oneDotZeroZero", 0x3180_0000_0000_0064UL, d128.decimalFNZ_64x64(false, -2, 100, 0)),
            new("seven", 0x31C0_0000_0000_0007UL, d128.decimalFNZ_64x64(false, 0, 7, 0)),

            // Case B finite (leading digit 8, 9): combination 6940 -> prefix 8, coeff = 8*2^50 + 5.
            new("caseB_prefix8", (6940UL << 50) | 5UL, d128.decimalFNZ_64x64(false, 0, (8L << 50) | 5L, 0)),

            // non-canonical finite: prefix 9 (coeff >= 9*2^50 > 10^16-1) -> zero
            new("caseB_prefix9_noncanonical", 6941UL << 50, d128.d128_zero(false, 0)),

            // zero preserves sign and quantum
            new("posZero_q0", 0x31C0_0000_0000_0000UL, d128.d128_zero(false, 0)),

            // specials
            new("posInfinity", 0x7800_0000_0000_0000UL, d128.d128_infinity(false)),
            new("negInfinity", 0xF800_0000_0000_0000UL, d128.d128_infinity(true)),
            new("posQNaN", 0x7C00_0000_0000_0000UL, d128.d128_nan_64x64(false, false, 0, 0)),
            new("posSNaN", 0x7E00_0000_0000_0000UL, d128.d128_nan_64x64(false, true, 0, 0)),
            new("negQNaN", 0xFC00_0000_0000_0000UL, d128.d128_nan_64x64(true, false, 0, 0)),

            // NaN payloads
            new("qnan_payload_12345", 0x7C00_0000_0000_3039UL, d128.d128_nan_64x64(false, false, 12345, 0)),
            new("snan_payload_12345", 0x7E00_0000_0000_3039UL, d128.d128_nan_64x64(false, true, 12345, 0)),
            // 15-digit max canonical payload (10^15 - 1)
            new("qnan_payload_max15", 0x7C00_0000_0000_0000UL | 999_999_999_999_999UL,
                d128.d128_nan_64x64(false, false, 999_999_999_999_999L, 0)),
            // non-canonical payload (10^15) canonicalizes to zero
            new("qnan_payload_noncanonical", 0x7C00_0000_0000_0000UL | 1_000_000_000_000_000UL,
                d128.d128_nan_64x64(false, false, 0, 0)),
        };

        foreach (var tc in cases)
        {
            d128 decoded = d128_from_bid64(tc.Bid64);
            Assert.True(d128.d128_bitwiseEQ(decoded, tc.Expected), $"bid64 decode mismatch for {tc.Name}");
            Assert.Equal(d128.d128_isNAN(tc.Expected), d128.d128_isNAN(decoded));
            Assert.Equal(d128.d128_isSNAN(tc.Expected), d128.d128_isSNAN(decoded));
            Assert.Equal(d128.d128_isINF(tc.Expected), d128.d128_isINF(decoded));
            Assert.Equal(d128.d128_isZER(tc.Expected), d128.d128_isZER(decoded));
            Assert.Equal(d128.d128_signFlag(tc.Expected), d128.d128_signFlag(decoded));
            if (d128.d128_isFNZ(tc.Expected))
            {
                Assert.Equal(d128.d128_qExp(tc.Expected), d128.d128_qExp(decoded));
            }
        }
    }
}

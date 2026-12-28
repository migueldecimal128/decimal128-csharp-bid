// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// d128_canonicalized / d128_qExpFinite: the §3.5.2 classifier over raw BID128
// patterns. Identity on canonical encodings; oversized coefficients (Case A
// ≥ 10^34, every Case B pattern) read as zero at the encoding's quantum;
// infinities drop junk trailing bits; NaN payloads canonicalize (≥ 10^33 → 0,
// junk combination bits drop). Patterns are built directly from the interchange
// layout so each non-canonical class is hit explicitly.

using Xunit;
using Decimal128.Internal;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;

namespace Decimal128.Tests;

public class CanonicalizeTests
{
    private static d128 d(string s) => D128Parse.d128_parseOrNaN(s);

    // Case A hi word: sign | biased E | coefficient high 49 bits.
    private static long caseAHi(int sign, int biasedE, long coeffHi49) =>
        ((long)sign << 63) | ((long)biasedE << 49) | coeffHi49;

    // Case B hi word: sign | 11-prefix | biased E two bits lower | high T bits.
    private static long caseBHi(int sign, int biasedE, long tHi47) =>
        ((long)sign << 63) | (0b11L << 61) | ((long)biasedE << 47) | tHi47;

    private static void AssertBits(d128 expected, d128 actual)
    {
        Assert.True(d128_bitwiseEQ(expected, actual),
            $"expected {d128_rawHi64(expected):x16}:{d128_rawLo64(expected):x16} " +
            $"got {d128_rawHi64(actual):x16}:{d128_rawLo64(actual):x16}");
    }

    [Fact]
    public void Canonicalized_IdentityOnCanonical()
    {
        foreach (var s in new[] { "0", "-0", "0E-6176", "0E+6111", "1", "-1.5",
            "9999999999999999999999999999999999E+6111", "1E-6176", "Infinity", "-Infinity", "NaN" })
        {
            d128 v = d(s);
            AssertBits(v, d128_canonicalized(v));
        }
        // sNaN with payload: canonical, must pass through bit-identical.
        d128 snan = d128_nan_64x64(true, true, 123, 0);
        AssertBits(snan, d128_canonicalized(snan));
    }

    [Fact]
    public void Canonicalized_CaseAOversized_IsZeroAtQuantum()
    {
        // 10^34 = 0x1ED09_BEAD87C0_378D8E64_00000000 (coefficient bits 113..0):
        // hi49 = 0x0001_ED09_BEAD_87C0 >> nothing... build from the known halves.
        long tenPow34Hi = 0x0001_ED09_BEAD_87C0L;
        long tenPow34Lo = 0x378D_8E64_0000_0000L;
        // (10^34 - 1) + 1: reuse the parser for confidence in the halves.
        d128 max = d("9999999999999999999999999999999999"); // 10^34 - 1 at qExp 0
        Assert.Equal(tenPow34Hi, d128_hi49(max));
        Assert.Equal(unchecked(tenPow34Lo - 1), d128_coeffLo64(max));

        foreach (int biasedE in new[] { 0, 6176, 12287 })
        {
            foreach (int sign in new[] { 0, 1 })
            {
                // coefficient exactly 10^34: the smallest oversized Case A.
                d128 nc = new d128(tenPow34Lo, caseAHi(sign, biasedE, tenPow34Hi));
                Assert.False(d128_isCanonical(nc));
                Assert.True(d128_isZero(nc));
                Assert.Equal(biasedE - 6176, d128_qExpFinite(nc));
                AssertBits(d128_zero(sign != 0, biasedE - 6176), d128_canonicalized(nc));

                // coefficient all-ones (2^113 - 1): the largest Case A pattern.
                d128 nc2 = new d128(-1L, caseAHi(sign, biasedE, (1L << 49) - 1L));
                AssertBits(d128_zero(sign != 0, biasedE - 6176), d128_canonicalized(nc2));
            }
        }
    }

    [Fact]
    public void Canonicalized_CaseB_IsZeroAtQuantum()
    {
        foreach (int biasedE in new[] { 0, 1, 6176, 12287 })
        {
            foreach (int sign in new[] { 0, 1 })
            {
                // Junk T bits set high and low to prove they are ignored.
                d128 nc = new d128(unchecked((long)0xDEAD_BEEF_DEAD_BEEFUL),
                    caseBHi(sign, biasedE, 0x3FFF_FFFF_FFFFL));
                Assert.False(d128_isCanonical(nc));
                Assert.True(d128_isFinite(nc));
                Assert.True(d128_isZero(nc));
                Assert.Equal(biasedE - 6176, d128_qExpFinite(nc));
                AssertBits(d128_zero(sign != 0, biasedE - 6176), d128_canonicalized(nc));

                // Case B with T = 0 (coefficient 0b100‖0 = 2^112: still oversized).
                d128 nc2 = new d128(0, caseBHi(sign, biasedE, 0));
                AssertBits(d128_zero(sign != 0, biasedE - 6176), d128_canonicalized(nc2));
            }
        }
    }

    [Fact]
    public void Canonicalized_InfWithJunk_IsCanonicalInf()
    {
        foreach (int sign in new[] { 0, 1 })
        {
            long infPrefix = ((long)sign << 63) | (0x1EL << 58);
            d128 junkT = new d128(-1L, infPrefix | ((1L << 46) - 1L));      // junk T
            d128 junkG = new d128(0, infPrefix | (0x7FFL << 46));           // junk G5..G16
            Assert.True(d128_isInfinite(junkT) && d128_isInfinite(junkG));
            Assert.False(d128_isCanonical(junkT) || d128_isCanonical(junkG));
            AssertBits(d128_infinity(sign != 0), d128_canonicalized(junkT));
            AssertBits(d128_infinity(sign != 0), d128_canonicalized(junkG));
        }
    }

    [Fact]
    public void Canonicalized_NaN_PayloadRules()
    {
        // Payload 10^33 - 1 (max canonical): preserved bit-exactly.
        long maxPayloadHi = 0x0000_314D_C644_8D93L;
        long maxPayloadLo = 0x38C1_5B09_FFFF_FFFFL;
        d128 maxNan = new d128(maxPayloadLo, (0x1FL << 58) | maxPayloadHi);
        Assert.True(d128_isCanonical(maxNan));
        AssertBits(maxNan, d128_canonicalized(maxNan));

        // Payload 10^33 (oversized): reads as payload 0.
        d128 overNan = new d128(unchecked(maxPayloadLo + 1), (0x1FL << 58) | maxPayloadHi);
        Assert.False(d128_isCanonical(overNan));
        AssertBits(D128_QNAN0, d128_canonicalized(overNan));

        // Junk G6..G16 with a small payload: junk drops, payload survives.
        d128 junkG = new d128(42, (0x1FL << 58) | (0x7FFL << 46));
        Assert.False(d128_isCanonical(junkG));
        AssertBits(new d128(42, 0x1FL << 58), d128_canonicalized(junkG));

        // Signaling + sign preserved through canonicalization.
        d128 sJunk = new d128(7, unchecked((long)0xFE00_0000_0000_0000UL) | (0x7FFL << 46));
        d128 sCanon = d128_canonicalized(sJunk);
        Assert.True(d128_isSignaling(sCanon) && d128_signFlag(sCanon));
        AssertBits(new d128(7, unchecked((long)0xFE00_0000_0000_0000UL)), sCanon);
    }

    [Fact]
    public void BidIngress_IsIdentity()
    {
        // bid128Decode and d128_from_bid128 take the words as they are, canonical or
        // not (the test vectors include explicit non-canonical operands); the
        // operations read them as d128_canonicalized does.
        foreach (var (lo, hi) in new (long, long)[]
        {
            (0x1, 0x3040_0000_0000_0000L),                          // canonical 1
            (unchecked((long)0xDEAD_BEEF_0000_0001UL), caseBHi(1, 42, 0x1234)),
            (-1L, caseAHi(0, 12287, (1L << 49) - 1L)),
            (99, (0x1EL << 58) | 0x55L),                            // junk Inf
        })
        {
            AssertBits(new d128(lo, hi), D128CodecBid.bid128Decode(hi, lo));
            AssertBits(new d128(lo, hi), D128CodecBid.d128_from_bid128(U128.u128FromU64((ulong)lo, (ulong)hi)));
        }
    }
}

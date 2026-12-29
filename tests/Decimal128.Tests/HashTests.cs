// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Exercises Decimal128's Equals/GetHashCode and the canonical hash key they are
// built on: values equal under == are equal and hash equal (cohort members, both
// zeros), every NaN equals and hashes alike, d128_hash64 is a fixed function of the
// value, and the stripped key matches an independent reference across one- and
// two-word coefficients.

using System.Collections.Generic;
using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class HashTests
{
    private static d128 d(string s) => D128Parse.d128_parseOrNaN(s);

    private static Decimal128 w(string s) => Decimal128.Parse(s);

    private static bool SameKey(hashKey a, hashKey b) =>
        (a.coeffDw0 == b.coeffDw0) && (a.coeffDw1 == b.coeffDw1) && (a.exp == b.exp) && (a.tag == b.tag);

    private static string Show(hashKey k) => $"{{{k.coeffDw0} {k.coeffDw1} {k.exp} {k.tag}}}";

    [Fact]
    public void HashEqualValuesHashEqual()
    {
        string[][] groups =
        {
            new[] { "1", "1.0", "1.00", "100E-2", "0.1E1", "1000000000000000000000000000000000E-33" },
            new[] { "-1", "-1.000", "-10E-1" },
            new[] { "0", "-0", "0E+10", "-0.000", "0E-6176", "-0E+6111" },
            new[] { "Inf", "+Infinity" },
            new[] { "-Inf" },
            new[] { "NaN", "-NaN", "sNaN", "NaN123", "-sNaN7" },
            new[] { "123456789012345678901234567890000", "12345678901234567890123456789E4", "1.2345678901234567890123456789E32" },
            new[] { "10000000000000000000", "1E19", "1.0000000000000000000E19" },
            new[] { "18446744073709551615" },
            new[] { "18446744073709551620", "1844674407370955162E1" },
            new[] { "9999999999999999999999999999999999" },
            new[] { "9999999999999999999999999999999990", "999999999999999999999999999999999E1" },
            new[] { "5E6144", "50E6143", "5000000000000000000000000000000000E6111" },
            new[] { "1E-6176" },
        };
        var keys = new List<hashKey>();
        foreach (string[] g in groups)
        {
            Decimal128 first = w(g[0]);
            hashKey k0 = D128HashKey.d128_hashKey(d(g[0]));
            for (int i = 1; i < g.Length; i++)
            {
                Decimal128 x = w(g[i]);
                if (!first.IsNaN)
                {
                    Assert.True(first == x, $"test premise: {g[0]} != {g[i]}");
                }
                Assert.True(SameKey(D128HashKey.d128_hashKey(d(g[i])), k0), $"key {g[i]} != key {g[0]}");
                Assert.True(first.Equals(x), $"Equals {g[i]} != {g[0]}");
                Assert.True(first.GetHashCode() == x.GetHashCode(), $"hash {g[i]} != hash {g[0]}");
            }
            foreach (hashKey k in keys)
            {
                Assert.False(SameKey(k, k0), $"group {g[0]} shares a key with an earlier group");
            }
            keys.Add(k0);
        }
    }

    // splitmix64: a deterministic generator, so a failure reproduces.
    private sealed class SplitMix64
    {
        private ulong state;

        public SplitMix64(ulong seed) => state = seed;

        public ulong Next()
        {
            state = unchecked(state + 0x9E37_79B9_7F4A_7C15UL);
            ulong z = state;
            z = unchecked((z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL);
            return z ^ (z >> 31);
        }

        public int Intn(int n) => (int)(Next() % (ulong)n);
    }

    [Fact]
    public void HashKeyMatchesReference()
    {
        var r = new SplitMix64(20261128UL);
        for (int i = 0; i < 200_000; i++)
        {
            int n = 1 + r.Intn(34);
            int zeros = r.Intn(35 - n);
            var sb = new System.Text.StringBuilder();
            sb.Append((char)('1' + r.Intn(9)));
            for (int j = 1; j < n; j++)
            {
                sb.Append((j == n - 1) ? (char)('1' + r.Intn(9)) : (char)('0' + r.Intn(10)));
            }
            string m = sb.ToString();
            int exp = r.Intn(12000) - 6000;
            bool neg = r.Intn(2) == 1;
            string sign = neg ? "-" : "";
            string text = sign + m + new string('0', zeros) + "E" + exp;
            hashKey k = D128HashKey.d128_hashKey(d(text));
            // The reference coefficient: `m` parsed as an integer, which has no
            // trailing zeros to strip.
            d128 reference = d(m);
            int wantTag = neg ? D128HashKey.HASHKEY_NEG : D128HashKey.HASHKEY_POS;
            if (!((k.coeffDw0 == d128.d128_coeffLo64(reference)) && (k.coeffDw1 == d128.d128_hi49(reference))
                    && (k.exp == exp + zeros) && (k.tag == wantTag)))
            {
                Assert.Fail($"{text}: key {Show(k)}, want coeff {m} exp {exp + zeros}");
            }
            // A different member of the same cohort has the same key.
            if (n + zeros < 34)
            {
                int shift = 1 + r.Intn(34 - n - zeros);
                string other = sign + m + new string('0', zeros + shift) + "E" + (exp - shift);
                if (!SameKey(D128HashKey.d128_hashKey(d(other)), k))
                {
                    Assert.Fail($"{text}: cohort member {other} has a different key");
                }
            }
        }
    }

    [Fact]
    public void HashDistinguishesSignAndExponent()
    {
        (string, string)[] pairs = { ("1", "-1"), ("1", "10"), ("Inf", "-Inf"), ("Inf", "NaN"), ("0", "NaN"), ("1E-6176", "0") };
        foreach ((string a, string b) in pairs)
        {
            Assert.False(SameKey(D128HashKey.d128_hashKey(d(a)), D128HashKey.d128_hashKey(d(b))), $"{a} and {b} have one key");
            Assert.False(w(a).Equals(w(b)), $"{a} Equals {b}");
            Assert.False(w(a).GetHashCode() == w(b).GetHashCode(), $"{a} and {b} hash alike");
        }
    }

    // d128_hash64 is unseeded: a fixed function of the value, the same in every run.
    // The pinned values are decimal128-c's, so the ports hash alike.
    [Fact]
    public void Hash64IsFixed()
    {
        (string, ulong)[] pins =
        {
            ("1", 0x5AB6_3AD5_4535_5D6AUL),
            ("-1", 0x65C1_4DD9_19AD_0E1FUL),
            ("0", 0x0000_0000_0000_0000UL),
            ("Inf", 0x3ABF_2A20_6506_83E7UL),
            ("NaN", 0x4790_0468_A8F0_1875UL),
            ("9999999999999999999999999999999999E-6176", 0x6207_159F_CDB5_1949UL),
        };
        foreach ((string text, ulong want) in pins)
        {
            ulong h = D128HashKey.d128_hash64(d(text));
            Assert.True(h == want, $"{text}: hash {h:X16}, want {want:X16}");
        }
    }

    // d128_hash64 agrees with ==: cohort members, both zeros and every NaN hash
    // alike; a few values that differ hash apart.
    [Fact]
    public void Hash64AgreesWithEquality()
    {
        string[][] groups =
        {
            new[] { "1", "1.00", "100E-2" },
            new[] { "0", "-0", "0E+10" },
            new[] { "NaN", "-NaN", "sNaN", "NaN123" },
            new[] { "5E6144", "50E6143", "5000000000000000000000000000000000E6111" },
        };
        foreach (string[] g in groups)
        {
            ulong h0 = D128HashKey.d128_hash64(d(g[0]));
            for (int i = 1; i < g.Length; i++)
            {
                Assert.True(D128HashKey.d128_hash64(d(g[i])) == h0, $"hash64({g[i]}) != hash64({g[0]})");
            }
        }
        (string, string)[] pairs = { ("1", "-1"), ("1", "10"), ("Inf", "-Inf"), ("0", "1E-6176") };
        foreach ((string a, string b) in pairs)
        {
            Assert.False(D128HashKey.d128_hash64(d(a)) == D128HashKey.d128_hash64(d(b)), $"{a} and {b} hash alike");
        }
    }

    // Equals is key equality: reflexive even for NaN, so a hash set finds a NaN
    // again, while == keeps IEEE semantics.
    [Fact]
    public void EqualsIsKeyEquality()
    {
        Decimal128 nan = w("NaN");
#pragma warning disable CS1718 // comparison to the same variable is the point
        Assert.False(nan == nan);
#pragma warning restore CS1718
        Assert.True(nan.Equals(nan));
        Assert.True(nan.Equals(w("-sNaN7")));
        Assert.False(w("1").Equals((object)"1"));
        var set = new HashSet<Decimal128> { w("1.0"), w("1.00"), w("-0"), nan, w("sNaN") };
        Assert.Equal(3, set.Count);
        Assert.Contains(w("100E-2"), set);
        Assert.Contains(w("0E+5"), set);
        Assert.Contains(w("NaN"), set);
    }

    // In BID: a non-canonical finite encoding (a coefficient of 10^34 or more)
    // compares equal to zero (IEEE 754-2019 Section 3.5.2), so it has the key of zero
    // and hashes like zero.
    [Fact]
    public void NonCanonicalHashesAsZero()
    {
        // Case A, biased exponent 6176 (qExp 0), coefficient 2^113 - 1 > 10^34.
        d128 nonCanonical = new d128(-1L, (6176L << 49) | ((1L << 49) - 1L));
        Assert.False(d128.d128_isCanonical(nonCanonical));
        Assert.True(SameKey(D128HashKey.d128_hashKey(nonCanonical), D128HashKey.d128_hashKey(d("0"))));
        Assert.True(new Decimal128(nonCanonical).Equals(w("-0")));
        Assert.True(new Decimal128(nonCanonical).GetHashCode() == w("0").GetHashCode());
    }
}

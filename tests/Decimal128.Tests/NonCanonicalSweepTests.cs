// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The identity-ingress contract, swept: for every computational operator f and
// every non-canonical operand pattern m, f applied to the RAW pattern must
// equal f applied to its canonical equivalent — i.e. the slow-path classifiers
// (work order §2) are position-independent with the ingress classifier. The
// internal cores are called directly, bypassing serde, so this exercises the
// in-operator classification TODAY, independent of where ingress
// canonicalization happens. The §5.5.1 copy operations are asserted to do the
// opposite — bit-string passthrough (clause 5.5.2).

using System;
using System.Collections.Generic;
using Xunit;
using Decimal128.Internal;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;

namespace Decimal128.Tests;

public class NonCanonicalSweepTests
{
    private static d128 d(string s) => D128Parse.d128_parseOrNaN(s);

    private static long caseAHi(int sign, int biasedE, long coeffHi49) =>
        ((long)sign << 63) | ((long)biasedE << 49) | coeffHi49;

    private static long caseBHi(int sign, int biasedE, long t47) =>
        ((long)sign << 63) | (0b11L << 61) | ((long)biasedE << 47) | t47;

    private const long tenPow34Hi = 0x0001_ED09_BEAD_87C0L;
    private const long tenPow34Lo = 0x378D_8E64_0000_0000L;
    private const long payloadMaxHi = 0x0000_314D_C644_8D93L; // 10^33 - 1
    private const long payloadMaxLo = 0x38C1_5B09_FFFF_FFFFL;

    // Every non-canonical class, both signs, exponent extremes.
    private static List<d128> Mutants()
    {
        var list = new List<d128>();
        foreach (int sign in new[] { 0, 1 })
        {
            foreach (int biasedE in new[] { 0, 3000, 6176, 12287 })
            {
                list.Add(new d128(tenPow34Lo, caseAHi(sign, biasedE, tenPow34Hi)));  // A+: exactly 10^34
                list.Add(new d128(-1L, caseAHi(sign, biasedE, (1L << 49) - 1L)));    // A+: 2^113 - 1
                list.Add(new d128(unchecked((long)0xDEAD_BEEF_DEAD_BEEFUL),
                    caseBHi(sign, biasedE, 0x3FFF_FFFF_FFFFL)));                      // Case B, junk T
                list.Add(new d128(0, caseBHi(sign, biasedE, 0)));                     // Case B, zero T
            }
            long infPrefix = ((long)sign << 63) | (0x1EL << 58);
            list.Add(new d128(-1L, infPrefix | ((1L << 46) - 1L)));                   // Inf, junk T
            list.Add(new d128(0, infPrefix | (0x7FFL << 46)));                        // Inf, junk G5..G16
            long nanPrefix = ((long)sign << 63) | (0x1FL << 58);
            list.Add(new d128(unchecked(payloadMaxLo + 1), nanPrefix | payloadMaxHi)); // qNaN payload 10^33
            list.Add(new d128(5, nanPrefix | (0x7FFL << 46)));                        // qNaN junk G, payload 5
            list.Add(new d128(5, nanPrefix | (1L << 57) | (0x7FFL << 46)));           // sNaN junk G, payload 5
        }
        return list;
    }

    // Canonical partners spanning the interesting classes.
    private static List<d128> Partners() => new List<d128>
    {
        d("1"), d("-123.456"), d("0"), d("0E-6100"), d("1E-6176"),
        d("9999999999999999999999999999999999E+6111"), d("Infinity"), D128_QNAN0,
    };

    private static void AssertSame(d128 expected, d128 actual, string what)
    {
        Assert.True(d128_bitwiseEQ(expected, actual),
            $"{what}: expected {d128_rawHi64(expected):x16}:{d128_rawLo64(expected):x16} " +
            $"got {d128_rawHi64(actual):x16}:{d128_rawLo64(actual):x16}");
    }

    private static readonly (string name, Func<d128, d128, d128> f)[] binaryOps =
    {
        ("add", D128ArithAdd.d128_add_tte),
        ("sub", D128ArithSub.d128_subtract_tte),
        ("mul", D128ArithMul.d128_multiply_tte),
        ("div", D128ArithDiv.d128_divide_tte),
        ("quantize", D128LogBScaleB.d128_quantize_tte),
        ("divideInteger", D128ArithDiv.d128_divideInteger),
        ("remainderTrunc", D128ArithDiv.d128_remainderTrunc),
        ("remainderNear", D128ArithDiv.d128_remainderNear),
        ("min", D128MinMax.d128_minimum),
        ("max", D128MinMax.d128_maximum),
        ("minMag", D128MinMax.d128_minimumMagnitude),
        ("maxMagNum", D128MinMax.d128_maximumMagnitudeNumber),
        ("pow", (x, y) => D128Pow.d128_pow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null)),
    };

    private static readonly (string name, Func<d128, d128> f)[] unaryOps =
    {
        ("square", D128ArithMul.d128_square_tte),
        ("roundToIntegral", D128ToIntegral.d128_roundToIntegral),
        ("stripTrailingZeros", x => D128StripTrailingZeros.d128_stripTrailingZeros(x, 34)),
        ("nextUp", x => D128NextUpDown.d128_nextUp_ctxnull(x, null)),
        ("nextDown", x => D128NextUpDown.d128_nextDown_ctxnull(x, null)),
        ("logB", x => D128LogBScaleB.d128_logB_ctxnull(x, null)),
        ("scaleB+3", x => D128LogBScaleB.d128_scaleB_ctxnull(x, 3, null)),
        ("sqrt", x => D128Sqrt.d128_sqrt_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null)),
        ("exp", x => D128Exp.d128_exp_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null)),
        ("exp10", x => D128Exp.d128_exp10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null)),
        ("log", x => D128Log.d128_log_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null)),
        ("log10", x => D128Log.d128_log10_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null)),
        ("pown+3", x => D128Pown.d128_pown_rnd_ctxnull(x, 3, Round.ROUND_TIES_TO_EVEN, null)),
        ("pown-2", x => D128Pown.d128_pown_rnd_ctxnull(x, -2, Round.ROUND_TIES_TO_EVEN, null)),
        ("rootn+3", x => D128Rootn.d128_rootn_rnd_ctxnull(x, 3, Round.ROUND_TIES_TO_EVEN, null)),
        ("rootn-2", x => D128Rootn.d128_rootn_rnd_ctxnull(x, -2, Round.ROUND_TIES_TO_EVEN, null)),
    };

    [Fact]
    public void BinaryOps_ClassifyLikeCanonicalize()
    {
        var mutants = Mutants();
        var partners = Partners();
        foreach (var m in mutants)
        {
            d128 mc = d128_canonicalized(m);
            foreach (var (name, f) in binaryOps)
            {
                foreach (var p in partners)
                {
                    AssertSame(f(mc, p), f(m, p), $"{name}(m, p)");
                    AssertSame(f(p, mc), f(p, m), $"{name}(p, m)");
                }
                // Both operands non-canonical: m against its own class sweep.
                foreach (var m2 in mutants)
                {
                    AssertSame(f(mc, d128_canonicalized(m2)), f(m, m2), $"{name}(m, m2)");
                }
            }
        }
    }

    [Fact]
    public void TernaryFma_ClassifiesLikeCanonicalize()
    {
        var mutants = Mutants();
        var partners = Partners();
        foreach (var m in mutants)
        {
            d128 mc = d128_canonicalized(m);
            foreach (var p in partners)
            {
                foreach (var q in partners)
                {
                    AssertSame(D128ArithFma.d128_fma_tte(mc, p, q), D128ArithFma.d128_fma_tte(m, p, q), "fma(m,p,q)");
                    AssertSame(D128ArithFma.d128_fma_tte(p, mc, q), D128ArithFma.d128_fma_tte(p, m, q), "fma(p,m,q)");
                    AssertSame(D128ArithFma.d128_fma_tte(p, q, mc), D128ArithFma.d128_fma_tte(p, q, m), "fma(p,q,m)");
                }
            }
        }
    }

    [Fact]
    public void PredicatesAndScalars_ClassifyLikeCanonicalize()
    {
        var mutants = Mutants();
        var partners = Partners();
        foreach (var m in mutants)
        {
            d128 mc = d128_canonicalized(m);
            foreach (var p in partners)
            {
                Assert.Equal(D128ArithCompare.d128_cmp754Quiet(mc, p), D128ArithCompare.d128_cmp754Quiet(m, p));
                Assert.Equal(D128ArithCompare.d128_cmp754Quiet(p, mc), D128ArithCompare.d128_cmp754Quiet(p, m));
                Assert.Equal(D128TotalOrder.d128_cmpTotal(mc, p), D128TotalOrder.d128_cmpTotal(m, p));
                Assert.Equal(D128TotalOrder.d128_cmpTotal(p, mc), D128TotalOrder.d128_cmpTotal(p, m));
                Assert.Equal(D128LogBScaleB.d128_isSameQuantum(mc, p), D128LogBScaleB.d128_isSameQuantum(m, p));
            }
            foreach (var m2 in mutants)
            {
                Assert.Equal(D128TotalOrder.d128_cmpTotal(mc, d128_canonicalized(m2)), D128TotalOrder.d128_cmpTotal(m, m2));
            }
            Assert.Equal(d128ToStringOf(mc), d128ToStringOf(m));
            Assert.Equal(D128Print.d128_format(mc, D128Print.FORMAT_EXPONENTIAL), D128Print.d128_format(m, D128Print.FORMAT_EXPONENTIAL));
            Assert.Equal(D128ToIntegral.d128_toInt64TowardZero_ctxnull(mc, null), D128ToIntegral.d128_toInt64TowardZero_ctxnull(m, null));
            Assert.Equal(D128ToIntegral.d128_fitsInt64(mc), D128ToIntegral.d128_fitsInt64(m));
            Assert.Equal(d128_ieeeClass(mc), d128_ieeeClass(m));
            Assert.Equal(d128_isZero(mc), d128_isZero(m));
            Assert.True(D128CodecDpd.dpd128Encode(mc).Value == D128CodecDpd.dpd128Encode(m).Value);
        }
    }

    private static string d128ToStringOf(d128 x) => D128Print.d128_format(x, D128Print.FORMAT_AUTO);

    [Fact]
    public void UnaryOps_ClassifyLikeCanonicalize()
    {
        foreach (var m in Mutants())
        {
            d128 mc = d128_canonicalized(m);
            foreach (var (name, f) in unaryOps)
            {
                AssertSame(f(mc), f(m), name);
            }
        }
    }

    [Fact]
    public void PublicBoundary_IdentityIngressAndPassthrough()
    {
        // Post-flip public contract: FromBid128 is the identity (raw bits in,
        // undecoded), ToBid128 is the identity out — so a non-canonical
        // pattern round-trips unchanged — and computational results through
        // the public API match the canonicalized equivalent.
        foreach (var m in Mutants())
        {
            UInt128 raw = ((UInt128)(ulong)d128_rawHi64(m) << 64) | (ulong)d128_rawLo64(m);
            var v = global::Decimal128.Decimal128.FromBid128(raw);
            Assert.Equal(raw, v.ToBid128());
            Assert.False(v.IsCanonical);

            d128 mc = d128_canonicalized(m);
            UInt128 canon = ((UInt128)(ulong)d128_rawHi64(mc) << 64) | (ulong)d128_rawLo64(mc);
            var vc = global::Decimal128.Decimal128.FromBid128(canon);
            Assert.Equal((vc + global::Decimal128.Decimal128.Parse("1")).ToBid128(),
                (v + global::Decimal128.Decimal128.Parse("1")).ToBid128());
            Assert.Equal(vc.ToString(), v.ToString());
        }
    }

    [Fact]
    public void CopyClass_IsBitStringPassthrough()
    {
        // IEEE 754-2019 §5.5.1: copy/negate/abs/copySign operate on the
        // encoding, not the value — non-canonical patterns pass through with
        // only the sign bit affected (clause 5.5.2 passthrough).
        const long signBit = unchecked((long)0x8000_0000_0000_0000UL);
        foreach (var m in Mutants())
        {
            AssertSame(new d128(d128_rawLo64(m), d128_rawHi64(m) ^ signBit), d128_negate(m), "negate");
            AssertSame(new d128(d128_rawLo64(m), d128_rawHi64(m) & ~signBit), d128_abs(m), "abs");
            AssertSame(m, d128_copy(m), "copy");
            AssertSame(new d128(d128_rawLo64(m), d128_rawHi64(m) | signBit),
                d128_copySign(m, d("-1")), "copySign");
        }
    }
}

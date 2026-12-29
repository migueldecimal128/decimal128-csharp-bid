// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.Numerics;
using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.D128LogBScaleB;
using static Decimal128.Internal.D128Print;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// quantize to a coarser quantum (d128_quantize_slow_rnd_ctxnull's exact-division path)
// and the one-word entry ahead of it:
// the reciprocal table and divPow10Recip_128 against BigInteger, and the path against
// the general body, bit for bit with the same flags, in every direction but Round05Up
// and with no context. Coefficients of 0 to 34 digits, with ties and runs of nines and
// zeros below the cut made likely, at exponents near zero and near both ends.
public class QuantizeCoarserTests
{
    private static readonly BigInteger U128_MAX = (BigInteger.One << 128) - BigInteger.One;

    private static BigInteger u128Big(ulong lo, ulong hi) => ((BigInteger)hi << 64) | lo;

    private static ulong lo(BigInteger c) => (ulong)(c & ulong.MaxValue);

    private static ulong hi(BigInteger c) => (ulong)(c >> 64);

    private static ulong next64(Random rng) => (ulong)rng.NextInt64() ^ ((ulong)rng.Next(2) << 63);

    [Fact]
    public void recip10Table()
    {
        for (int k = 0; k <= 38; k++)
        {
            BigInteger want = U128_MAX / BigInteger.Pow(10, k);
            BigInteger got = u128Big(RECIP10_128[2 * k], RECIP10_128[2 * k + 1]);
            Assert.True(got == want, $"k={k}: table {got}, want {want}");
        }
    }

    private static void checkDiv(BigInteger c, int k, BigInteger p)
    {
        if (c.Sign < 0 || c > U128_MAX)
        {
            return;
        }
        divPow10Recip_128(out ulong q0, out ulong q1, out ulong r0, out ulong r1, lo(c), hi(c), k);
        BigInteger wq = BigInteger.DivRem(c, p, out BigInteger wr);
        BigInteger gq = u128Big(q0, q1), gr = u128Big(r0, r1);
        if (gq != wq || gr != wr)
        {
            Assert.Fail($"k={k} c={c}: got q={gq} r={gr}, want q={wq} r={wr}");
        }
    }

    [Fact]
    public void divPow10Recip128()
    {
        var rng = new Random(12);
        for (int k = 0; k <= 38; k++)
        {
            BigInteger p = BigInteger.Pow(10, k);
            for (int i = 0; i < 20000; i++)
            {
                BigInteger c = u128Big(next64(rng), next64(rng)) >> rng.Next(128);
                checkDiv(c, k, p);
                // on either side of a multiple of 10^k
                BigInteger m = c / p * p;
                checkDiv(m - 1, k, p);
                checkDiv(m, k, p);
                checkDiv(m + 1, k, p);
            }
            checkDiv(U128_MAX, k, p);
        }
    }

    // A coefficient of 0 to 34 digits, with ties and runs of nines and zeros below
    // the cut made likely.
    private static BigInteger randomCoeff(Random rng)
    {
        int n = rng.Next(35);
        BigInteger c = BigInteger.Zero;
        for (int j = 0; j < n; j++)
        {
            int r = rng.Next(4);
            int digit = r == 0 ? 0 : r == 1 ? 9 : r == 2 ? 5 : rng.Next(10);
            c = c * 10 + digit;
        }
        return c;
    }

    private static readonly Round[] Directions =
    {
        Round.ROUND_TIES_TO_EVEN, Round.ROUND_TIES_TO_AWAY, Round.ROUND_TOWARD_ZERO,
        Round.ROUND_TOWARD_POSITIVE, Round.ROUND_TOWARD_NEGATIVE, Round.ROUND_AWAY_FROM_ZERO,
    };

    [Fact]
    public void matchesGeneral()
    {
        var rng = new Random(34);
        for (int i = 0; i < 400000; i++)
        {
            BigInteger c = randomCoeff(rng);
            bool sign = rng.Next(2) == 1;
            int qx = rng.Next(80) - 40;
            switch (rng.Next(8))
            {
                case 0: qx = -6176 + rng.Next(40); break;
                case 1: qx = 6111 - rng.Next(40); break;
            }
            int qy = qx + rng.Next(40) - 3;
            if (qy < -6176 || qy > 6111)
            {
                continue;
            }
            d128 x = d128.d128Pack(sign, qx, (long)lo(c), (long)hi(c));
            d128 y = d128.d128Pack(rng.Next(2) == 1, qy, rng.Next(1000), 0);
            foreach (Round rnd in Directions)
            {
                d128 got = d128_quantize_rnd_ctxnull(x, y, rnd, null);
                d128 want = d128_quantize_general_rnd_ctxnull(x, y, rnd, null);
                if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64)
                {
                    Assert.Fail($"quantize({d128_format(x, FORMAT_AUTO)}, {d128_format(y, FORMAT_AUTO)}, {rnd}) = {d128_format(got, FORMAT_AUTO)}, general {d128_format(want, FORMAT_AUTO)}");
                }
                context cg = context.newContextRound(rnd), cw = context.newContextRound(rnd);
                got = d128_quantize_rnd_ctxnull(x, y, rnd, cg);
                want = d128_quantize_general_rnd_ctxnull(x, y, rnd, cw);
                if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64 || cg.flags.raw() != cw.flags.raw())
                {
                    Assert.Fail($"ctx quantize({d128_format(x, FORMAT_AUTO)}, {d128_format(y, FORMAT_AUTO)}, {rnd}) = {d128_format(got, FORMAT_AUTO)} flags {cg.flags.raw()}, general {d128_format(want, FORMAT_AUTO)} flags {cw.flags.raw()}");
                }
            }
        }
    }

    // Non-canonical operands (IEEE 754-2019 Section 3.5.2): an x or y of Case A with
    // an oversized coefficient, or of Case B, reads as a zero at its quantum; the
    // dispatch must leave them to the general body, which classifies them.
    [Fact]
    public void nonCanonicalMatchesGeneral()
    {
        var rng = new Random(78);
        for (int i = 0; i < 20000; i++)
        {
            bool sign = rng.Next(2) == 1;
            int qx = rng.Next(80) - 40;
            int qy = qx + rng.Next(40) - 3;
            long signBit = sign ? long.MinValue : 0;
            // Case A, coefficient >= 10^34 (hi49 at its top).
            d128 oversized = new d128(rng.NextInt64(), signBit | ((long)(qx + 6176) << 49) | 0x1_FFFF_FFFF_FFFFL);
            // Case B: G0G1 = 11, the biased exponent two bits lower.
            d128 caseB = new d128(rng.NextInt64(), signBit | (3L << 61) | ((long)(qx + 6176) << 47) | rng.NextInt64(1L << 47));
            BigInteger c = randomCoeff(rng);
            d128 canonX = d128.d128Pack(sign, qx, (long)lo(c), (long)hi(c));
            d128 canonY = d128.d128Pack(false, qy, rng.Next(1000), 0);
            d128 oversizedY = new d128(rng.NextInt64(), ((long)(qy + 6176) << 49) | 0x1_FFFF_FFFF_FFFFL);
            d128 caseBY = new d128(rng.NextInt64(), (3L << 61) | ((long)(qy + 6176) << 47));
            // Case B with its coefficient bits 112..64 zero, as the entry's gate reads them.
            d128 caseB0 = new d128(rng.NextInt64(), signBit | (3L << 61) | ((long)((qx + 6176) & ~3) << 47));
            (d128, d128)[] pairs = { (oversized, canonY), (caseB, canonY), (caseB0, canonY), (canonX, oversizedY), (canonX, caseBY), (oversized, caseBY) };
            foreach ((d128 x, d128 y) in pairs)
            {
                foreach (Round rnd in AllDirections)
                {
                    context cg = context.newContextRound(rnd), cw = context.newContextRound(rnd);
                    d128 got = d128_quantize_rnd_ctxnull(x, y, rnd, cg);
                    d128 want = d128_quantize_general_rnd_ctxnull(x, y, rnd, cw);
                    if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64 || cg.flags.raw() != cw.flags.raw())
                    {
                        Assert.Fail($"quantize({x.bidHi64:x16}:{x.bidLo64:x16}, {y.bidHi64:x16}:{y.bidLo64:x16}, {rnd}) = {d128_format(got, FORMAT_AUTO)}, general {d128_format(want, FORMAT_AUTO)}");
                    }
                }
            }
        }
    }

    private static readonly Round[] AllDirections =
    {
        Round.ROUND_TIES_TO_EVEN, Round.ROUND_TIES_TO_AWAY, Round.ROUND_TOWARD_ZERO,
        Round.ROUND_TOWARD_POSITIVE, Round.ROUND_TOWARD_NEGATIVE, Round.ROUND_AWAY_FROM_ZERO,
        Round.ROUND_05_UP,
    };

    // The one-word entry (d128_quantize_rnd_ctxnull's inline cases) against the
    // general body: coefficients below 2^64 (and a few just above), y's quantum near
    // -6143 (on both sides of the entry's limit), near zero and near the top, changes
    // of quantum of -21 to 21, every direction including Round05Up (which the entry
    // sends to the slow function), with and without a context.
    [Fact]
    public void entryMatchesGeneral()
    {
        var rng = new Random(56);
        for (int i = 0; i < 300000; i++)
        {
            BigInteger c = rng.Next(8) switch
            {
                0 => ulong.MaxValue - (ulong)rng.Next(1000),
                1 => (BigInteger)ulong.MaxValue + 1 + rng.Next(1000),
                2 => (ulong)nextLong(rng) >> rng.Next(64),
                _ => randomCoeff(rng) % ((BigInteger)ulong.MaxValue + 1),
            };
            bool sign = rng.Next(2) == 1;
            int qy = rng.Next(4) switch
            {
                0 => -6143 + rng.Next(40) - 20,
                1 => -6143 + rng.Next(6) - 3,
                2 => 6111 - rng.Next(25),
                _ => rng.Next(60) - 30,
            };
            int qx = qy + rng.Next(43) - 21;
            if (qy < -6176 || qy > 6111 || qx < -6176 || qx > 6111)
            {
                continue;
            }
            d128 x = d128.d128Pack(sign, qx, (long)lo(c), (long)hi(c));
            d128 y = d128.d128Pack(rng.Next(2) == 1, qy, rng.Next(1000), 0);
            foreach (Round rnd in AllDirections)
            {
                d128 got = d128_quantize_rnd_ctxnull(x, y, rnd, null);
                d128 want = d128_quantize_general_rnd_ctxnull(x, y, rnd, null);
                if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64)
                {
                    Assert.Fail($"quantize({d128_format(x, FORMAT_AUTO)}, {d128_format(y, FORMAT_AUTO)}, {rnd}) = {d128_format(got, FORMAT_AUTO)}, general {d128_format(want, FORMAT_AUTO)}");
                }
                context cg = context.newContextRound(rnd), cw = context.newContextRound(rnd);
                got = d128_quantize_rnd_ctxnull(x, y, rnd, cg);
                want = d128_quantize_general_rnd_ctxnull(x, y, rnd, cw);
                if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64 || cg.flags.raw() != cw.flags.raw())
                {
                    Assert.Fail($"ctx quantize({d128_format(x, FORMAT_AUTO)}, {d128_format(y, FORMAT_AUTO)}, {rnd}) = {d128_format(got, FORMAT_AUTO)} flags {cg.flags.raw()}, general {d128_format(want, FORMAT_AUTO)} flags {cw.flags.raw()}");
                }
            }
        }
        // The coarser path's one-word branch behind the entry: y's quantum below
        // -6143, so the entry does not take it, with coefficients of 2^63 or more and
        // changes of quantum up to 19 (19 the most).
        for (int i = 0; i < 100000; i++)
        {
            ulong c = (ulong)nextLong(rng) | (1UL << 63);
            if (rng.Next(4) == 0)
            {
                c = ulong.MaxValue - (ulong)rng.Next(1000);
            }
            int d = rng.Next(2) == 0 ? 19 : 1 + rng.Next(19);
            int qy = -6176 + d + rng.Next(-6143 - (-6176 + d));
            d128 x = d128.d128Pack(rng.Next(2) == 1, qy - d, (long)c, 0);
            d128 y = d128.d128Pack(false, qy, rng.Next(1000), 0);
            foreach (Round rnd in AllDirections)
            {
                context cg = context.newContextRound(rnd), cw = context.newContextRound(rnd);
                d128 got = d128_quantize_rnd_ctxnull(x, y, rnd, cg);
                d128 want = d128_quantize_general_rnd_ctxnull(x, y, rnd, cw);
                if (got.bidLo64 != want.bidLo64 || got.bidHi64 != want.bidHi64 || cg.flags.raw() != cw.flags.raw())
                {
                    Assert.Fail($"quantize({d128_format(x, FORMAT_AUTO)}, {d128_format(y, FORMAT_AUTO)}, {rnd}) = {d128_format(got, FORMAT_AUTO)}, general {d128_format(want, FORMAT_AUTO)}");
                }
            }
        }
        // Non-finite operands through the entry.
        d128[] special = { d128.D128_POS_INFINITY, d128.d128_infinity(true), d128.D128_QNAN0, d128.D128_SNAN0, d128.d128Pack(false, 0, 5, 0), d128.d128Pack(true, -6143, 123, 0) };
        foreach (d128 a in special)
        {
            foreach (d128 b in special)
            {
                foreach (Round rnd in AllDirections)
                {
                    context cg = context.newContextRound(rnd), cw = context.newContextRound(rnd);
                    d128 got = d128_quantize_rnd_ctxnull(a, b, rnd, cg);
                    d128 want = d128_quantize_general_rnd_ctxnull(a, b, rnd, cw);
                    Assert.True(got.bidLo64 == want.bidLo64 && got.bidHi64 == want.bidHi64 && cg.flags.raw() == cw.flags.raw());
                }
            }
        }
    }
}

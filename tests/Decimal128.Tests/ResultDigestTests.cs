// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
// Result digests (PortParityCheckWorkOrder.md, check C1). Every core computes
// the digests in resources/rosetta/digests.tsv from the same generated inputs:
// a hash of the BID128 result and the exception flags of every call. A
// difference in any result, in any port, changes the digest. The generator,
// operands and hash are specified in resources/rosetta/digests.md.
//
// Lines whose digest is "-" are computed and printed, for recording. Set
// PARITY_DIGEST_RECORD=1 to print every line instead of checking it.

using System;
using System.IO;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.D128ArithFma;
using static Decimal128.Internal.D128ArithMul;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.D128CodecBid;
using static Decimal128.Internal.D128Compound;
using static Decimal128.Internal.D128Exp;
using static Decimal128.Internal.D128Log;
using static Decimal128.Internal.D128LogP1ExpM1;
using static Decimal128.Internal.D128Parse;
using static Decimal128.Internal.D128Pow;
using static Decimal128.Internal.D128Powr;
using static Decimal128.Internal.D128Hypot;
using static Decimal128.Internal.D128Hyperbolic;
using static Decimal128.Internal.D128InverseTrig;
using static Decimal128.Internal.D128Trig;
using static Decimal128.Internal.D128TrigPi;
using static Decimal128.Internal.D128RSqrt;
using static Decimal128.Internal.D128Pown;
using static Decimal128.Internal.D128LogBScaleB;
using static Decimal128.Internal.D128Rootn;
using static Decimal128.Internal.D128Sqrt;

namespace Decimal128.Tests;

public class ResultDigestTests
{
    private readonly ITestOutputHelper output;

    public ResultDigestTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // SplitMix64, as in digests.md.
    private sealed class DigestRng
    {
        public ulong state;

        public DigestRng(ulong seed)
        {
            state = seed;
        }
    }

    // The SplitMix64 output function.
    private static ulong digestMix(ulong zIn)
    {
        ulong z = zIn;
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }

    private static ulong digestNext(DigestRng rng)
    {
        rng.state = unchecked(rng.state + 0x9E3779B97F4A7C15UL);
        return digestMix(rng.state);
    }

    // A decimal operand string (digests.md, "Operands").
    private static string digestDecimalString(DigestRng rng)
    {
        ulong c = digestNext(rng) % 16;
        if (c == 0)
        {
            ulong k = digestNext(rng) % 6;
            if (k == 0)
            {
                return "NaN";
            }
            if (k == 1)
            {
                return "-NaN";
            }
            if (k == 2)
            {
                return "sNaN";
            }
            if (k == 3)
            {
                return "Inf";
            }
            if (k == 4)
            {
                return "-Inf";
            }
            ulong s0 = digestNext(rng) % 2;
            int e0 = (int)(digestNext(rng) % 41) - 20;
            return ((s0 == 1) ? "-" : "") + "0E" + e0;
        }
        ulong s = digestNext(rng) % 2;
        int n = 1 + (int)(digestNext(rng) % 34);
        StringBuilder b = new StringBuilder();
        if (s == 1)
        {
            b.Append('-');
        }
        int i = 0;
        while (i < n)
        {
            b.Append((char)('0' + (int)(digestNext(rng) % 10)));
            i += 1;
        }
        int q = 0;
        if (c <= 2)
        {
            q = (int)(digestNext(rng) % 12288) - 6176;
        }
        else
        {
            int e = (int)(digestNext(rng) % 41) - 20;
            q = e - (n - 1);
        }
        b.Append('E').Append(q);
        return b.ToString();
    }

    private static d128 digestDecimal(DigestRng rng)
    {
        string text = digestDecimalString(rng);
        (d128 x, bool ok) = d128_parse(text);
        Assert.True(ok, "digest operand did not parse: " + text);
        return x;
    }

    // An integer operand in [-1000, 1000].
    private static int digestInteger(DigestRng rng)
    {
        return (int)(digestNext(rng) % 2001) - 1000;
    }

    // One call of op, drawing its operands in argument order.
    private static d128 digestCall(string op, DigestRng rng, Round mode, context ctx)
    {
        if (op == "sqrt")
        {
            return d128_sqrt_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "exp")
        {
            return d128_exp_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "exp10")
        {
            return d128_exp10_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "expm1")
        {
            return d128_expm1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "exp10m1")
        {
            return d128_exp10m1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "exp2")
        {
            return d128_exp2_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "exp2m1")
        {
            return d128_exp2m1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "log2")
        {
            return d128_log2_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "rSqrt")
        {
            return d128_rSqrt_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "sinh")
        {
            return d128_sinh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "cosh")
        {
            return d128_cosh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "tanh")
        {
            return d128_tanh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "asinh")
        {
            return d128_asinh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "acosh")
        {
            return d128_acosh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "atanh")
        {
            return d128_atanh_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "sin")
        {
            return d128_sin_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "cos")
        {
            return d128_cos_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "tan")
        {
            return d128_tan_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "asin")
        {
            return d128_asin_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "acos")
        {
            return d128_acos_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "atan")
        {
            return d128_atan_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "sinPi")
        {
            return d128_sinPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "cosPi")
        {
            return d128_cosPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "tanPi")
        {
            return d128_tanPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "asinPi")
        {
            return d128_asinPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "acosPi")
        {
            return d128_acosPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "atanPi")
        {
            return d128_atanPi_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "log")
        {
            return d128_log_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "logp1")
        {
            return d128_logp1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "log10")
        {
            return d128_log10_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "log10p1")
        {
            return d128_log10p1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if (op == "log2p1")
        {
            return d128_log2p1_rnd_ctxnull(digestDecimal(rng), mode, ctx);
        }
        if ((op == "compound") || (op == "pown") || (op == "rootn"))
        {
            d128 xn = digestDecimal(rng);
            int n = digestInteger(rng);
            if (op == "compound")
            {
                return d128_compound_rnd_ctxnull(xn, n, mode, ctx);
            }
            if (op == "pown")
            {
                return d128_pown_rnd_ctxnull(xn, n, mode, ctx);
            }
            return d128_rootn_rnd_ctxnull(xn, n, mode, ctx);
        }
        d128 x = digestDecimal(rng);
        d128 y = digestDecimal(rng);
        if (op == "add")
        {
            return d128_add_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "subtract")
        {
            return d128_subtract_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "multiply")
        {
            return d128_multiply_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "divide")
        {
            return d128_divide_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "pow")
        {
            return d128_pow_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "powr")
        {
            return d128_powr_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "hypot")
        {
            return d128_hypot_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "quantize")
        {
            return d128_quantize_rnd_ctxnull(x, y, mode, ctx);
        }
        // The first operand drawn is the first argument: atan2(y, x) is called with (x, y) here.
        if (op == "atan2")
        {
            return d128_atan2_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "atan2Pi")
        {
            return d128_atan2Pi_rnd_ctxnull(x, y, mode, ctx);
        }
        if (op == "fma")
        {
            d128 z = digestDecimal(rng);
            return d128_fma_rnd_ctxnull(x, y, z, mode, ctx);
        }
        throw new InvalidOperationException("digests.tsv: unknown op " + op);
    }

    // The digest of one table line (digests.md, "Digest").
    private static ulong digestLine(string op, int mode, int count, ulong seed)
    {
        DigestRng rng = new DigestRng(seed);
        ulong h = 0;
        int i = 0;
        while (i < count)
        {
            context ctx = new context(Round.ROUND_TIES_TO_EVEN, new flags());
            U128 r = d128_to_bid128(digestCall(op, rng, (Round)mode, ctx));
            ulong lo = unchecked((ulong)r.dw0);
            ulong hi = unchecked((ulong)r.dw1);
            ulong f = unchecked((ulong)(long)ctx.exceptionFlagsInt());
            h = digestMix(h ^ lo);
            h = digestMix(h ^ hi);
            h = digestMix(h ^ f);
            i += 1;
        }
        return h;
    }

    [Fact]
    public void ResultDigests()
    {
        bool record = Environment.GetEnvironmentVariable("PARITY_DIGEST_RECORD") == "1";
        int failures = 0;
        int checked_ = 0;
        foreach (string line in File.ReadLines(Path.Combine(Rosetta.ResourcesPath, "digests.tsv")))
        {
            if ((line.Length == 0) || line.StartsWith("#"))
            {
                continue;
            }
            string[] f = line.Split('\t');
            Assert.True(f.Length == 5, "digests.tsv: bad line " + line);
            string got = digestLine(f[0], int.Parse(f[1]), int.Parse(f[2]), ulong.Parse(f[3])).ToString("x16");
            if (record || (f[4] == "-"))
            {
                output.WriteLine(f[0] + "\t" + f[1] + "\t" + f[2] + "\t" + f[3] + "\t" + got);
                continue;
            }
            if (got != f[4])
            {
                output.WriteLine("FAIL digest " + f[0] + " mode " + f[1] + ": expected " + f[4] + ", got " + got);
                failures += 1;
            }
            checked_ += 1;
        }
        Assert.True(record || (checked_ > 0), "digests.tsv: no recorded digests");
        Assert.Equal(0, failures);
    }
}

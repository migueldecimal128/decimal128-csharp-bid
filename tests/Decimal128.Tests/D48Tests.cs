using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48AddSub;
using static Decimal128.Internal.D48Compare;
using static Decimal128.Internal.D48Div;
using static Decimal128.Internal.D48Finalize;
using static Decimal128.Internal.D48Fma;
using static Decimal128.Internal.D48RoundToIntegral;
using static Decimal128.Internal.D48Sqrt;

namespace Decimal128.Tests;

// The D48 domain (D48CsharpWorkOrder.md Phase 2; Swift TestD48.swift, Java TestD48.java):
// every D48 operation against the Python decimal prec=48 oracle in resources/d48/ops.txt
// (22,505 vectors, from decimal128-workorder/d48-prototype/gen_d48_vectors.py), bit for
// bit -- sign, qExp and coefficient; a zero result only has to be zero (the domain has no
// -0 and no zero cohort). Plus the Zig prototype's unit tests, as Swift ported them.
// ops.txt is read from the resources submodule at run time (CS-11).
public class D48Tests
{
    private readonly ITestOutputHelper output;

    public D48Tests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private static readonly string OpsPath =
        Path.GetFullPath(Path.Combine(RosettaTests.ResourcesPath, "..", "d48", "ops.txt"));

    private static D48 d48(string s) => D128Parse.d48_parse(s);

    private static readonly BigInteger MASK64 = (BigInteger.One << 64) - 1;

    // A coefficient in decimal (test-only, through BigInteger).
    private static string decimalOf(params long[] dwsHighFirst)
    {
        BigInteger r = BigInteger.Zero;
        foreach (long dw in dwsHighFirst)
        {
            r = (r << 64) + (new BigInteger(dw) & MASK64);
        }
        return r.ToString();
    }

    private static string show(D48 v)
    {
        return (d48_signFlag(v) ? "-" : "") + decimalOf(v.coeffDw2, v.coeffDw1, v.coeffDw0) + "E" + d48_qExp(v);
    }

    private static bool sameD48(D48 got, D48 want)
    {
        if (d48_isZero(want))
        {
            return d48_isZero(got);
        }
        return (got.qExpAndSignBit == want.qExpAndSignBit) && (got.coeffDw0 == want.coeffDw0)
            && (got.coeffDw1 == want.coeffDw1) && (got.coeffDw2 == want.coeffDw2);
    }

    // Run `op args -> expected` lines; returns the vector count and the failing lines
    // with what D48 gave.
    private static (int Total, List<string> Failures) runVectors(IEnumerable<string> lines)
    {
        int total = 0;
        var failures = new List<string>();
        foreach (string line in lines)
        {
            if ((line.Length == 0) || line.StartsWith('#'))
            {
                continue;
            }
            string[] tok = line.Split(' ');
            string op = tok[0];
            int arrow = Array.IndexOf(tok, "->");
            var args = new List<D48>();
            for (int i = 1; i < arrow; i++)
            {
                args.Add(d48(tok[i]));
            }
            string expected = tok[arrow + 1];
            total += 1;
            bool ok;
            string got;
            switch (op)
            {
                case "cmp":
                {
                    int r = d48_cmpMag(args[0], args[1]);
                    ok = r == int.Parse(expected);
                    got = r.ToString();
                    break;
                }
                case "tol":
                {
                    long r = d48_toLongOrMin(args[0]);
                    ok = r == ((expected == "MIN") ? long.MinValue : long.Parse(expected));
                    got = r.ToString();
                    break;
                }
                default:
                {
                    D48 r = op switch
                    {
                        "add" => d48_add(args[0], args[1]),
                        "sub" => d48_subtract(args[0], args[1]),
                        "mul" => d48_multiply(args[0], args[1]),
                        "sqr" => d48_square(args[0]),
                        "div" => d48_divide(args[0], args[1]),
                        "fma" => d48_fma(args[0], args[1], args[2]),
                        "sqrt" => d48_sqrt(args[0]),
                        "rta" => d48_roundToIntegralTiesToAway(args[0]),
                        "rtn" => d48_roundToIntegralTowardNegative(args[0]),
                        _ => throw new InvalidDataException("unknown op " + op)
                    };
                    ok = sameD48(r, d48(expected));
                    got = show(r);
                    break;
                }
            }
            if (!ok)
            {
                failures.Add(line + "  got " + got);
            }
        }
        return (total, failures);
    }

    [Fact]
    public void matchesPythonDecimalPrec48Oracle()
    {
        var (total, failures) = runVectors(File.ReadLines(OpsPath));
        for (int i = 0; i < Math.Min(20, failures.Count); i++)
        {
            output.WriteLine("D48 FAIL: " + failures[i]);
        }
        output.WriteLine($"=== D48Tests ops.txt: {total} vectors, {failures.Count} failures ===");
        Assert.Equal(22_505, total);
        Assert.True(failures.Count == 0, $"{failures.Count} of {total} D48 vectors failed");
    }

    // The gate's bite check: a corrupted expected value is reported.
    [Fact]
    public void corruptedExpectedValueIsReported()
    {
        string good = "mul -82004105643687E169 10000000000000E-325 -> -820041056436870000000000000E-156";
        string bad = "mul -82004105643687E169 10000000000000E-325 -> -820041056436870000000000001E-156";
        Assert.Empty(runVectors(new[] { good }).Failures);
        Assert.Single(runVectors(new[] { bad }).Failures);
    }

    // ----- Zig prototype unit tests, ported (via Swift and Java) -----

    private static D48 f(bool sign, int qExp, string coeff) => d48((sign ? "-" : "") + coeff + "E" + qExp);

    private static U320 pow10(long c, int k) => U320Mul.mulPow10_320(new U320(c), k);

    [Fact]
    public void packUnpackSignQExpThreeLimbs()
    {
        string nines = new string('9', 48);
        D48 a = f(true, -1234, nines);
        Assert.Equal(-1234, d48_qExp(a));
        Assert.True(d48_signFlag(a));
        Assert.Equal(48, d48_digitLen(a));
        Assert.False(d48_signFlag(d48_negated(a)));
        Assert.True(d48_isZero(D48_ZERO));
    }

    [Fact]
    public void multiplyKeepsExactProductsRoundsWideOnes()
    {
        D48 z = d48_multiply(f(false, 2, "6"), f(true, 3, "7"));   // 6e2 * -7e3 = -42e5
        Assert.True(d48_signFlag(z) && (d48_qExp(z) == 5) && (show(z) == "-42E5"));
        // (10^48 - 1)^2 = 10^96 - 2*10^48 + 1 -> rounds to 99..98 (48 digits), qExp 48.
        D48 sq = d48_square(f(false, 0, new string('9', 48)));
        Assert.True((d48_digitLen(sq) == 48) && (d48_qExp(sq) == 48));
        Assert.Equal(new string('9', 47) + "8E48", show(sq));
        Assert.Equal("-9E0", show(d48_fromInt32(-9)));
    }

    [Fact]
    public void finalizeRoundsAndRescales()
    {
        // 49 nines -> 10^48 after rounding -> 10^47 at qExp 2.
        U320 nines49 = U320.sub_320_320x320(pow10(1L, 49), new U320(1L));
        Assert.Equal("1" + new string('0', 47) + "E2", show(d48_finalize_320(false, 0, nines49, Residue.EXACT)));
        // 10^95 + 5*10^47: drop 48 -> 10^47 (even), exactly half -> keep; with a sticky
        // incoming residue -> round up.
        U320 c = U320.add_320_320x320(pow10(1L, 95), pow10(5L, 47));
        Assert.Equal("1" + new string('0', 47) + "E48", show(d48_finalize_320(false, 0, c, Residue.EXACT)));
        Assert.Equal("1" + new string('0', 46) + "1E48", show(d48_finalize_320(false, 0, c, Residue.LT_HALF)));
    }

    [Fact]
    public void cmpMagAlignsExponents()
    {
        Assert.Equal(1, d48_cmpMag(f(false, 2, "5"), f(false, 0, "5")));
        Assert.Equal(0, d48_cmpMag(f(false, 0, "12"), f(false, -1, "120")));
        Assert.Equal(-1, d48_cmpMag(f(true, 0, "3"), f(false, 0, "9")));
        Assert.Equal(1, d48_cmpMag(f(false, 100000, "1"), f(false, -100000, "7")));   // huge gap
        Assert.Equal(-1, d48_cmpMag(D48_ZERO, f(false, -100000, "7")));
        Assert.Equal(0, d48_cmpMag(D48_ZERO, D48_ZERO));
    }

    [Fact]
    public void fmaBasicCancellationAndWorstCaseSum()
    {
        Assert.Equal("17E0", show(d48_fma(f(false, 0, "3"), f(false, 0, "4"), f(false, 0, "5"))));
        Assert.True(d48_isZero(d48_fma(f(false, 0, "3"), f(false, 0, "4"), f(true, 0, "12"))));
        // x = y = c = 10^48 - 1 at every exponent gap: the like-sign sum stays < 10^96.
        string nines = new string('9', 48);
        for (int gap = -200; gap <= 200; gap++)
        {
            D48 r = d48_fma(f(false, 0, nines), f(false, 0, nines), f(false, gap, nines));
            Assert.True(d48_digitLen(r) == 48, $"gap {gap}");
        }
    }

    [Fact]
    public void dividePadsExactQuotientsTo48Digits()
    {
        D48 r = d48_divide(f(false, 0, "6"), f(false, 0, "3"));   // 2*10^47 at qExp -47
        Assert.Equal("2" + new string('0', 47) + "E-47", show(r));
        Assert.Equal(new string('3', 48) + "E-48", show(d48_divide(f(false, 0, "1"), f(false, 0, "3"))));
        Assert.Equal("-" + new string('6', 47) + "7E-48", show(d48_divide(f(false, 0, "2"), f(true, 0, "3"))));
    }

    [Fact]
    public void squareRoot()
    {
        Assert.Equal(0, d48_sciExp(d48_sqrt(f(false, 0, "4"))));
        Assert.True(d48_isZero(d48_sqrt(D48_ZERO)));
        Assert.Equal("141421356237309504880168872420969807856967187538E-47", show(d48_sqrt(f(false, 0, "2"))));
    }

    [Fact]
    public void roundToIntegralAndToLong()
    {
        Assert.Equal("3E0", show(d48_roundToIntegralTiesToAway(f(false, -1, "25"))));
        Assert.Equal("-3E0", show(d48_roundToIntegralTiesToAway(f(true, -1, "25"))));
        Assert.Equal("2E0", show(d48_roundToIntegralTowardNegative(f(false, -1, "27"))));
        Assert.Equal("-3E0", show(d48_roundToIntegralTowardNegative(f(true, -1, "21"))));
        Assert.True(d48_isZero(d48_roundToIntegralTiesToAway(f(false, -200, "7"))));
        Assert.Equal("-1E0", show(d48_roundToIntegralTowardNegative(f(true, -200, "7"))));
        Assert.Equal(0L, d48_toLongOrMin(D48_ZERO));
        Assert.Equal(500L, d48_toLongOrMin(f(false, 2, "5")));
        Assert.Equal(-42L, d48_toLongOrMin(f(true, 0, "42")));
        Assert.Equal(long.MinValue, d48_toLongOrMin(f(false, -1, "25")));
        Assert.Equal(1L, d48_toLongOrMin(f(false, -2, "100")));
        Assert.Equal(long.MinValue, d48_toLongOrMin(f(true, 0, "9223372036854775808")));   // -2^63 itself
    }
}

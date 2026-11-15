using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48RoundToIntegral;
using static Decimal128.Internal.D128ExpD48;
using static Decimal128.Internal.D128LogD48;

namespace Decimal128.Tests;

// D48 kernel error bounds (D48CsharpWorkOrder.md Phase 3, CS-11; Swift
// TestD48Bounds.swift, Java TestD48Bounds.java, Zig d48_bounds_test.zig): for every
// resources/d48/transc_truth.txt line (130-digit truth from Python decimal), the error of
// the D48 kernel value in units of its last digit. Each per-function count must equal
// the Zig prototype's and each maximum must be at or below it (exp 400 / 42, exp10
// 378 / 41, ln 400 / 93, log10 400 / 42, pow 400 / 3,764), and every value must be under the bound the boundary test assumes
// (10^4; pow 10^4 + 1000*|u|). Runs on the D48 kernels directly, so it needs no switch.
public class D48BoundsTests
{
    private readonly ITestOutputHelper output;

    public D48BoundsTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private readonly record struct Big(bool Neg, BigInteger C, int Q);

    private static Big parseBig(string tok)
    {
        bool neg = tok.StartsWith('-');
        string body = neg ? tok.Substring(1) : tok;
        int e = body.IndexOf('E');
        return new Big(neg, BigInteger.Parse(body.Substring(0, e)), int.Parse(body.Substring(e + 1)));
    }

    private static readonly BigInteger MASK64 = (BigInteger.One << 64) - 1;

    private static BigInteger coeff(D48 z)
    {
        return ((new BigInteger(z.coeffDw2) & MASK64) << 128) | ((new BigInteger(z.coeffDw1) & MASK64) << 64)
             | (new BigInteger(z.coeffDw0) & MASK64);
    }

    // |R - truth| in units of R's last digit (rounded up), R = coeff*10^qExp; a huge
    // sentinel on a sign mismatch or an absurd exponent spread.
    private static BigInteger unitsOff(bool neg, BigInteger c, int qExp, Big t)
    {
        BigInteger huge = BigInteger.One << 1000;
        if (neg != t.Neg)
        {
            return huge;
        }
        int m = Math.Min(qExp, t.Q);
        if ((qExp - m > 250) || (t.Q - m > 250))
        {
            return huge;
        }
        BigInteger a = c * BigInteger.Pow(10, qExp - m);
        BigInteger b = t.C * BigInteger.Pow(10, t.Q - m);
        BigInteger diff = BigInteger.Abs(a - b);
        BigInteger unit = BigInteger.Pow(10, qExp - m);
        return (diff + unit - 1) / unit;
    }

    // Zig prototype (decimal128-zig d48_bounds_test.zig, 2026-11-09): count and
    // maximum error per function on the same vectors.
    private static readonly Dictionary<string, (int N, int Max)> ZIG = new()
    {
        ["exp"] = (400, 42), ["exp10"] = (378, 41), ["ln"] = (400, 93), ["log10"] = (400, 42), ["pow"] = (400, 3764),
    };

    [Fact]
    public void kernelErrorsAtOrBelowZigMaxima()
    {
        string path = Path.GetFullPath(Path.Combine(Rosetta.ResourcesPath, "..", "d48", "transc_truth.txt"));
        var n = new Dictionary<string, int>();
        var maxErr = new Dictionary<string, BigInteger>();
        int over = 0;
        BigInteger bound = 10_000;
        foreach (string line in File.ReadLines(path))
        {
            if ((line.Length == 0) || line.StartsWith('#'))
            {
                continue;
            }
            string[] tok = line.Split(' ');
            string fn = tok[0];
            d128 x = D128Parse.d128_parseOrNaN(tok[1]);
            d128 y = default;
            int arrow = 2;
            if (tok[2] != "->")
            {
                y = D128Parse.d128_parseOrNaN(tok[2]);
                arrow = 3;
            }
            Big truth = parseBig(tok[arrow + 1]);
            D48 x48 = d48_fromD128(x, d128.d128_signFlag(x));

            BigInteger err;
            BigInteger limit = bound;
            switch (fn)
            {
                case "exp":
                {
                    if (d128.d128_sciExp(x) >= 6)
                    {
                        continue;
                    }
                    Scaled s = expScaled_d48(x);
                    err = unitsOff(false, coeff(s.z), d48_qExp(s.z) + s.n, truth);
                    break;
                }
                case "exp10":
                {
                    if (d48_toLongOrMin(x48) != long.MinValue)
                    {
                        continue;   // exact integer power
                    }
                    Scaled s = exp10Scaled_d48(x48);
                    err = unitsOff(false, coeff(s.z), d48_qExp(s.z) + s.n, truth);
                    break;
                }
                case "ln":
                case "log10":
                {
                    D48 r = d48_logMagnitude(x48, fn == "log10");
                    err = unitsOff(d48_signFlag(r), coeff(r), d48_qExp(r), truth);
                    break;
                }
                case "pow":
                {
                    D48 u = d48_multiply(d48_fromD128(y, d128.d128_signFlag(y)), d48_logMagnitude(x48, true));
                    if (d48_toLongOrMin(u) != long.MinValue)
                    {
                        continue;
                    }
                    Scaled s = exp10Scaled_d48(u);
                    err = unitsOff(false, coeff(s.z), d48_qExp(s.z) + s.n, truth);
                    limit = bound + 1000 * BigInteger.Pow(10, Math.Max(0, d48_sciExp(u) + 1));
                    break;
                }
                default:
                    throw new InvalidDataException("unknown fn " + fn);
            }
            n[fn] = n.GetValueOrDefault(fn) + 1;
            if (err > maxErr.GetValueOrDefault(fn))
            {
                maxErr[fn] = err;
            }
            if (err > limit)
            {
                over += 1;
            }
        }
        foreach (string fn in new[] { "exp", "exp10", "ln", "log10", "pow" })
        {
            BigInteger m = maxErr.GetValueOrDefault(fn);
            var zig = ZIG[fn];
            output.WriteLine($"BOUNDS {fn}: n={n.GetValueOrDefault(fn)} D48 max {m} units (Zig: n={zig.N} max {zig.Max})");
            Assert.True(n.GetValueOrDefault(fn) == zig.N, $"{fn} vector count");
            Assert.True(m <= zig.Max, $"{fn} max {m} above Zig's {zig.Max}");
        }
        Assert.True(over == 0, $"{over} kernel values outside the boundary-test bound");
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using Decimal128.Internal;
using Xunit;

namespace Decimal128.Tests;

// The 8-digit path of d128_format and d128_formatInto (a coefficient below 10^8, qExp
// from -6 to 0, auto and engineering styles) against the general writer
// (renderDecimalFull), text and length.
public class Format8DigitPathTests
{
    private static d128 Make(bool sign, int qExp, long c) =>
        d128.d128_negate(D128LogBScaleB.d128_fromInt64QExp_ctxnull(c, qExp, null), sign);

    // Compares both entries with renderDecimalFull for one coefficient, at every qExp
    // from -7 to 1 (the range and one past each end), both signs, auto and engineering.
    private static void Check(long c, char[] buf)
    {
        char[] general = new char[D128Print.FORMAT_INTO_ROOM];
        for (int qExp = -7; qExp <= 1; qExp++)
        {
            for (int sign = 0; sign < 2; sign++)
            {
                d128 x = Make(sign == 1, qExp, c);
                foreach (int style in new[] { D128Print.FORMAT_AUTO, D128Print.FORMAT_ENGINEERING })
                {
                    int wantLength = D128Print.renderDecimalFull(general, x, style);
                    string want = new string(general, 0, wantLength);
                    string got = D128Print.d128_format(x, style);
                    if (got != want)
                    {
                        Assert.Fail($"d128_format c={c} qExp={qExp} sign={sign} style={style}: got \"{got}\" want \"{want}\"");
                    }
                    int n = D128Print.d128_formatInto(buf, x, style);
                    string into = new string(buf, 0, n);
                    if (into != want)
                    {
                        Assert.Fail($"d128_formatInto c={c} qExp={qExp} sign={sign} style={style}: got \"{into}\" ({n}) want \"{want}\"");
                    }
                }
            }
        }
    }

    [Fact]
    public void everyCoefficientBelow200000()
    {
        char[] buf = new char[D128Print.FORMAT_INTO_ROOM];
        for (long c = 0; c < 200000; c++)
        {
            Check(c, buf);
        }
    }

    // The edges of each power of ten to 10^9, and pseudo-random coefficients below 10^8.
    [Fact]
    public void powerOfTenEdgesAndRandomCoefficients()
    {
        char[] buf = new char[D128Print.FORMAT_INTO_ROOM];
        long p = 1;
        for (int k = 0; k <= 9; k++)
        {
            for (long d = -3; d <= 3; d++)
            {
                if (p + d >= 0)
                {
                    Check(p + d, buf);
                }
            }
            p *= 10;
        }
        ulong r = 0x9E3779B97F4A7C15UL;
        for (int i = 0; i < 100000; i++)
        {
            r ^= r << 13;
            r ^= r >> 7;
            r ^= r << 17;
            Check((long)(r % 100000000UL), buf);
        }
    }
}

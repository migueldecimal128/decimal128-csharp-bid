// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
//
// Exhaustively verifies that calcBExpMin / calcBExpMax match the true
// floor/ceil values computed via double arithmetic, for every combination
// of bitLen in 0..255 and qExp in -7000..7000, and that the resulting
// interval width is always 0 or 1.

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.BExpMinMax;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

public class BExpMinMaxTests
{
    private static readonly double LOG2_10_DOUBLE = 3.32192809488736234787;

    private static int trueBExpMin(int bitLen, int qExp)
    {
        if (bitLen == 0)
        {
            return 0;
        }
        double x = (bitLen - 1) + qExp * LOG2_10_DOUBLE;
        return (int) Math.Floor(x);
    }

    private static int trueBExpMax(int bitLen, int qExp)
    {
        if (bitLen == 0)
        {
            return 0;
        }
        double x = bitLen + qExp * LOG2_10_DOUBLE;
        return (int) Math.Ceiling(x) - 1;
    }

    // 256 x 14,001 cases.
    [Fact]
    public void exhaustive()
    {
        for (int bitLen = 0; bitLen <= 255; bitLen++)
        {
            for (int qExp = -7000; qExp <= 7000; qExp++)
            {
                int min1 = calcBExpMin(bitLen, qExp);
                int max1 = calcBExpMax(bitLen, qExp);
                if (min1 != trueBExpMin(bitLen, qExp))
                {
                    Check.Equal(trueBExpMin(bitLen, qExp), min1, "bExpMin mismatch at bitLen=" + bitLen + " qExp=" + qExp);
                }
                if (max1 != trueBExpMax(bitLen, qExp))
                {
                    Check.Equal(trueBExpMax(bitLen, qExp), max1, "bExpMax mismatch at bitLen=" + bitLen + " qExp=" + qExp);
                }
                int delta = max1 - min1;
                if (delta < 0 || delta > 1)
                {
                    Assert.Fail("delta out of range at bitLen=" + bitLen + " qExp=" + qExp + ": " + delta);
                }
            }
        }
    }
}

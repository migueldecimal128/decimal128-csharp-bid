// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// d128_toUInt64TowardZero_ctxnull: truncate toward zero to UInt64; returns 0 and
// raises invalidOperation out of [0, UInt64.max]. Quiet on a discarded fraction
// (the non-exact toward-zero form, mirroring d128_toInt64TowardZero_ctxnull).
// Mirrors the Swift TestToUInt64 boundary cases. Values are built via the core
// string parser so decimal boundaries are exact.

using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class ToUInt64Tests
{
    private static d128 d(string s) => D128Parse.d128_parseOrNaN(s);
    private static ulong u(string s) => D128ToIntegral.d128_toUInt64TowardZero_ctxnull(d(s), null);

    [Fact]
    public void ToUInt64_Valid()
    {
        Assert.Equal(0UL, u("0"));
        Assert.Equal(0UL, u("-0"));                                        // -0 -> 0
        Assert.Equal(1UL, u("1"));
        Assert.Equal(3UL, u("3.7"));                                       // truncates toward zero
        Assert.Equal(0UL, u("-0.3"));                                      // (-1, 0] -> 0
        Assert.Equal(255UL, u("255"));
        Assert.Equal(1000UL, u("1E3"));                                    // coeff x 10^qExp
        Assert.Equal(9223372036854775807UL, u("9223372036854775807"));     // Int64.max
        Assert.Equal(9223372036854775808UL, u("9223372036854775808"));     // > Int64.max, valid unsigned
        Assert.Equal(10000000000000000000UL, u("10000000000000000000"));   // 1e19 < 2^64
        Assert.Equal(18446744073709551615UL, u("18446744073709551615"));   // UInt64.max
        Assert.Equal(18446744073709551615UL, u("18446744073709551615.9")); // truncates to max
    }

    [Fact]
    public void ToUInt64_Invalid_ReturnsZeroAndSignals()
    {
        foreach (string s in new[] { "-1", "-3.7", "18446744073709551616", "1E20", "1E100", "NaN", "Infinity", "-Infinity" })
        {
            context ctx = context.newContext();
            ulong r = D128ToIntegral.d128_toUInt64TowardZero_ctxnull(d(s), ctx);
            Assert.True((r == 0UL), $"{s}: expected 0 sentinel");
            Assert.True(ctx.isSet(Exception754.EXC754_INVALID_OPERATION), $"{s}: expected invalidOperation");
        }
    }

    [Fact]
    public void ToUInt64_InRangeDoesNotSignalInvalid()
    {
        context ctx = context.newContext();
        _ = D128ToIntegral.d128_toUInt64TowardZero_ctxnull(d("18446744073709551615"), ctx);
        _ = D128ToIntegral.d128_toUInt64TowardZero_ctxnull(d("3.7"), ctx);   // fraction discarded quietly
        Assert.False(ctx.isSet(Exception754.EXC754_INVALID_OPERATION));
    }
}

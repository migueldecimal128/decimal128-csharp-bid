// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// round05Up_fromTowardZero: the last-digit fix that turns a toward-zero result
// into the round-05up result.
public class Round05UpTests
{
    private sealed record DigitCase(long coeff, bool sign, bool inexact, bool expectedUp);

    // The toward-zero result gains one unit only when it is inexact and its last
    // digit is 0 or 5, either sign.
    private static readonly DigitCase[] digitCases =
    {
        new DigitCase(0, false, true, true),
        new DigitCase(5, true, true, true),
        new DigitCase(10, true, true, true),
        new DigitCase(15, false, true, true),
        new DigitCase(1, false, true, false),
        new DigitCase(4, true, true, false),
        new DigitCase(6, false, true, false),
        new DigitCase(9, true, true, false),
        new DigitCase(0, false, false, false),
        new DigitCase(5, true, false, false),
        new DigitCase(10, true, false, false),
        new DigitCase(15, false, false, false),
        new DigitCase(1, false, false, false),
        new DigitCase(4, true, false, false),
        new DigitCase(6, false, false, false),
        new DigitCase(9, true, false, false)
    };

    [Fact]
    public void round05UpLastDigit()
    {
        foreach (DigitCase tc in digitCases)
        {
            d128 t = d128.d128Pack(tc.sign, -3, tc.coeff, 0);
            d128 r = round05Up_fromTowardZero(t, tc.inexact);
            long expected = tc.coeff + ((tc.expectedUp) ? 1 : 0);
            Check.Equal(true, d128.d128_bitwiseEQ(r, d128.d128Pack(tc.sign, -3, expected, 0)), tc.ToString());
        }
    }

    private sealed record WideCase(long dw0, long dw1, bool multipleOf5);

    // The last-digit test reads the whole coefficient (dw1:dw0), not just its low
    // word: 2^64 = 1 (mod 5), so the high word changes the answer.
    private static readonly WideCase[] wideCases =
    {
        new WideCase(unchecked((long)0x0UL), unchecked((long)0x1UL), false) /* 2^64 */,
        new WideCase(unchecked((long)0x4UL), unchecked((long)0x1UL), true) /* 2^64 + 4 */,
        new WideCase(unchecked((long)0xFFFF_FFFF_FFFF_FFFFUL), unchecked((long)0x0UL), true) /* 2^64 - 1 */,
        new WideCase(unchecked((long)0x5UL), unchecked((long)0x3UL), false) /* 3*2^64 + 5 */,
        new WideCase(unchecked((long)0x2UL), unchecked((long)0x3UL), true) /* 3*2^64 + 2 */,
        new WideCase(unchecked((long)0x35C9_ADC5_DEA0_0000UL), unchecked((long)0x36UL), true) /* 10^21 */,
        new WideCase(unchecked((long)0x35C9_ADC5_DEA0_0001UL), unchecked((long)0x36UL), false) /* 10^21 + 1 */,
        new WideCase(unchecked((long)0x378D_8E63_FFFF_FFFBUL), unchecked((long)0x1_ED09_BEAD_87C0UL), true) /* 10^34 - 5 */,
        new WideCase(unchecked((long)0x378D_8E63_FFFF_FFFFUL), unchecked((long)0x1_ED09_BEAD_87C0UL), false) /* 10^34 - 1 */
    };

    [Fact]
    public void round05UpWideCoefficient()
    {
        foreach (WideCase tc in wideCases)
        {
            d128 r = round05Up_fromTowardZero(d128.d128Pack(false, 0, tc.dw0, tc.dw1), true);
            U128 e = (tc.multipleOf5) ? U128Arith.add_128_128x128(tc.dw0, tc.dw1, 1, 0) : U128Arith.add_128_128x128(tc.dw0, tc.dw1, 0, 0);
            Check.Equal(true, d128.d128_bitwiseEQ(r, d128.d128Pack(false, 0, e.dw0, e.dw1)), tc.ToString());
        }
    }

    // Non-finite results pass through, even when inexact.
    [Fact]
    public void round05UpNonFinite()
    {
        Check.Equal(true, d128.d128_bitwiseEQ(round05Up_fromTowardZero(d128.D128_POS_INFINITY, true), d128.D128_POS_INFINITY), "inf");
        Check.Equal(true, d128.d128_bitwiseEQ(round05Up_fromTowardZero(d128.D128_QNAN0, true), d128.D128_QNAN0), "nan");
    }
}

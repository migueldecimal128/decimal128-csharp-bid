// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// Ported from Swift TestU256DivPow10.swift. Exercises the Core div_256_pow10
// dispatch (barrett single-step, barrett-loop, and the 128-bit fall-through)
// across all four residue cases and dividends up to 77 digits.
//
// The 128-bit quotient is rendered for comparison as a decimal string (TestSupport.dec).
public class U256DivPow10Tests
{
    private sealed record TC(string dividend, int pow10, string quotient, Residue residue)
    {
        public override string ToString()
        {
            return "dividend=" + dividend + " pow10=" + pow10
                + " quotient=" + quotient + " residue=" + residue;
        }
    }

    static string nines(int n)
    {
        return string.Concat(Enumerable.Repeat("9", n));
    }

    static string zeros(int n)
    {
        return string.Concat(Enumerable.Repeat("0", n));
    }

    private static readonly TC[] tcs =
    {
            // pow10 == 0: divisor is 1, remainder always 0 -> always exact.
            new TC("0", 0, "0", Residue.RESIDUE_EXACT),
            new TC("1234", 0, "1234", Residue.RESIDUE_EXACT),

            // pow10 == 1: divisor 10, half = 5.
            new TC("1230", 1, "123", Residue.RESIDUE_EXACT),
            new TC("1231", 1, "123", Residue.RESIDUE_LT_HALF),
            new TC("1234", 1, "123", Residue.RESIDUE_LT_HALF),
            new TC("1235", 1, "123", Residue.RESIDUE_HALF),
            new TC("1236", 1, "123", Residue.RESIDUE_GT_HALF),
            new TC("1239", 1, "123", Residue.RESIDUE_GT_HALF),

            // pow10 == 3: divisor 1000, half = 500.
            new TC("1234000", 3, "1234", Residue.RESIDUE_EXACT),
            new TC("1234001", 3, "1234", Residue.RESIDUE_LT_HALF),
            new TC("1234499", 3, "1234", Residue.RESIDUE_LT_HALF),
            new TC("1234500", 3, "1234", Residue.RESIDUE_HALF),
            new TC("1234501", 3, "1234", Residue.RESIDUE_GT_HALF),
            new TC("1234999", 3, "1234", Residue.RESIDUE_GT_HALF),

            // pow10 == 19: 38-digit dividends -> 19-digit quotients. Half = 5*10^18.
            new TC("12345678901234567890000000000000000000", 19, "1234567890123456789", Residue.RESIDUE_EXACT),
            new TC("12345678901234567890000000000000000001", 19, "1234567890123456789", Residue.RESIDUE_LT_HALF),
            new TC("12345678901234567895000000000000000000", 19, "1234567890123456789", Residue.RESIDUE_HALF),
            new TC("12345678901234567899999999999999999999", 19, "1234567890123456789", Residue.RESIDUE_GT_HALF),

            // pow10 == 1: 40-digit dividends -> 39-digit quotients (just under U128 max).
            new TC("1234567890123456789012345678901234567890", 1,
                "123456789012345678901234567890123456789", Residue.RESIDUE_EXACT),
            new TC("1234567890123456789012345678901234567895", 1,
                "123456789012345678901234567890123456789", Residue.RESIDUE_HALF),
            new TC("1234567890123456789012345678901234567899", 1,
                "123456789012345678901234567890123456789", Residue.RESIDUE_GT_HALF),

            // Large U256 dividends up to 77 digits.
            new TC(nines(57), 19, nines(38), Residue.RESIDUE_GT_HALF),
            new TC(nines(38) + "5" + zeros(18), 19, nines(38), Residue.RESIDUE_HALF),
            new TC(nines(38) + zeros(19), 19, nines(38), Residue.RESIDUE_EXACT),

            // pow10 > 19 (barrett-loop paths).
            new TC(nines(58), 20, nines(38), Residue.RESIDUE_GT_HALF),
            new TC(nines(77), 39, nines(38), Residue.RESIDUE_GT_HALF),
            new TC(nines(77), 43, nines(34), Residue.RESIDUE_GT_HALF),
            new TC(nines(34) + "5" + zeros(42), 43, nines(34), Residue.RESIDUE_HALF),
            new TC(nines(34) + zeros(43), 43, nines(34), Residue.RESIDUE_EXACT)
    };

    [Fact]
    public void testU256DivPow10()
    {
        foreach (TC tc in tcs)
        {
            U256 dividend = u256Of(tc.dividend);
            quot128Residue qr = div_256_pow10_q128res(dividend, tc.pow10);
            string quotient = dec(new U256(qr.quotDw0, qr.quotDw1, 0, 0));
            Check.Equal(tc.quotient, quotient, "quotient mismatch: " + tc);
            Check.Equal(tc.residue, qr.residue, "residue mismatch: " + tc);
        }
    }
}

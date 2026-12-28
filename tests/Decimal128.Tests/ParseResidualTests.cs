// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.D128Parse;

namespace Decimal128.Tests;

// What remains here is the handful of reject cases the space-delimited native grammar
// cannot carry: an operand that IS empty or contains whitespace can't be written as a
// single native token. These pin that the strict parser rejects them (ok = false, never
// a NaN-on-error).
public class ParseResidualTests
{
    [Theory]
    [InlineData("")]        // empty string
    [InlineData("1 ")]      // trailing space after a valid number
    [InlineData("nan 1")]   // space between the NaN word and its payload
    public void rejectsWhitespaceOrEmpty(string input)
    {
        (d128 _, bool ok) = d128_parse(input);
        Assert.False(ok, "d128_parse(\"" + input + "\") expected to fail (empty/whitespace), but succeeded");
    }
}

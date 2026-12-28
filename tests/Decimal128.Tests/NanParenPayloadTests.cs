// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The parenthesised NaN payload -- NanParenPayloadWorkOrder.md §5.
//
// "NaN(123)" is an alternative spelling of "NaN123", positional and balanced:
// the '(' must follow the word immediately, at least one digit must appear,
// and the ')' must be the last character of the input. The two spellings are
// required to produce bit-identical values, so every acceptance case here
// asserts against its bare twin rather than against a second table of expected
// encodings -- the forms cannot drift apart.
//
// The reject set fails as PARSE_STATUS_FAILURE_PARSING_NAN, which the boundary API
// surfaces only as a false ok; ParseStatus does not cross d128_parse.

using Xunit;
using Decimal128.Internal;

namespace Decimal128.Tests;

public class NanParenPayloadTests
{
    // Parenthesised spelling paired with the bare spelling it must equal.
    public static TheoryData<string, string> EquivalentPairs => new()
    {
        { "NaN(123)", "NaN123" },
        { "sNaN(5)", "sNaN5" },
        { "-qNaN(7)", "-qNaN7" },
        { "nan(0)", "nan0" },
        { "NaN(0001)", "NaN0001" },
        { "-sNaN(45)", "-sNaN45" },
    };

    [Theory]
    [MemberData(nameof(EquivalentPairs))]
    public void ParenFormEqualsBareForm(string parenSpelling, string bareSpelling)
    {
        (d128 paren, bool okP) = D128Parse.d128_parse(parenSpelling);
        (d128 bare, bool okB) = D128Parse.d128_parse(bareSpelling);
        Assert.True(okP, $"d128_parse(\"{parenSpelling}\") expected to succeed");
        Assert.True(okB, $"d128_parse(\"{bareSpelling}\") expected to succeed");
        Assert.True(d128.d128_bitwiseEQ(paren, bare),
            $"\"{parenSpelling}\" and \"{bareSpelling}\" must encode identically");
    }

    [Theory]
    [InlineData("NaN()")]      // no digit inside the parentheses
    [InlineData("NaN(")]       // unbalanced, no digit
    [InlineData("NaN(1")]      // unbalanced
    [InlineData("NaN(1]")]     // mismatched closer
    [InlineData("NaN(1)2(3)")] // the legacy base read this as payload 123; not this form
    [InlineData("NaN(1)x")]    // ')' is not the last character
    [InlineData("NaN)1(")]     // reversed
    [InlineData("NaN (1)")]    // '(' does not follow the word immediately
    [InlineData("NaN[1]")]     // square brackets are not this form
    [InlineData("NaN{1}")]     // curly braces are not this form
    [InlineData("NaN(abc)")]   // the payload alphabet is decimal digits, not strtod's
    [InlineData("NaN(0x1c8)")] // likewise
    [InlineData("NaN(1_2)")]   // the underscore separator does not reach NaN payloads
    public void RejectsMalformedParenPayload(string input)
    {
        (_, bool ok) = D128Parse.d128_parse(input);
        Assert.False(ok, $"d128_parse(\"{input}\") expected to fail, but succeeded");
    }

    // The spellings the restructured digit loop must not regress.
    [Theory]
    [InlineData("NaN")]
    [InlineData("nan")]
    [InlineData("-NaN")]
    [InlineData("qNaN")]
    [InlineData("sNaN")]
    [InlineData("-sNaN")]
    [InlineData("NaN123")]
    [InlineData("qNaN7")]
    [InlineData("sNaN5")]
    [InlineData("-sNaN45")]
    [InlineData("NaN0")]
    public void BareSpellingsStillParse(string input)
    {
        (_, bool ok) = D128Parse.d128_parse(input);
        Assert.True(ok, $"d128_parse(\"{input}\") expected to succeed");
    }

    // Rendering never emits parentheses -- a value parsed from the parenthesised
    // form prints back in the bare form.
    [Theory]
    [InlineData("NaN(123)", "NaN123")]
    [InlineData("-sNaN(45)", "-sNaN45")]
    [InlineData("NaN(0001)", "NaN1")]
    [InlineData("NaN(0)", "NaN")]
    public void RendersBare(string input, string expected)
    {
        Assert.Equal(expected,
            D128Print.d128_format(D128Parse.d128_parseOrNaN(input), D128Print.FORMAT_AUTO));
    }

    // The 33-digit limit counts digits AS WRITTEN, inside the parentheses
    // exactly as it counts bare ones: 34 digits is non-canonical and reads as
    // payload zero (IEEE 754-2019 §3.5.2).
    [Fact]
    public void DigitLimitCountsAsWritten()
    {
        string nines33 = new string('9', 33);
        string nines34 = new string('9', 34);

        (d128 paren33, bool ok1) = D128Parse.d128_parse("NaN(" + nines33 + ")");
        (d128 bare33, bool ok2) = D128Parse.d128_parse("NaN" + nines33);
        (d128 paren34, bool ok3) = D128Parse.d128_parse("NaN(" + nines34 + ")");
        Assert.True(ok1 && ok2 && ok3, "33/34-digit paren payloads must parse");

        Assert.True(d128.d128_bitwiseEQ(paren33, bare33),
            "33-digit paren payload must equal its bare twin");
        U128 payload33 = d128.d128_nanPayload(paren33);
        Assert.True(payload33.dw0 != 0 || payload33.dw1 != 0, "33-digit payload must be kept");

        U128 payload34 = d128.d128_nanPayload(paren34);
        Assert.True(payload34.dw0 == 0 && payload34.dw1 == 0,
            "34-digit payload is non-canonical and must read as zero");
    }
}

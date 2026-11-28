// Parse a decimal128 (and the exact 48-digit D48, d48_parse) from text. Accepts an
// optional sign, a coefficient with an optional '.', an optional 'E'/'e' exponent, '_'
// digit separators, Inf / Infinity, and NaN / qNaN / sNaN with an optional decimal
// payload (words case-insensitive). `d128_parse_ctxnull` is the general body: on
// syntactic failure it returns null and signals invalidOperation on a non-null context.
// `d128_parseOrNaN` is best effort: a quiet NaN on failure, never null.
//
// Holder structs replace multiple return values: each packet fully describes its
// layer's output, so callers never carry loose locals alongside the status.

#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// String → decimal128 parsing. Builds and correctly-rounds a finite value
// (needs core finalize), or recognizes Infinity/NaN. d128_parse returns ok=false
// on syntactic failure (Swift's nil); d128_parseOrNaN is best-effort.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D128Constants;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.ResidueClassify;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal struct d128ParseResult
{
    public ParseStatus status;
    public d128 value;

    public d128ParseResult(ParseStatus status, d128 value)
    {
        this.status = status;
        this.value = value;
    }
}

internal struct finiteParseResult
{
    public ParseStatus status;
    public bool sign;
    public int qExp;
    public U128 coeff;
    public Residue residue;

    public finiteParseResult(ParseStatus status, bool sign, int qExp, U128 coeff, Residue residue)
    {
        this.status = status;
        this.sign = sign;
        this.qExp = qExp;
        this.coeff = coeff;
        this.residue = residue;
    }
}

internal static class D128Parse
{
    private static d128ParseResult d128ParseResultSuccess(d128 value)
    {
        return new d128ParseResult(ParseStatus.PS_SUCCESS, value);
    }

    private static d128ParseResult d128ParseResultFailure(ParseStatus status)
    {
        return new d128ParseResult(status, d128.D128_QNAN0);
    }

    private static finiteParseResult finiteParseResultFailure(ParseStatus status)
    {
        return new finiteParseResult(status, false, 0, new U128(0), Residue.EXACT);
    }

    // --- parse (boundary API) ---

    // Parse a `D128`, observing parse flags on `ctx` when non-nil. `ctx == nil`
    // means a quiet parse. Returns `nil` on syntactic failure.
    public static (d128, bool) d128_parse_ctxnull(string s, context? ctxnull)
    {
        txt t = new txt(s);
        d128ParseResult r = parseDec34_ctxnull(ref t, ctxnull);
        if (r.status == ParseStatus.PS_SUCCESS)
        {
            return (r.value, true);
        }
        verify("", d128.d128_isNAN(r.value));
        ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_PARSE_MALFORMED, d128.D128_QNAN0);
        return (d128.D128_QNAN0, false);
    }

    // Parse a `D128` using the default decimal128 context (tiesToEven, no flag
    // sink). Returns `nil` on syntactic failure.
    public static (d128, bool) d128_parse(string s)
    {
        return d128_parse_ctxnull(s, null);
    }

    // Parse a `D128`, observing flags raised during parsing on `ctx`.
    public static (d128, bool) d128_parse_ctx(string s, context ctx)
    {
        return d128_parse_ctxnull(s, ctx);
    }

    // Parse, or return a quiet NaN on failure ("best effort", never `nil`).
    public static d128 d128_parseOrNaN(string s)
    {
        var (d, ok) = d128_parse(s);
        return ok ? d : d128.D128_QNAN0;
    }

    // Parse a `D48` exactly: an optional sign, digits with at most one '.', an
    // optional exponent; at most 48 significant digits. Traps on malformed or
    // inexact input. A zero parses to D48_ZERO (no -0).
    public static D48 d48_parse(string s)
    {
        int i = 0;
        bool sign = false;
        if ((i < s.Length) && ((s[i] == ascii_plus) || (s[i] == ascii_minus)))
        {
            sign = s[i] == ascii_minus;
            i += 1;
        }
        U320 coeff = U320.zero;
        int sigDigits = 0;
        bool anyDigit = false;
        int fracDigits = 0;
        bool hasDot = false;
        while (i < s.Length)
        {
            char ch = s[i];
            if ((ch >= ascii_0) && (ch <= ascii_9))
            {
                anyDigit = true;
                if (hasDot) { fracDigits += 1; }
                if (!coeff.isZero || (ch != ascii_0)) { sigDigits += 1; }
                if (sigDigits > 48) { impossible("D48 parse: more than 48 significant digits"); }
                coeff = U320.add_320_320x64(U320Mul.mulPow10_320(coeff, 1), ch - ascii_0);
            }
            else if ((ch == ascii_dot) && !hasDot)
            {
                hasDot = true;
            }
            else
            {
                break;
            }
            i += 1;
        }
        if (!anyDigit) { impossible("D48 parse error"); }
        int exp = 0;
        if ((i < s.Length) && ((s[i] == 'e') || (s[i] == 'E')))
        {
            i += 1;
            bool expSign = false;
            if ((i < s.Length) && ((s[i] == ascii_plus) || (s[i] == ascii_minus)))
            {
                expSign = s[i] == ascii_minus;
                i += 1;
            }
            int start = i;
            while ((i < s.Length) && (s[i] >= ascii_0) && (s[i] <= ascii_9))
            {
                exp = exp * 10 + (s[i] - ascii_0);
                if (exp > 1_000_000_000) { impossible("D48 parse: exponent out of range"); }
                i += 1;
            }
            if (i == start) { impossible("D48 parse error"); }
            if (expSign) { exp = -exp; }
        }
        if (i != s.Length) { impossible("D48 parse error"); }
        if (coeff.isZero) { return D48.D48_ZERO; }   // the internal domain has no -0
        return D48.d48_fromSignQExp_160(sign, exp - fracDigits, coeff.u192);
    }

    private struct txt
    {
        private readonly string s;
        private int pos;

        public txt(string str)
        {
            s = str;
            pos = 0;
        }

        public byte nextChar()
        {
            if (pos < s.Length)
            {
                char ch = s[pos];
                pos += 1;
                return (byte)ch;
            }
            return 0;
        }

        public byte nextCharLowercase()
        {
            if (pos < s.Length)
            {
                char ch = s[pos];
                pos += 1;
                return (byte)(ch | 0x20);
            }
            return 0;
        }
    }

    private static d128ParseResult parseDec34_ctxnull(ref txt t, context? ctxnull)
    {
        byte chFirst = t.nextChar();
        byte ch = chFirst;
        bool sign = ch == ascii_minus;
        if (ch == ascii_plus || ch == ascii_minus)
        {
            ch = t.nextChar();
        }
        if ((ch >= ascii_0 && ch <= ascii_9) || ch == ascii_dot)
        {
            finiteParseResult r = parseFiniteValueText(sign, ch, ref t, 34);
            if (r.status == ParseStatus.PS_SUCCESS)
            {
                Round rounding = Round.ROUND_TIES_TO_EVEN;
                if (ctxnull != null)
                {
                    rounding = ctxnull.round;
                }
                if (rounding == Round.ROUND_05_UP)
                {
                    // Cold route: toward zero, then fix the last digit (Round05Up.cs).
                    context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
                    d128 truncated = finalize_128_ctxnull(r.sign, r.qExp, r.coeff, r.residue, Round.ROUND_TOWARD_ZERO, tz);
                    return d128ParseResultSuccess(round05Up_finish_ctxnull(truncated, tz.flags, ctxnull));
                }
                d128 value = finalize_128_ctxnull(r.sign, r.qExp, r.coeff, r.residue, rounding, ctxnull);
                return d128ParseResultSuccess(value);
            }
            return d128ParseResultFailure(r.status);
        }
        byte chLower = (byte)(ch | 0x20);
        if (chLower == ascii_i)
        {
            return parseInfinityText(sign, ch, ref t);
        }
        if (chLower == ascii_n || chLower == ascii_s || chLower == ascii_q)
        {
            return parseNanText(sign, ch, ref t);
        }
        if (chFirst == 0)
        {
            return d128ParseResultFailure(ParseStatus.PS_EMPTY_STRING);
        }
        return d128ParseResultFailure(ParseStatus.PS_INVALID_FORMAT);
    }

    private static readonly long infinityBytes = (long)ascii_i | ((long)ascii_n << 8) | ((long)ascii_f << 16) | ((long)ascii_i << 24) |
        ((long)ascii_n << 32) | ((long)ascii_i << 40) | ((long)ascii_t << 48) | ((long)ascii_y << 56);

    private static d128ParseResult parseInfinityText(bool sign, byte chFirst, ref txt t)
    {
        byte ch = (byte)(chFirst | 0x20);
        byte chPrev = 0;
        int i = 0;
        while (i < 8)
        {
            byte target = (byte)(ushr_64_64(infinityBytes, i << 3) & 0x7F);
            if (ch != target)
            {
                if (ch == 0)
                {
                    break;
                }
                return d128ParseResultFailure(ParseStatus.PS_FAILURE_PARSING_INFINITY);
            }
            chPrev = ch;
            ch = t.nextCharLowercase();
            i += 1;
        }
        if (ch != 0 || (chPrev != ascii_f && chPrev != ascii_y))
        {
            return d128ParseResultFailure(ParseStatus.PS_FAILURE_PARSING_INFINITY);
        }
        return d128ParseResultSuccess(d128.d128_infinity(sign));
    }

    // Parse `NaN`, `qNaN` or `sNaN` (case-insensitive) with an optional decimal
    // payload. The payload may be written bare (`NaN123`) or parenthesised
    // (`NaN(123)`); the two spellings produce bit-identical values.
    //
    // The parenthesised form is positional and balanced: the `(` must follow the
    // word immediately, at least one digit must appear, and the `)` must be the
    // last character of the input. So `NaN()`, `NaN(1`, `NaN(1]`, `NaN(1)2(3)`
    // and `NaN (1)` are all rejected, and `NaN[1]` / `NaN{1}` are not this form
    // at all. The payload alphabet stays decimal digits -- this is a
    // paren-tolerant spelling of our own payload syntax, not C `strtod`'s
    // `NAN(n-char-sequence)`, which reads letters and underscores too.
    //
    // Rendering never emits parentheses: `NaN(123)` prints back as `NaN123`.
    private static d128ParseResult parseNanText(bool sign, byte chFirst, ref txt t)
    {
        byte ch = (byte)(chFirst | 0x20);
        bool hasS = ch == ascii_s;
        bool hasQ = ch == ascii_q;
        if (hasS || hasQ)
        {
            ch = t.nextCharLowercase();
        }
        if (ch != ascii_n || t.nextCharLowercase() != ascii_a || t.nextCharLowercase() != ascii_n)
        {
            return d128ParseResultFailure(ParseStatus.PS_FAILURE_PARSING_NAN);
        }
        long accumulator = 0;
        long first19accumulator = 0;
        int remainingDigitCount = 0;
        ch = t.nextChar();
        bool hasParen = ch == ascii_lParen;
        if (hasParen)
        {
            ch = t.nextChar();
        }
        int payloadDigitCount = 0;
        // The loop stops ON the first non-digit rather than failing there, so the
        // terminating character is available to the balance check below.
        while (ch >= ascii_0 && ch <= ascii_9)
        {
            if (payloadDigitCount < 33)
            {
                int d = ch - ascii_0;
                if (payloadDigitCount < 19)
                {
                    accumulator = accumulator * 10L + (long)d;
                }
                else if (payloadDigitCount == 19)
                {
                    first19accumulator = accumulator;
                    accumulator = (long)d;
                    remainingDigitCount = 1;
                }
                else
                {
                    accumulator = accumulator * 10L + (long)d;
                    remainingDigitCount += 1;
                }
            }
            else
            {
                accumulator = 0;
                first19accumulator = 0;
                remainingDigitCount = 0;
            }
            payloadDigitCount += 1;
            ch = t.nextChar();
        }
        if (hasParen)
        {
            // at least one digit, and the ')' must be the last character of the input
            if (payloadDigitCount == 0 || ch != ascii_rParen || t.nextChar() != 0)
            {
                return d128ParseResultFailure(ParseStatus.PS_FAILURE_PARSING_NAN);
            }
        }
        else if (ch != 0)
        {
            // unchanged: a bare payload runs to end of input
            return d128ParseResultFailure(ParseStatus.PS_FAILURE_PARSING_NAN);
        }
        U128 payload = new U128(0);
        if (first19accumulator == 0)
        {
            payload = U128Arith.fromLoHi_128_64x64(accumulator, 0);
        }
        else
        {
            payload = mulPow10_128_128(first19accumulator, 0, remainingDigitCount);
            payload = add_128_128x128(payload.dw0, payload.dw1, accumulator, 0);
        }
        return d128ParseResultSuccess(d128.d128_nan_64x64(sign, hasS, payload.dw0, payload.dw1));
    }

    private static finiteParseResult parseFiniteValueText(bool sign, byte chFirst, ref txt t, int maxDigitLen)
    {
        Residue res = Residue.EXACT;
        bool hasCoefficientDigit = false;
        int significantDigitCount = 0;
        bool hasDot = false;
        bool expSign = false;

        byte ch = chFirst;
        verify("", ch != 0);

        byte chPrev = 0;
        int fractionalDigitCount = 0;
        int exp = 0;
        long accumulator = 0;
        long first19accumulator = 0;
        int remainingDigitCount = 0;

        while ((ch >= ascii_0 && ch <= ascii_9) || ch == ascii_dot || ch == ascii_underbar)
        {
            if (ch >= ascii_0 && ch <= ascii_9)
            {
                int d = ch - ascii_0;
                hasCoefficientDigit = true;
                int inc = 1;
                if (significantDigitCount + d == 0)
                {
                    inc = 0;
                }
                significantDigitCount += inc;
                if (significantDigitCount < maxDigitLen + 1)
                {
                    if (significantDigitCount < 20)
                    {
                        accumulator = accumulator * 10L + (long)d;
                    }
                    else if (significantDigitCount == 20)
                    {
                        first19accumulator = accumulator;
                        accumulator = (long)d;
                        remainingDigitCount = 1;
                    }
                    else
                    {
                        accumulator = accumulator * 10L + (long)d;
                        remainingDigitCount += 1;
                    }
                }
                else if (significantDigitCount == maxDigitLen + 1)
                {
                    res = residueFromDecimalDigit(d);
                }
                else
                {
                    res = residueMerge(res, residueFromDecimalDigit(d));
                }
                if (hasDot)
                {
                    fractionalDigitCount += 1;
                }
            }
            else if (ch == ascii_dot)
            {
                if (hasDot)
                {
                    return finiteParseResultFailure(ParseStatus.PS_DOUBLE_DOT);
                }
                if (chPrev == ascii_underbar)
                {
                    return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
                }
                hasDot = true;
            }
            else if (ch == ascii_underbar)
            {
                if (chPrev < ascii_0 || chPrev > ascii_9)
                {
                    return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
                }
            }
            else
            {
                impossible("cannot be here");
            }
            chPrev = ch;
            ch = t.nextChar();
        }
        if (!hasCoefficientDigit)
        {
            return finiteParseResultFailure(ParseStatus.PS_NO_COEFFICIENT_DIGIT);
        }
        if (chPrev == ascii_underbar)
        {
            return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
        }
        if ((ch | 0x20) == ascii_e)
        {
            if (chPrev == ascii_underbar)
            {
                return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
            }
            chPrev = ch;
            ch = t.nextChar();
            if (ch == ascii_minus || ch == ascii_plus)
            {
                expSign = ch == ascii_minus;
                ch = t.nextChar();
            }
            bool hasExpDigit = false;
            long expSignificantDigitCount = 0;
            while ((ch >= ascii_0 && ch <= ascii_9) || ch == ascii_underbar)
            {
                if (ch >= ascii_0 && ch <= ascii_9)
                {
                    hasExpDigit = true;
                    int eDigit = ch - ascii_0;
                    if ((expSignificantDigitCount | (long)eDigit) != 0)
                    {
                        expSignificantDigitCount += 1;
                    }
                    exp = exp * 10 + (int)(ch - ascii_0);
                }
                else
                {
                    if (chPrev < ascii_0 || chPrev > ascii_9)
                    {
                        return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
                    }
                }
                chPrev = ch;
                ch = t.nextChar();
            }
            if (chPrev == ascii_underbar)
            {
                return finiteParseResultFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
            }
            if (!hasExpDigit)
            {
                return finiteParseResultFailure(ParseStatus.PS_NO_EXPONENT_DIGIT);
            }
            if (expSignificantDigitCount > 4)
            {
                exp = 9999;
            }
        }
        if (ch != 0)
        {
            return finiteParseResultFailure(ParseStatus.PS_UNEXPECTED_CHAR);
        }

        int signedExp = exp;
        if (expSign)
        {
            signedExp = -exp;
        }
        int qExp = signedExp - fractionalDigitCount + Math.Max(0, significantDigitCount - maxDigitLen);

        U128 coeff = new U128(0);
        if (first19accumulator == 0)
        {
            coeff = U128Arith.fromLoHi_128_64x64(accumulator, 0);
        }
        else
        {
            coeff = mulPow10_128_128(first19accumulator, 0, remainingDigitCount);
            coeff = add_128_128x128(coeff.dw0, coeff.dw1, accumulator, 0);
        }

        return new finiteParseResult(ParseStatus.PS_SUCCESS, sign, qExp, coeff, res);
    }
}

#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// String → decimal128 parsing. Builds and correctly-rounds a finite value
// (needs core finalize), or recognizes Infinity/NaN. d128_parse returns ok=false
// on syntactic failure (Swift's nil); d128_parseOrNaN is best-effort.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.Ascii;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;
using static Decimal128.Internal.MulPow10;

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
    private static d128ParseResult parseSuccess(d128 value) => new d128ParseResult(ParseStatus.PS_SUCCESS, value);

    private static d128ParseResult parseFailure(ParseStatus status) => new d128ParseResult(status, d128.D128_QNAN0);

    private static finiteParseResult finiteFailure(ParseStatus status) => new finiteParseResult(status, false, 0, new U128(0), Residue.EXACT);

    // --- parse (boundary API) ---

    public static (d128, bool) d128_parse_ctxnull(string s, context? ctxnull)
    {
        txt t = new txt(s);
        d128ParseResult r = parseDec34_ctxnull(ref t, ctxnull);
        if (r.status == ParseStatus.PS_SUCCESS)
        {
            return (r.value, true);
        }
        verify("", d128.d128_isNAN(r.value));
        ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_PARSE_MALFORMED);
        return (d128.D128_QNAN0, false);
    }

    public static (d128, bool) d128_parse(string s) => d128_parse_ctxnull(s, null);

    public static (d128, bool) d128_parse_ctx(string s, context ctx) => d128_parse_ctxnull(s, ctx);

    public static d128 d128_parseOrNaN(string s)
    {
        var (d, ok) = d128_parse(s);
        return ok ? d : d128.D128_QNAN0;
    }

    // d38_parse will be implemented when the D38 engine is ported (Phase G).
    /*
    public static d38 d38_parse(string s)
    {
        txt t = new txt(s);
        byte ch = t.nextChar();
        bool sign = ch == ascii_minus;
        if (ch == ascii_plus || ch == ascii_minus)
        {
            ch = t.nextChar();
        }
        finiteParseResult r = parseFiniteValueText(sign, ch, ref t, 38);
        if (r.status == ParseStatus.PS_SUCCESS && r.residue == Residue.EXACT)
        {
            return d38Pack(r.sign, r.qExp, r.coeff.dw0, r.coeff.dw1);
        }
        impossible("D38 parse error");
        return D38_ZERO;
    }
    */

    // Parse a D48 exactly: an optional sign, digits with at most one '.', an optional
    // exponent; at most 48 significant digits. Fails fast on malformed or inexact input
    // (Swift / Zig d48_parse). A zero parses to D48_ZERO (no -0).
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
                pos++;
                return (byte)ch;
            }
            return 0;
        }

        public byte nextCharLowercase()
        {
            if (pos < s.Length)
            {
                char ch = s[pos];
                pos++;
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
                d128 value = finalize_128_ctxnull(r.sign, r.qExp, r.coeff, r.residue, rounding, ctxnull);
                return parseSuccess(value);
            }
            return parseFailure(r.status);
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
            return parseFailure(ParseStatus.PS_EMPTY_STRING);
        }
        return parseFailure(ParseStatus.PS_INVALID_FORMAT);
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
                return parseFailure(ParseStatus.PS_FAILURE_PARSING_INFINITY);
            }
            chPrev = ch;
            ch = t.nextCharLowercase();
            i++;
        }
        if (ch != 0 || (chPrev != ascii_f && chPrev != ascii_y))
        {
            return parseFailure(ParseStatus.PS_FAILURE_PARSING_INFINITY);
        }
        return parseSuccess(d128.d128_infinity(sign));
    }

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
            return parseFailure(ParseStatus.PS_FAILURE_PARSING_NAN);
        }
        long accumulator = 0;
        long first19accumulator = 0;
        int remainingDigitCount = 0;
        ch = t.nextChar();
        int payloadDigitCount = 0;
        while (ch != 0)
        {
            if (ch < ascii_0 || ch > ascii_9)
            {
                return parseFailure(ParseStatus.PS_FAILURE_PARSING_NAN);
            }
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
                    remainingDigitCount++;
                }
            }
            else
            {
                accumulator = 0;
                first19accumulator = 0;
                remainingDigitCount = 0;
            }
            payloadDigitCount++;
            ch = t.nextChar();
        }
        U128 payload = new U128(0);
        if (first19accumulator == 0)
        {
            payload = U128.fromLoHi_128_64x64(accumulator, 0);
        }
        else
        {
            payload = mulPow10_128_128(first19accumulator, 0, remainingDigitCount);
            payload = add_128_128x128(payload.dw0, payload.dw1, accumulator, 0);
        }
        return parseSuccess(d128.d128_nan_64x64(sign, hasS, payload.dw0, payload.dw1));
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
                        remainingDigitCount++;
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
                    fractionalDigitCount++;
                }
            }
            else if (ch == ascii_dot)
            {
                if (hasDot)
                {
                    return finiteFailure(ParseStatus.PS_DOUBLE_DOT);
                }
                if (chPrev == ascii_underbar)
                {
                    return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
                }
                hasDot = true;
            }
            else if (ch == ascii_underbar)
            {
                if (chPrev < ascii_0 || chPrev > ascii_9)
                {
                    return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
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
            return finiteFailure(ParseStatus.PS_NO_COEFFICIENT_DIGIT);
        }
        if (chPrev == ascii_underbar)
        {
            return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
        }
        if ((ch | 0x20) == ascii_e)
        {
            if (chPrev == ascii_underbar)
            {
                return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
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
                        expSignificantDigitCount++;
                    }
                    exp = exp * 10 + (int)(ch - ascii_0);
                }
                else
                {
                    if (chPrev < ascii_0 || chPrev > ascii_9)
                    {
                        return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
                    }
                }
                chPrev = ch;
                ch = t.nextChar();
            }
            if (chPrev == ascii_underbar)
            {
                return finiteFailure(ParseStatus.PS_INVALID_UNDERSCORE_LOCATION);
            }
            if (!hasExpDigit)
            {
                return finiteFailure(ParseStatus.PS_NO_EXPONENT_DIGIT);
            }
            if (expSignificantDigitCount > 4)
            {
                exp = 9999;
            }
        }
        if (ch != 0)
        {
            return finiteFailure(ParseStatus.PS_UNEXPECTED_CHAR);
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
            coeff = U128.fromLoHi_128_64x64(accumulator, 0);
        }
        else
        {
            coeff = mulPow10_128_128(first19accumulator, 0, remainingDigitCount);
            coeff = add_128_128x128(coeff.dw0, coeff.dw1, accumulator, 0);
        }

        return new finiteParseResult(ParseStatus.PS_SUCCESS, sign, qExp, coeff, res);
    }
}

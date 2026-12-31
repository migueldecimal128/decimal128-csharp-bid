// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// decimal128 to-string formatting, from decimal128-c's D128Print.c in
// decimal128-c-bid's BID form, rendered as UTF-16. Its style codes are the canonical
// package-boundary values, consistent with the Int-only Core boundary: FORMAT_AUTO,
// the GDAS to-scientific form (plain when the exponent is <= 0 and the adjusted
// exponent is >= -6, scientific otherwise); FORMAT_EXPONENTIAL; FORMAT_ENGINEERING;
// FORMAT_COEFFICIENT_QEXP, the raw coefficient and qExp; and FORMAT_INTEL_LIBBID, the
// text of Intel libbid's bid128_to_string.
//
// A .NET string is always UTF-16, so the text is rendered as UTF-16 code units, not
// ASCII bytes: `d128_formatInto` writes it into a caller's span of at least
// FORMAT_INTO_ROOM chars, and `d128_format` copies it from a stack buffer into the
// string. Digits come two at a time from UTF16_2_DIGIT_TABLE (100 entries of two
// UTF-16 digits), four per 8-byte store. The small integers 0..15 and -0..-15 return
// cached strings.

using System;
using System.Runtime.CompilerServices;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Utf16_2Digits;

namespace Decimal128.Internal;

internal static class D128Print
{
    // Format-style selector codes for d128_format.
    internal const int FORMAT_AUTO = 0;             // GDAS auto: plain within [-6,0], scientific otherwise
    internal const int FORMAT_EXPONENTIAL = 1;      // always exponential
    internal const int FORMAT_ENGINEERING = 2;      // scientific, exponent a multiple of 3
    internal const int FORMAT_COEFFICIENT_QEXP = 3; // raw coefficient × 10^qExp
    internal const int FORMAT_INTEL_LIBBID = 4;     // bid128_to_string's text: +123E-2, +Inf, +NaN, +SNaN

    // The room `d128_formatInto` needs in `dst`, in chars: every rendering is at most 42
    // chars, and the digit stores write only inside the text.
    internal const int FORMAT_INTO_ROOM = 64;

    private const char CH_MINUS = '-';
    private const char CH_PLUS = '+';
    private const char CH_DOT = '.';
    private const char CH_0 = '0';
    private const char CH_E = 'E';

    private const int MIN_PLAIN_EXPONENT = -6;

    private static readonly string[] SPECIAL_VALUE_STRINGS = new string[] {
        "Infinity", "-Infinity", "NaN", "-NaN", "sNaN", "-sNaN",
    };

    // FORMAT_INTEL_LIBBID's non-finite values: a sign always, and no payload.
    private static readonly string[] INTEL_LIBBID_SPECIAL_STRINGS = new string[] {
        "+Inf", "-Inf", "+NaN", "-NaN", "+SNaN", "-SNaN",
    };

    private static readonly string[] SMALL_INTEGER_STRINGS = new string[] {
        "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15",
        "-0", "-1", "-2", "-3", "-4", "-5", "-6", "-7", "-8", "-9", "-10", "-11", "-12", "-13", "-14", "-15",
    };

    // The high word of a finite Case A value with qExp 0 and no high coefficient bits,
    // sign cleared.
    private const long HI64_QEXP_ZERO = 6176L << 49;

    // Renders `x` as text in `formatStyle`, one of the `FORMAT_*` styles. The stack
    // buffer is not zeroed (SkipLocalsInit): only the chars written are read.
    [SkipLocalsInit]
    internal static string d128_format(d128 x, int formatStyle)
    {
        // An integer 0..15 at qExp 0 (sign either way), in the styles that print it
        // plain: a cached string, no allocation.
        if ((formatStyle == FORMAT_AUTO || formatStyle == FORMAT_ENGINEERING)
            && (x.bidHi64 & long.MaxValue) == HI64_QEXP_ZERO && (ulong)x.bidLo64 < 16)
        {
            return SMALL_INTEGER_STRINGS[(int)(((ulong)x.bidHi64 >> 63) << 4) + (int)x.bidLo64];
        }
        Span<char> buf = stackalloc char[FORMAT_INTO_ROOM];
        int len = d128_formatInto(buf, x, formatStyle);
        return new string(buf.Slice(0, len));
    }

    // Writes the text of `x` in `formatStyle` (a `FORMAT_*` code) into dst and returns how
    // many chars it wrote: the same text as `d128_format`. dst must hold at least
    // FORMAT_INTO_ROOM chars; chars past the returned length may be overwritten. No
    // terminator is written.
    internal static int d128_formatInto(Span<char> dst, d128 x, int formatStyle)
    {
        verify("d128_formatInto: dst needs FORMAT_INTO_ROOM chars", (dst.Length >= FORMAT_INTO_ROOM));
        // Plain text of a one-word canonical finite coefficient (AUTO and ENGINEERING
        // agree there): the integer digits, a point, and the fraction digits. No high
        // coefficient bits and no 11 prefix: Case A with a coefficient below 2^64.
        if ((formatStyle == FORMAT_AUTO || formatStyle == FORMAT_ENGINEERING)
            && d128_hi49(x) == 0 && ((ulong)x.bidHi64 >> 61 & 3) != 3)
        {
            int qExp = d128_qExp(x);
            if ((uint)(qExp - MIN_PLAIN_EXPONENT) <= (uint)-MIN_PLAIN_EXPONENT && (ulong)x.bidLo64 < U64_1E8)
            {
                int s = (int)((ulong)x.bidHi64 >> 63);
                ref char p = ref MemoryMarshal.GetReference(dst);
                p = CH_MINUS; // overwritten by the first digit unless the sign is set
                return renderDecimal8Digits(ref p, s, (ulong)x.bidLo64, -qExp);
            }
            return renderDecimalGeneral(dst, x, formatStyle);
        }
        return renderDecimalFull(dst, x, formatStyle);
    }

    // d128_formatInto past the 8-digit path for a one-word canonical finite x, in its
    // own frame (inlined there, the 8-digit path's vector code slowed these 9..20-digit
    // values by 10-18%): the plain text, or renderDecimalFull.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int renderDecimalGeneral(Span<char> dst, d128 x, int formatStyle)
    {
        int qExp = d128_qExp(x);
        if (qExp <= 0)
        {
            ulong c = (ulong)x.bidLo64;
            ulong c1 = c | 1;
            int t = (64 - BitOperations.LeadingZeroCount(c1)) * 1233 >> 12;
            int n = t + (c1 >= (ulong)pow10_128_dw0(t) ? 1 : 0); // digits, 1 for zero
            if (qExp + n - 1 >= MIN_PLAIN_EXPONENT)
            {
                int s = (int)((ulong)x.bidHi64 >> 63);
                ref char p = ref MemoryMarshal.GetReference(dst);
                p = CH_MINUS; // overwritten by the first digit unless the sign is set
                return renderDecimalU64(ref p, s, c, n, -qExp);
            }
        }
        return renderDecimalFull(dst, x, formatStyle);
    }

    // ---- 8-digit path: coefficient below 10^8, qExp from -6 to 0 ----
    //
    // decimal128-c's 8-digit path (go-decimal's putShort128) in UTF-16: no branch depends
    // on the value. The eight digits of c, zeros on the left, are one 16-byte vector of
    // UTF-16 digits. The output's first eight chars are that vector shuffled: output char
    // j takes digit j + (8 - shown), one further left past the point, and the point goes
    // at j == ip (shown digits, ip of them before the point). One 16-byte store writes
    // them; the ninth char, when there is one, is always the last digit, stored alone.
    // Chars the store writes past the text are inside FORMAT_INTO_ROOM.
    //
    // Not adopted (ported and measured 2026-12-21, M3 Pro): decimal128-c's 16-digit
    // integer path (bcf1868) and overlapping-store 8-digit path (643d22b). 16-digit
    // integer path: in UTF-16 each half renders all eight of its digits from
    // UTF16_2_DIGIT_TABLE, so a 9-digit integer takes eight table loads against about
    // five here, and 123456789 through d128_formatInto was +12% (12 to 16 digits were
    // faster). Overlapping stores: each shift is a Vector128.Shuffle, and varied
    // decimals through d128_formatInto were +4.5%, while this 8-digit path already has
    // no stack frame.

    private const ulong U64_1E8 = 100000000UL; // 10^8

    // Char indices 0..7 as ushort lanes.
    private static readonly Vector128<ushort> CHAR_INDEX = Vector128.Create((ushort)0, 1, 2, 3, 4, 5, 6, 7);

    // Plain output of an n-digit (n >= 1, 1 for zero) one-word coefficient c with f
    // digits after the point, after a sign of length s: writes p, returns the length.
    // With f < n the integer and fraction digits are split by one divide by 10^f; with
    // f >= n the text is "0." then the f fraction digits, leading zeros included.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int renderDecimalU64(ref char p, int s, ulong c, int n, int f)
    {
        if (f == 0)
        {
            renderU64(ref p, s + n, c, n);
            return s + n;
        }
        if (f >= n)
        {
            int total = s + 2 + f;
            storeChars2(ref p, s, (uint)CH_0 | ((uint)CH_DOT << 16));
            renderU64(ref p, total, c, f);
            return total;
        }
        int ip = n - f;
        ulong pf = (ulong)pow10_128_dw0(f);
        ulong ipart = c / pf;
        renderU64(ref p, s + ip, ipart, ip);
        Unsafe.Add(ref p, s + ip) = CH_DOT;
        renderU64(ref p, s + n + 1, c - ipart * pf, f);
        return s + n + 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int renderDecimal8Digits(ref char p, int s, ulong c, int f)
    {
        uint hi = (uint)c / 10000;
        Vector128<byte> digits = Vector128.Create(utf16_4Digits(hi), utf16_4Digits((uint)c - hi * 10000)).AsByte();
        ulong c1 = c | 1;
        int t = (64 - BitOperations.LeadingZeroCount(c1)) * 1233 >> 12;
        int n = t + (c1 >= (ulong)pow10_128_dw0(t) ? 1 : 0); // digits, 1 for zero
        // Digits shown: the significant ones, and zeros up to the units place when the
        // point is to the left of them (0.05, 0.00).
        int shown = (n > f + 1) ? n : f + 1;
        int ip = shown - f;
        int dot = (f + 7) >> 3; // 1 if f is not zero
        Vector128<ushort> ipv = Vector128.Create((ushort)ip);
        // Source char k = j + 8 - shown, less one past the point; as byte indices 2k, 2k + 1.
        Vector128<ushort> k = CHAR_INDEX + Vector128.Create((ushort)(8 - shown))
            + Vector128.GreaterThan(CHAR_INDEX, ipv); // all ones (-1) past the point
        Vector128<ushort> byteIdx = (k + k) | ((k + k + Vector128<ushort>.One) << 8);
        Vector128<byte> moved = Vector128.Shuffle(digits, byteIdx.AsByte());
        Vector128<ushort> withDot = Vector128.ConditionalSelect(
            Vector128.Equals(CHAR_INDEX, ipv), Vector128.Create((ushort)CH_DOT), moved.AsUInt16());
        int total = shown + dot;
        Unsafe.WriteUnaligned(ref Unsafe.As<char, byte>(ref Unsafe.Add(ref p, s)), withDot);
        Unsafe.Add(ref p, s + total - 1) = (char)digits.AsUInt16().GetElement(7);
        return s + total;
    }

    // d128_formatInto's paths past the one-word plain one, in their own frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static int renderDecimalFull(Span<char> ascii, d128 x, int formatStyle)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite one calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return renderDecimalFull(ascii, x, formatStyle);
            }
        }
        ascii[0] = CH_MINUS; // routines overwrite it for non-negative values
        if (d128_isFinite(x))
        {
            return toFiniteString(ascii, d128_signFlag(x), d128_qExp(x), d128_u128(x), formatStyle);
        }
        if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            return toIntelLibbidNonFinite(ascii, x);
        }
        return toNonFiniteString(ascii, x);
    }

    // Writes exactly `count` digits of u128 ending at p[end - 1].
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void renderU128(Span<char> p, int end, U128 u128, int count)
    {
        Utf16_2Digits.renderU128(ref MemoryMarshal.GetReference(p), end, u128.dw0, u128.dw1, count);
    }

    // Copy a literal into p; returns its length.
    private static int copyLiteral(Span<char> ascii, string s)
    {
        s.AsSpan().CopyTo(ascii);
        return s.Length;
    }

    private static int toNonFiniteString(Span<char> ascii, d128 x)
    {
        int signBit = d128_signBit(x);
        if (d128_isInfinite(x))
        {
            return copyLiteral(ascii, SPECIAL_VALUE_STRINGS[signBit]);
        }
        int snanBit = d128_isNotSignaling(x) ? 0 : 1;
        int nanIndex = 2 + (snanBit << 1);
        string nanStr = SPECIAL_VALUE_STRINGS[nanIndex + signBit];
        int prefLen = copyLiteral(ascii, nanStr);
        U128 nanPayload = d128_nanPayload(x);
        if (isZero_bool_128(nanPayload.dw0, nanPayload.dw1))
        {
            return prefLen;
        }
        int digitLen = digitLen_int_128(nanPayload.dw0, nanPayload.dw1);
        renderU128(ascii, prefLen + digitLen, nanPayload, digitLen);
        return prefLen + digitLen;
    }

    private static int toFiniteString(Span<char> ascii, bool sign, int qExp, U128 u128, int formatStyle)
    {
        int digitLen = digitLen_int_128(u128.dw0, u128.dw1);
        int eExp = qExp + ((digitLen == 0) ? 0 : digitLen - 1);
        if (formatStyle == FORMAT_COEFFICIENT_QEXP)
        {
            return toCoefficientQExpString(ascii, sign, qExp, u128, digitLen);
        }
        if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            return toIntelLibbidString(ascii, sign, qExp, u128, digitLen);
        }
        if (formatStyle != FORMAT_EXPONENTIAL)
        {
            if (qExp == 0)
            {
                return toIntegerString(ascii, sign, u128, digitLen);
            }
            if (qExp < 0 && eExp >= MIN_PLAIN_EXPONENT)
            {
                return toDecimalPointString(ascii, sign, qExp, u128, digitLen);
            }
            if (formatStyle == FORMAT_ENGINEERING)
            {
                return toEngineeringString(ascii, sign, eExp, u128, digitLen);
            }
        }
        return toExponentialString(ascii, sign, eExp, u128, digitLen);
    }

    private static int toIntegerString(Span<char> p, bool sign, U128 u128, int digitLen)
    {
        int signLen = sign ? 1 : 0;
        int n = Math.Max(digitLen, 1);
        renderU128(p, signLen + n, u128, n);
        return signLen + n;
    }

    private static int toDecimalPointString(Span<char> ascii, bool sign, int qExp, U128 u128, int digitLen)
    {
        int f = -qExp;
        int signLen = sign ? 1 : 0;
        int n = Math.Max(digitLen, 1);
        if (f >= n)
        {
            // "0." then the f fraction digits, leading zeros included.
            int total = signLen + 2 + f;
            ascii[signLen] = CH_0;
            ascii[signLen + 1] = CH_DOT;
            renderU128(ascii, total, u128, f);
            return total;
        }
        // The n digits one place right of the sign, then the integer digits moved down
        // over the gap and the point after them.
        int totalLen = signLen + n + 1;
        renderU128(ascii, totalLen, u128, n);
        int ip = n - f;
        ascii.Slice(signLen + 1, ip).CopyTo(ascii.Slice(signLen, ip));
        ascii[signLen + ip] = CH_DOT;
        return totalLen;
    }

    // Writes the n digits (1 to 4) of an exponent magnitude e < 10^4 to p[off..off + n - 1].
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void renderExponentDigits(Span<char> ascii, int at, int e, int n)
    {
        verify("", e < 10000 && n >= 1 && n <= 4);
        renderU64(ref MemoryMarshal.GetReference(ascii), at + n, (ulong)e, n);
    }

    private static int toExponentialString(Span<char> ascii, bool sign, int eExp, U128 u128, int digitLen)
    {
        int eExpMask = eExp >> 31;
        int eExpAbs = (eExp ^ eExpMask) - eExpMask;
        int signLen = sign ? 1 : 0;
        int decimalPointLen = (digitLen > 1) ? 1 : 0;
        int printedDigitLen = Math.Max(digitLen, 1);
        char expSign = (eExp < 0) ? CH_MINUS : CH_PLUS;
        int expDigitLen = Math.Max(digitLen_int_32(eExpAbs), 1);
        int totalLen = signLen + decimalPointLen + printedDigitLen + 2 + expDigitLen;
        renderU128(ascii, signLen + decimalPointLen + printedDigitLen, u128, printedDigitLen);
        if (decimalPointLen > 0)
        {
            ascii[signLen] = ascii[signLen + 1];
            ascii[signLen + 1] = CH_DOT;
        }
        int iE = signLen + decimalPointLen + printedDigitLen;
        ascii[iE] = CH_E;
        ascii[iE + 1] = expSign;
        renderExponentDigits(ascii, totalLen - expDigitLen, eExpAbs, expDigitLen);
        return totalLen;
    }

    private static int toEngineeringString(Span<char> ascii, bool sign, int eExp, U128 u128, int digitLen)
    {
        int signLen = sign ? 1 : 0;
        bool isZero = digitLen == 0;
        int zerExpAdjustment = 0;
        int fnzExpAdjustment = 0;
        if (isZero)
        {
            zerExpAdjustment = (3 - ((eExp % 3) + 3) % 3) % 3;
        }
        else
        {
            fnzExpAdjustment = ((eExp >= 0) ? eExp : ((eExp % 3) + 3)) % 3;
        }
        int adjustedExp = eExp + zerExpAdjustment - fnzExpAdjustment;
        int adjustedExpMask = adjustedExp >> 31;
        int adjustedExpAbs = (adjustedExp ^ adjustedExpMask) - adjustedExpMask;
        char expSign = (adjustedExp < 0) ? CH_MINUS : CH_PLUS;
        int expDigitLen = Math.Max(digitLen_int_32(adjustedExpAbs), 1);
        int i;
        if (isZero)
        {
            i = signLen + 1 + ((zerExpAdjustment == 0) ? 0 : 1 + zerExpAdjustment);
            ascii[signLen] = CH_0;
            if (zerExpAdjustment > 0)
            {
                ascii[signLen + 1] = CH_DOT;
                ascii[signLen + 2] = CH_0;
                if (zerExpAdjustment > 1)
                {
                    ascii[signLen + 3] = CH_0;
                }
            }
        }
        else
        {
            int leftOfRadixPointCount = 1 + fnzExpAdjustment;
            int decimalPointLen = (digitLen > leftOfRadixPointCount) ? 1 : 0;
            int expAlignZeroCount = Math.Min(Math.Max(0, 1 + fnzExpAdjustment - digitLen), 2);
            i = signLen + decimalPointLen + digitLen + expAlignZeroCount;

            renderU128(ascii, signLen + decimalPointLen + digitLen, u128, digitLen);
            if (expAlignZeroCount >= 1)
            {
                int startZeroIdx = signLen + decimalPointLen + digitLen;
                ascii[startZeroIdx] = CH_0;
                if (expAlignZeroCount > 1)
                {
                    ascii[startZeroIdx + 1] = CH_0;
                }
            }
            else if (digitLen > leftOfRadixPointCount)
            {
                ascii.Slice(signLen + 1, leftOfRadixPointCount).CopyTo(ascii.Slice(signLen, leftOfRadixPointCount));
                ascii[signLen + leftOfRadixPointCount] = CH_DOT;
            }
        }

        int totalLen = i + ((adjustedExp == 0) ? 0 : 2 + expDigitLen);
        if (adjustedExp != 0)
        {
            ascii[i] = CH_E;
            ascii[i + 1] = expSign;
            renderExponentDigits(ascii, i + 2, adjustedExpAbs, expDigitLen);
        }
        return totalLen;
    }

    private static int toCoefficientQExpString(Span<char> ascii, bool sign, int qExp, U128 u128, int digitLen)
    {
        int signLen = sign ? 1 : 0;
        int qExpAbs = (qExp < 0) ? -qExp : qExp;
        int printedDigitLen = Math.Max(digitLen, 1);
        char expSign = (qExp < 0) ? CH_MINUS : CH_PLUS;
        int expDigitLen = Math.Max(digitLen_int_32(qExpAbs), 1);
        int totalLen = signLen + printedDigitLen + 2 + expDigitLen;
        int i = signLen + printedDigitLen;
        renderU128(ascii, i, u128, printedDigitLen);
        ascii[i] = CH_E;
        ascii[i + 1] = expSign;
        renderExponentDigits(ascii, i + 2, qExpAbs, expDigitLen);
        verify("", i + 2 + expDigitLen == totalLen);
        return totalLen;
    }

    // FORMAT_INTEL_LIBBID, the text of Intel libbid's bid128_to_string: the coefficient and
    // qExp form with a sign always, + or -.
    private static int toIntelLibbidString(Span<char> ascii, bool sign, int qExp, U128 u128, int digitLen)
    {
        ascii[0] = sign ? CH_MINUS : CH_PLUS;
        return 1 + toCoefficientQExpString(ascii.Slice(1), false, qExp, u128, digitLen);
    }

    // FORMAT_INTEL_LIBBID's infinities and NaNs: +Inf, -Inf, +NaN, -NaN, +SNaN, -SNaN. A
    // NaN's payload is not shown, as bid128_to_string does not show it.
    private static int toIntelLibbidNonFinite(Span<char> ascii, d128 x)
    {
        int signBit = d128_signBit(x);
        int index = d128_isInfinite(x) ? 0 : (d128_isNotSignaling(x) ? 2 : 4);
        return copyLiteral(ascii, INTEL_LIBBID_SPECIAL_STRINGS[index + signBit]);
    }
}

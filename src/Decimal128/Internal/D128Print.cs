// decimal128 to-string formatting, ported from decimal128-c's D128Print.c (641c9eb,
// 99afec4, f800c1c, 9923b04, 89507c5) in decimal128-c-bid's BID form. Its style codes
// are the canonical package-boundary values, consistent with the Int-only Core
// boundary: FORMAT_AUTO, the GDAS to-scientific form (plain when the exponent is <= 0
// and the adjusted exponent is >= -6, scientific otherwise); FORMAT_EXPONENTIAL;
// FORMAT_ENGINEERING; FORMAT_COEFFICIENT_QEXP, the raw coefficient and qExp; and
// FORMAT_INTEL_LIBBID, the text of Intel libbid's bid128_to_string.
//
// `d128_formatInto` is decimal128-c's d128_format: it writes the text as ASCII bytes
// into a caller's span of at least FORMAT_INTO_ROOM bytes. `d128_format` returns the
// same text as a string, rendered by d128_formatInto into a stack buffer. Every digit
// comes from the four-digit table (QuadTab).

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.D128Constants;
using static Decimal128.Internal.IntegerParsePrint;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.QuadTab;

namespace Decimal128.Internal;

internal static class D128Print
{
    // Format-style selector codes for d128_format.
    public const int FORMAT_AUTO = 0;             // GDAS auto: plain within [-6,0], scientific otherwise
    public const int FORMAT_EXPONENTIAL = 1;      // always exponential
    public const int FORMAT_ENGINEERING = 2;      // scientific, exponent a multiple of 3
    public const int FORMAT_COEFFICIENT_QEXP = 3; // raw coefficient × 10^qExp
    public const int FORMAT_INTEL_LIBBID = 4;     // bid128_to_string's text: +123E-2, +Inf, +NaN, +SNaN

    // The room `d128_formatInto` needs in `dst`: every rendering is at most 42 bytes, and
    // the word stores may run past the text, at most to byte 31 on the fast paths and,
    // for the exponent digits, 3 bytes past the text.
    public const int FORMAT_INTO_ROOM = 64;

    // Renders `x` as text in `formatStyle`, one of the `FORMAT_*` styles.
    public static string d128_format(d128 x, int formatStyle)
    {
        Span<byte> buf = stackalloc byte[FORMAT_INTO_ROOM];
        int len = d128_formatInto(x, formatStyle, buf);
        return Encoding.ASCII.GetString(buf.Slice(0, len));
    }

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

    private const int MIN_PLAIN_EXPONENT = -6;
    private const int SMALL_INTEGER_MAXX_POW2 = 4;
    private const long SMALL_INTEGER_MAXX = 1L << SMALL_INTEGER_MAXX_POW2;
    private const int SMALL_INTEGER_BCE = (1 << (SMALL_INTEGER_MAXX_POW2 + 1)) - 1;

    // Copy a literal into ascii; returns its length.
    private static int copyLiteral(Span<byte> ascii, string s)
    {
        int n = 0;
        while (n < s.Length)
        {
            ascii[n] = (byte)s[n];
            n += 1;
        }
        return n;
    }

    // ---- 64-bit coefficient fast path ----
    //
    // Plain output (an integer, or digits with a decimal point and no exponent) of a
    // finite value whose coefficient fits in 64 bits (at most 20 digits) is written
    // straight into `out` with 8-byte word stores. The coefficient becomes up to three
    // 8-digit lanes held in registers: l0 (top, at most 4 digits), l1, l2 (low 8 digits),
    // read as a 24-character, zero-padded digit string. A lane is one 64-bit word whose
    // bytes are ASCII digits, first digit in the low byte. Any 8-character window of the
    // digit string is a funnel shift across two lanes, so nothing is read back from
    // memory. Each store may write up to 7 bytes past the characters it owns; the next
    // store overwrites them. The furthest byte written is out[31], inside
    // FORMAT_INTO_ROOM. Everything else goes to d128ToString.

    private const ulong LANE_ZERO_POINT_ZEROS = 0x3030303030302E30UL; // "0.000000"
    private const long M_U64_DIV_1E4_LANE = 0x346DC5D63886594BL;
    private const long M_U64_DIV_1E8_LANE = unchecked((long)0xABCC77118461CEFDUL);
    private const ulong LANE_1E8 = 100000000UL;

    // Writes the 8 bytes of `lane` to p[off..off + 7], low byte first, on any host byte
    // order.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void storeLane(Span<byte> p, int off, ulong lane)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(off, 8), lane);
    }

    // v < 1e8 -> its 8 decimal digits as one lane: v / 1e4 by multiply-high, then one
    // QUAD_TAB entry for each half.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong render8Lane(ulong v)
    {
        ulong hi = (ulong)umulHi_64_64x64((long)v, M_U64_DIV_1E4_LANE) >> 11;
        return quadTab(hi) | ((ulong)quadTab(v - hi * 10000) << 32);
    }

    // Builds only the lanes `u` needs: one below 1e8, two below 1e16, else three.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void u64ToLanes(ulong u, out ulong l0, out ulong l1, out ulong l2)
    {
        l0 = 0;
        l1 = 0;
        if (u < LANE_1E8)
        {
            l2 = render8Lane(u);
        }
        else if (u < LANE_1E8 * LANE_1E8)
        {
            ulong q1 = (ulong)umulHi_64_64x64((long)u, M_U64_DIV_1E8_LANE) >> 26;
            l2 = render8Lane(u - q1 * LANE_1E8);
            l1 = render8Lane(q1);
        }
        else
        {
            ulong q1 = (ulong)umulHi_64_64x64((long)u, M_U64_DIV_1E8_LANE) >> 26;
            l2 = render8Lane(u - q1 * LANE_1E8);
            ulong q2 = (ulong)umulHi_64_64x64((long)q1, M_U64_DIV_1E8_LANE) >> 26;
            l1 = render8Lane(q1 - q2 * LANE_1E8);
            l0 = render8Lane(q2);
        }
    }

    // The 8 characters starting at position p (0..23) of the 24-character digit string.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong laneWindow(ulong l0, ulong l1, ulong l2, int p)
    {
        int k = p >> 3;
        int r = (p & 7) << 3;
        ulong a = (k == 0) ? l0 : ((k == 1) ? l1 : l2);
        ulong b = (k == 0) ? l1 : ((k == 1) ? l2 : 0);
        return (a >> r) | ((b << (56 - r)) << 8);
    }

    // Integer output of coefficient u (sign length s): writes out, returns the length.
    private static int toIntegerString64(int s, ulong u, Span<byte> output)
    {
        int n = digitLen_int_128((long)u, 0);
        if (n == 0)
        {
            n = 1;
        }
        u64ToLanes(u, out ulong l0, out ulong l1, out ulong l2);
        int p = 24 - n;
        int j = 0;
        while (j < n)
        {
            storeLane(output, s + j, laneWindow(l0, l1, l2, p + j));
            j += 8;
        }
        return s + n;
    }

    // Decimal-point output of an n-digit coefficient u with f digits after the point
    // (f - n <= 5; f <= 6 when n is 0): writes out, returns the length.
    private static int toDecimalPointString64(int s, ulong u, int n, int f, Span<byte> output)
    {
        u64ToLanes(u, out ulong l0, out ulong l1, out ulong l2);
        int p = 24 - n;
        if (n > f)
        {
            int ip = n - f;
            int j = 0;
            while (j < ip)
            {
                storeLane(output, s + j, laneWindow(l0, l1, l2, p + j));
                j += 8;
            }
            output[s + ip] = ascii_dot;
            int at = s + ip + 1;
            j = 0;
            while (j < f)
            {
                storeLane(output, at + j, laneWindow(l0, l1, l2, p + ip + j));
                j += 8;
            }
            return s + n + 1;
        }
        // "0." then f - n zeros, then the n digits: one prefix word, digits stored over its
        // tail.
        storeLane(output, s, LANE_ZERO_POINT_ZEROS);
        int at2 = s + 2 + (f - n);
        int j2 = 0;
        while (j2 < n)
        {
            storeLane(output, at2 + j2, laneWindow(l0, l1, l2, p + j2));
            j2 += 8;
        }
        return s + 2 + f;
    }

    // ---- Short path: coefficient below 10^8, qExp from -6 to 0 ----
    //
    // Every style d128_formatInto takes it for writes these values in plain notation:
    // the digits, with a point inside them or after "0." and zeros. The layout is
    // decimal128-go's and go-decimal's putShort128, and no branch depends on the value.
    // render8Lane gives all eight digits, zeros on the left, the last in the top byte.
    // The tail of the output, its last eight bytes right-aligned, is that lane with the
    // digits before the point moved down a byte to open its place; the head, its first
    // bytes left-aligned, is the lane shifted down past the digits not shown, with the
    // digits after the point moved up a byte. The stores write exactly the bytes of the
    // result: three single bytes at the start, the middle and the end cover every length
    // up to three, and three 4-byte words at the same places every length from four to
    // ten. A result shorter than four sends the words to scratch bytes instead. The
    // masks on the offsets change no value.

    private const ulong SHORT_COEFF = 100000000UL; // 10^8

    // Writes the 4 bytes of `w` to p[off..off + 3], low byte first, on any host byte order.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void storeFour(Span<byte> p, int off, uint w)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(off, 4), w);
    }

    // Plain output of c < 10^8 with f = -qExp (0..6) digits after the point, after a sign
    // of length s (0 or 1): writes out, returns the length.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int toShortString(uint s, uint f, ulong c, Span<byte> output)
    {
        ulong w = render8Lane(c);
        ulong c1 = c | 1;
        uint t = (uint)(64 - clz_int_64((long)c1)) * 1233 >> 12;
        uint n = t + (c1 >= (ulong)pow10_128_dw0((int)t) ? 1u : 0u); // digits, 1 for zero
        // Digits shown: the significant ones, and zeros up to the units place when the
        // point is to the left of them (0.05, 0.00).
        uint shown = (n > f + 1) ? n : f + 1;
        uint dot = (f + 7) >> 3; // points in the output: 1 if f is not zero
        uint total = shown + dot;
        ulong pt = (ulong)ascii_dot * dot;

        // Tail: the fraction digits stay in the top bytes, the point goes below them, the
        // digits before it move down.
        ulong m = ~0UL >> (int)((8 * f) & 63); // the bytes of the digits before the point
        ulong tail = (w & ~m) | ((w & m) >> (int)((8 * dot) & 63)) | (pt << (int)((8 * (7 - f)) & 63));

        // Head: the shown digits from the bottom byte, the point after the first shown - f
        // of them, the rest moved up.
        ulong hw = w >> (int)((8 * (8 - shown)) & 63);
        uint before = shown - f;
        ulong lm = ~0UL >> (int)((64 - 8 * before) & 63);
        ulong head = (hw & lm) | ((hw & ~lm) << 8) | (pt << (int)((8 * before) & 63));

        output[0] = ascii_minus; // overwritten by the first digit unless the sign is set
        uint half = total / 2;
        output[(int)s] = (byte)head;
        output[(int)((s + half) & 7)] = (byte)(head >> (int)((8 * half) & 63));
        output[(int)((s + total - 1) & 15)] = (byte)(tail >> 56);
        // The scratch is the output's own bytes 32 to 47, past any text. A stackalloc
        // buffer, like C's array, also inlines into d128_formatInto under .NET 10, but
        // adds a stack-protection check there.
        Span<byte> q = (total < 4) ? output.Slice(32) : output;
        uint u = (total - 4) & 7;
        storeFour(q, (int)(s & 7), (uint)head);
        storeFour(q, (int)((s + u / 2) & 7), (uint)(head >> (int)(8 * (u / 2))));
        storeFour(q, (int)((s + u) & 7), (uint)(tail >> 32));
        return (int)(s + total);
    }

    // Writes the text of `x` in `formatStyle` (a `FORMAT_*` code) into dst as ASCII bytes
    // and returns how many it wrote: the same text as `d128_format`. dst must hold at
    // least FORMAT_INTO_ROOM bytes; bytes past the returned length, inside those 64, may
    // be overwritten with scratch. No terminator is written.
    public static int d128_formatInto(d128 x, int formatStyle, Span<byte> dst)
    {
        verify("d128_formatInto: dst needs FORMAT_INTO_ROOM bytes", (dst.Length >= FORMAT_INTO_ROOM));
        if ((formatStyle == FORMAT_AUTO || formatStyle == FORMAT_ENGINEERING) && d128_isCanonicalFinite(x))
        {
            U128 c = d128_u128(x);
            int qExp = d128_qExp(x);
            if (c.dw1 == 0 && (ulong)c.dw0 < SHORT_COEFF &&
                (uint)(qExp - MIN_PLAIN_EXPONENT) <= (uint)-MIN_PLAIN_EXPONENT)
            {
                uint s = d128_signFlag(x) ? 1u : 0u;
                return toShortString(s, (uint)-qExp, (ulong)c.dw0, dst);
            }
        }
        return formatPastShortPath(x, formatStyle, dst);
    }

    // d128_formatInto's paths past the short one, in their own frame: d128_formatInto
    // reaches them by a tail call, so the short path does not set up the frame (and save
    // the registers) that these need.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int formatPastShortPath(d128 x, int formatStyle, Span<byte> output)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite one calls this entry again.
        if (!d128_isCanonicalFinite(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return formatPastShortPath(x, formatStyle, output);
            }
        }
        if ((formatStyle == FORMAT_AUTO || formatStyle == FORMAT_ENGINEERING) && d128_isFIN(x))
        {
            U128 c = d128_u128(x);
            if (c.dw1 == 0)
            {
                int s = d128_signFlag(x) ? 1 : 0;
                int qExp = d128_qExp(x);
                output[0] = ascii_minus;
                if (qExp == 0)
                {
                    return toIntegerString64(s, (ulong)c.dw0, output);
                }
                int n = digitLen_int_128(c.dw0, 0);
                int eExp = qExp + ((n == 0) ? 0 : n - 1);
                if (qExp < 0 && eExp >= MIN_PLAIN_EXPONENT)
                {
                    return toDecimalPointString64(s, (ulong)c.dw0, n, -qExp, output);
                }
            }
        }
        return d128ToString(x, formatStyle, output);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int d128ToString(d128 x, int formatStyle, Span<byte> output)
    {
        Span<byte> ascii = stackalloc byte[FORMAT_INTO_ROOM];
        // A minus sign is always written at index 0; routines overwrite it for
        // non-negative values.
        ascii[0] = ascii_minus;
        int len;
        if (d128_isFIN(x))
        {
            len = toFiniteString(d128_signFlag(x), d128_qExp(x), d128_u128(x), formatStyle, ascii);
        }
        else if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            len = toIntelLibbidNonFinite(x, ascii);
        }
        else
        {
            len = toNonFiniteString(x, ascii);
        }
        ascii.Slice(0, len).CopyTo(output);
        return len;
    }

    private static int toNonFiniteString(d128 x, Span<byte> ascii)
    {
        int signBit = d128_signBit(x);
        if (d128_isINF(x))
        {
            return copyLiteral(ascii, SPECIAL_VALUE_STRINGS[signBit]);
        }
        int snanBit = d128_isNotSNAN(x) ? 0 : 1;
        int nanIndex = 2 + (snanBit << 1);
        string nanStr = SPECIAL_VALUE_STRINGS[nanIndex + signBit];
        U128 nanPayload = d128_nanPayload(x);
        if (isZero_bool_128(nanPayload.dw0, nanPayload.dw1))
        {
            return copyLiteral(ascii, nanStr);
        }

        int nanPrefLen = (snanBit == 1) ? 4 : 3;
        int prefLen = signBit + nanPrefLen;
        int digitLen = digitLen_int_128(nanPayload.dw0, nanPayload.dw1);
        int totalLen = prefLen + digitLen;

        if (signBit == 1)
        {
            ascii[0] = ascii_minus;
        }
        int i = signBit;
        if (snanBit == 1)
        {
            ascii[i] = ascii_s;
            i += 1;
        }
        ascii[i] = ascii_N; i += 1;
        ascii[i] = ascii_a; i += 1;
        ascii[i] = ascii_N; i += 1;

        u128ToASCII(digitLen, nanPayload, ascii, i);
        return totalLen;
    }

    private static int toFiniteString(bool sign, int qExp, U128 u128, int formatStyle, Span<byte> ascii)
    {
        int digitLen = digitLen_int_128(u128.dw0, u128.dw1);
        int eExp = qExp + ((digitLen == 0) ? 0 : digitLen - 1);
        if (formatStyle == FORMAT_COEFFICIENT_QEXP)
        {
            return toCoefficientQExpString(sign, qExp, u128, digitLen, ascii);
        }
        if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            return toIntelLibbidString(sign, qExp, u128, digitLen, ascii);
        }
        if (formatStyle != FORMAT_EXPONENTIAL)
        {
            if (qExp == 0)
            {
                return toIntegerString(sign, u128, ascii);
            }
            if (qExp < 0 && eExp >= MIN_PLAIN_EXPONENT)
            {
                return toDecimalPointString(sign, qExp, u128, digitLen, ascii);
            }
            if (formatStyle == FORMAT_ENGINEERING)
            {
                return toEngineeringString(sign, eExp, u128, digitLen, ascii);
            }
        }
        return toExponentialString(sign, eExp, u128, digitLen, ascii);
    }

    private static int toIntegerString(bool sign, U128 u128, Span<byte> ascii)
    {
        long signBit = sign ? 1 : 0;
        if (cmp_int_128x128(u128.dw0, u128.dw1, SMALL_INTEGER_MAXX, 0) < 0)
        {
            long raw = (signBit << SMALL_INTEGER_MAXX_POW2) + u128.dw0;
            int i = (int)(raw & SMALL_INTEGER_BCE);
            return copyLiteral(ascii, SMALL_INTEGER_STRINGS[i]);
        }
        int digitLen = digitLen_int_128(u128.dw0, u128.dw1);
        int signLen = (int)signBit;
        if (sign)
        {
            ascii[0] = ascii_minus;
        }
        u128ToASCII(digitLen, u128, ascii, signLen);
        return signLen + digitLen;
    }

    private static int toDecimalPointString(bool sign, int qExp, U128 u128, int digitLen, Span<byte> ascii)
    {
        int digitsRightOfDecimal = -qExp;
        int leadingZeroCount = Math.Max(1 + digitsRightOfDecimal - digitLen, 0);
        int signLen = sign ? 1 : 0;
        int decimalPointLen = 1;
        int totalLen = signLen + leadingZeroCount + decimalPointLen + digitLen;
        if (sign)
        {
            ascii[0] = ascii_minus;
        }

        if (leadingZeroCount > 0)
        {
            ascii[signLen] = ascii_0;
            ascii[signLen + 1] = ascii_dot;
            int idx = signLen + 2;
            while (idx < signLen + leadingZeroCount + 1)
            {
                ascii[idx] = ascii_0;
                idx += 1;
            }
            u128ToASCII(digitLen, u128, ascii, signLen + leadingZeroCount + 1);
            return totalLen;
        }

        u128ToASCII(digitLen, u128, ascii, signLen);
        int iDot = totalLen - digitsRightOfDecimal - 1;
        int i = totalLen - 1;
        while (i > iDot)
        {
            ascii[i] = ascii[i - 1];
            i -= 1;
        }
        ascii[iDot] = ascii_dot;
        return totalLen;
    }

    // Writes the n digits (1 to 4) of an exponent magnitude e < 10^4 to p[off..off + n - 1]:
    // one QUAD_TAB entry, its leading zeros shifted out, in one 4-byte store. The store's
    // last 4 - n bytes land past the digits; every caller writes the exponent last, at the
    // end of the string, into d128ToString's 64-byte buffer (the longest string is 42
    // bytes), so they are inside it and never read.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void putExponentDigits(Span<byte> p, int off, int e, int n)
    {
        verify("", e < 10000 && n >= 1 && n <= 4);
        storeFour(p, off, quadTab((ulong)e) >> (8 * (4 - n)));
    }

    private static int toExponentialString(bool sign, int eExp, U128 u128, int digitLen, Span<byte> ascii)
    {
        int eExpMask = eExp >> 31;
        int eExpAbs = (eExp ^ eExpMask) - eExpMask;
        int signLen = sign ? 1 : 0;
        int decimalPointLen = (digitLen > 1) ? 1 : 0;
        int printedDigitLen = Math.Max(digitLen, 1);
        int expELen = 1;
        int expSignLen = 1;
        byte expSignByte = (eExp < 0) ? ascii_minus : ascii_plus;
        int expDigitLen = Math.Max(digitLen_int_32(eExpAbs), 1);
        int totalLen = signLen + decimalPointLen + printedDigitLen + expELen + expSignLen + expDigitLen;
        if (sign)
        {
            ascii[0] = ascii_minus;
        }
        u128ToASCII(printedDigitLen, u128, ascii, signLen + decimalPointLen);
        if (decimalPointLen > 0)
        {
            ascii[signLen] = ascii[signLen + 1];
            ascii[signLen + 1] = ascii_dot;
        }
        int iE = signLen + decimalPointLen + printedDigitLen;
        ascii[iE] = ascii_E;
        ascii[iE + 1] = expSignByte;
        putExponentDigits(ascii, totalLen - expDigitLen, eExpAbs, expDigitLen);
        return totalLen;
    }

    private static int toEngineeringString(bool sign, int eExp, U128 u128, int digitLen, Span<byte> ascii)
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
        byte expSign = (adjustedExp < 0) ? ascii_minus : ascii_plus;
        int expSignLen = 1;
        int expDigitLen = Math.Max(digitLen_int_32(adjustedExpAbs), 1);
        int i;
        if (isZero)
        {
            i = signLen + 1 + ((zerExpAdjustment == 0) ? 0 : 1 + zerExpAdjustment);
        }
        else
        {
            int leftOfRadixPointCount = 1 + fnzExpAdjustment;
            int decimalPointLen = (digitLen > leftOfRadixPointCount) ? 1 : 0;
            int expAlignZeroCount = Math.Min(Math.Max(0, 1 + fnzExpAdjustment - digitLen), 2);
            i = signLen + decimalPointLen + digitLen + expAlignZeroCount;
        }

        int totalLen = i + ((adjustedExp == 0) ? 0 : 1 + expSignLen + expDigitLen);

        if (sign)
        {
            ascii[0] = ascii_minus;
        }
        if (isZero)
        {
            ascii[signLen] = ascii_0;
            if (zerExpAdjustment > 0)
            {
                ascii[signLen + 1] = ascii_dot;
                ascii[signLen + 2] = ascii_0;
                if (zerExpAdjustment > 1)
                {
                    ascii[signLen + 3] = ascii_0;
                }
            }
        }
        else
        {
            int leftOfRadixPointCount = 1 + fnzExpAdjustment;
            int decimalPointLen = (digitLen > leftOfRadixPointCount) ? 1 : 0;
            int expAlignZeroCount = Math.Min(Math.Max(0, 1 + fnzExpAdjustment - digitLen), 2);

            u128ToASCII(digitLen, u128, ascii, signLen + decimalPointLen);

            if (expAlignZeroCount >= 1)
            {
                int startZeroIdx = signLen + decimalPointLen + digitLen;
                if (expAlignZeroCount > 1)
                {
                    ascii[startZeroIdx] = ascii_0;
                    ascii[startZeroIdx + 1] = ascii_0;
                }
                else
                {
                    ascii[startZeroIdx] = ascii_0;
                }
            }
            else if (digitLen > leftOfRadixPointCount)
            {
                int j = 0;
                while (j < leftOfRadixPointCount)
                {
                    ascii[signLen + j] = ascii[signLen + j + 1];
                    j += 1;
                }
                ascii[signLen + leftOfRadixPointCount] = ascii_dot;
            }
        }

        if (adjustedExp != 0)
        {
            ascii[i] = ascii_E;
            ascii[i + 1] = expSign;
            putExponentDigits(ascii, i + 1 + expSignLen, adjustedExpAbs, expDigitLen);
        }
        return totalLen;
    }

    private static int toCoefficientQExpString(bool sign, int qExp, U128 u128, int digitLen, Span<byte> ascii)
    {
        int signLen = sign ? 1 : 0;
        int qExpAbs = (qExp < 0) ? -qExp : qExp;
        int printedDigitLen = Math.Max(digitLen, 1);
        int expELen = 1;
        int expSignLen = 1;
        byte expSignByte = (qExp < 0) ? ascii_minus : ascii_plus;
        int expDigitLen = Math.Max(digitLen_int_32(qExpAbs), 1);
        int totalLen = signLen + printedDigitLen + expELen + expSignLen + expDigitLen;
        if (sign)
        {
            ascii[0] = ascii_minus;
        }
        int i = signLen;
        u128ToASCII(printedDigitLen, u128, ascii, signLen);
        i += printedDigitLen;
        ascii[i] = ascii_E;
        i += 1;
        ascii[i] = expSignByte;
        i += expSignLen;
        putExponentDigits(ascii, i, qExpAbs, expDigitLen);
        i += expDigitLen;
        verify("", i == totalLen);
        return totalLen;
    }

    // FORMAT_INTEL_LIBBID, the text of Intel libbid's bid128_to_string: the coefficient and
    // qExp form with a sign always, + or -.
    private static int toIntelLibbidString(bool sign, int qExp, U128 u128, int digitLen, Span<byte> ascii)
    {
        ascii[0] = sign ? ascii_minus : ascii_plus;
        return 1 + toCoefficientQExpString(false, qExp, u128, digitLen, ascii.Slice(1));
    }

    // FORMAT_INTEL_LIBBID's infinities and NaNs: +Inf, -Inf, +NaN, -NaN, +SNaN, -SNaN. A
    // NaN's payload is not shown, as bid128_to_string does not show it.
    private static int toIntelLibbidNonFinite(d128 x, Span<byte> ascii)
    {
        int signBit = d128_signBit(x);
        int index = d128_isINF(x) ? 0 : (d128_isNotSNAN(x) ? 2 : 4);
        return copyLiteral(ascii, INTEL_LIBBID_SPECIAL_STRINGS[index + signBit]);
    }
}

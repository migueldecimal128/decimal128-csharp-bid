// decimal128 to-string formatting. `d128_format` is the boundary entry. Its style codes
// are the canonical package-boundary values, consistent with the Int-only Core
// boundary: FORMAT_AUTO, the GDAS to-scientific form (plain when the exponent is <= 0
// and the adjusted exponent is >= -6, scientific otherwise); FORMAT_EXPONENTIAL;
// FORMAT_ENGINEERING; FORMAT_COEFFICIENT_QEXP, the raw coefficient and qExp; and
// FORMAT_INTEL_LIBBID, the text of Intel libbid's bid128_to_string.
//
// `d128_formatInto` is the caller-buffer entry: the same text as ASCII bytes in a span
// of at least 64 bytes.
//
// In C#: `d128_format` renders directly into a heap-allocated string. `d128_formatInto`
// renders plain output of a coefficient below 2^64 from 8-digit lanes with 8-byte
// stores into the caller's span, and copies `d128_format`'s string otherwise.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.D128Constants;
using static Decimal128.Internal.IntegerParsePrint;

namespace Decimal128.Internal;

internal static class D128Print
{
    // Format-style selector codes for d128_format.
    public const int FORMAT_AUTO = 0;             // GDAS auto: plain within [-6,0], scientific otherwise
    public const int FORMAT_EXPONENTIAL = 1;      // always exponential
    public const int FORMAT_ENGINEERING = 2;      // scientific, exponent a multiple of 3
    public const int FORMAT_COEFFICIENT_QEXP = 3; // raw coefficient × 10^qExp
    public const int FORMAT_INTEL_LIBBID = 4;     // bid128_to_string's text: +123E-2, +Inf, +NaN, +SNaN

    // Renders `x` as text in `formatStyle`, one of the `FORMAT_*` styles.
    public static string d128_format(d128 x, int formatStyle)
    {
        return d128ToString(x, formatStyle);
    }

    // The room `d128_formatInto` needs in `dst`: every rendering is at most 42 bytes, and
    // the lane stores may run up to 7 bytes past the text.
    public const int FORMAT_INTO_ROOM = 64;

    // Writes the text of `x` in `formatStyle` (a `FORMAT_*` code) into dst as ASCII bytes
    // and returns how many it wrote: the same text as `d128_format`. dst must hold at
    // least FORMAT_INTO_ROOM bytes; bytes past the returned length, inside those 64, may
    // be overwritten with scratch. No terminator is written.
    public static int d128_formatInto(d128 x, int formatStyle, Span<byte> dst)
    {
        verify("d128_formatInto: dst needs FORMAT_INTO_ROOM bytes", (dst.Length >= FORMAT_INTO_ROOM));
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isCanonicalFinite(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128_formatInto(x, formatStyle, dst);
            }
        }
        if (((formatStyle == FORMAT_AUTO) || (formatStyle == FORMAT_ENGINEERING)) && d128.d128_isFIN(x))
        {
            U128 c = d128.d128_u128(x);
            if (c.dw1 == 0)
            {
                int qExp = d128.d128_qExp(x);
                if (qExp == 0)
                {
                    return writeInteger64(d128.d128_signFlag(x), (ulong)c.dw0, dst);
                }
                int n = digitLen_int_128(c.dw0, 0);
                int eExp = qExp + ((n == 0) ? 0 : n - 1);
                if ((qExp < 0) && (eExp >= minPlainExponent))
                {
                    return writeDecimalPoint64(d128.d128_signFlag(x), (ulong)c.dw0, n, -qExp, dst);
                }
            }
        }
        string text = d128ToString(x, formatStyle);
        int len = text.Length;
        int i = 0;
        while (i < len)
        {
            dst[i] = (byte)text[i];
            i += 1;
        }
        return len;
    }

    // ---- 64-bit coefficient fast path (d128_formatInto) ----
    //
    // Plain output (an integer, or digits with a decimal point and no exponent) of a
    // finite value whose coefficient fits in 64 bits (at most 20 digits). The coefficient
    // becomes up to three 8-digit lanes held in registers: l0 (top, at most 4 digits),
    // l1, l2 (low 8 digits), read as a 24-character, zero-padded digit string. A lane is
    // one ulong whose bytes are ASCII digits, first digit in the low byte. Any
    // 8-character window of the digit string is a funnel shift across two lanes, so
    // nothing is read back from memory. Each window is written with one 8-byte store;
    // windows are written left to right, so a later one overwrites any bytes an earlier
    // one wrote beyond its own, and the last may run up to 7 bytes past the text (at
    // most byte 35, inside FORMAT_INTO_ROOM). Integers below 16 go through the lanes too.

    private const ulong LANE_DIGIT_ZEROS = 0x3030303030303030UL;
    private const ulong LANE_ZERO_POINT_ZEROS = 0x3030303030302E30UL; // "0.000000"
    private const long M_U64_DIV_1E4_LANE = 0x346DC5D63886594BL;
    private const long M_U64_DIV_1E8_LANE = unchecked((long)0xABCC77118461CEFDUL);
    private const ulong LANE_1E8 = 100000000UL;

    // v < 1e8 -> its 8 decimal digits as one lane. Splits by 1e4 (multiply-high), then
    // divides every packed group by 100 and by 10 at once (multiply-shift-mask).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong render8Lane(ulong v)
    {
        ulong hi = (ulong)umulHi_64_64x64((long)v, M_U64_DIV_1E4_LANE) >> 11;
        ulong x = hi | ((v - hi * 10000) << 32);
        ulong y = ((x * 10486) >> 20) & 0x0000007F0000007FUL;
        x = y | ((x - y * 100) << 16);
        ulong z = ((x * 103) >> 10) & 0x000F000F000F000FUL;
        return (z | ((x - z * 10) << 8)) | LANE_DIGIT_ZEROS;
    }

    // Builds only the lanes `u` needs: one below 1e8, two below 1e16, else three; the
    // lanes not needed are 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void u64ToLanes(ulong u, out ulong l0, out ulong l1, out ulong l2)
    {
        if (u < LANE_1E8)
        {
            l0 = 0;
            l1 = 0;
            l2 = render8Lane(u);
            return;
        }
        ulong q1 = (ulong)umulHi_64_64x64((long)u, M_U64_DIV_1E8_LANE) >> 26;
        l2 = render8Lane(u - q1 * LANE_1E8);
        if (u < LANE_1E8 * LANE_1E8)
        {
            l0 = 0;
            l1 = render8Lane(q1);
            return;
        }
        ulong q2 = (ulong)umulHi_64_64x64((long)q1, M_U64_DIV_1E8_LANE) >> 26;
        l1 = render8Lane(q1 - q2 * LANE_1E8);
        l0 = render8Lane(q2);
    }

    // The 8 characters starting at position p (0..23) of the 24-character digit string.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong laneWindow(ulong l0, ulong l1, ulong l2, int p)
    {
        int k = p >> 3;
        int r = (p & 7) << 3;
        ulong a = (k == 0) ? l0 : ((k == 1) ? l1 : l2);
        ulong b = (k == 0) ? l1 : ((k == 1) ? l2 : 0UL);
        return (a >> r) | ((b << (56 - r)) << 8);
    }

    // Writes window w (first character in the low byte) at dst[i .. i + 7].
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void storeLane(Span<byte> dst, int i, ulong w)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(dst.Slice(i, 8), w);
    }

    // Integer output of coefficient u into dst; returns the length.
    private static int writeInteger64(bool sign, ulong u, Span<byte> dst)
    {
        int s = (sign) ? 1 : 0;
        int n = digitLen_int_128((long)u, 0);
        if (n == 0)
        {
            n = 1;
        }
        u64ToLanes(u, out ulong l0, out ulong l1, out ulong l2);
        dst[0] = ascii_minus;
        int p = 24 - n;
        int j = 0;
        while (j < n)
        {
            storeLane(dst, s + j, laneWindow(l0, l1, l2, p + j));
            j += 8;
        }
        return s + n;
    }

    // Decimal-point output of an n-digit coefficient u (n 0..20) with f digits after the
    // point (f - n <= 5; f <= 6 when n is 0) into dst; returns the length.
    private static int writeDecimalPoint64(bool sign, ulong u, int n, int f, Span<byte> dst)
    {
        int s = (sign) ? 1 : 0;
        u64ToLanes(u, out ulong l0, out ulong l1, out ulong l2);
        dst[0] = ascii_minus;
        int p = 24 - n;
        if (n > f)
        {
            int ip = n - f;
            int j = 0;
            while (j < ip)
            {
                storeLane(dst, s + j, laneWindow(l0, l1, l2, p + j));
                j += 8;
            }
            dst[s + ip] = ascii_dot;
            int at = s + ip + 1;
            j = 0;
            while (j < f)
            {
                storeLane(dst, at + j, laneWindow(l0, l1, l2, p + ip + j));
                j += 8;
            }
            return s + n + 1;
        }
        // "0." then f - n zeros, then the n digits: one prefix word, digits stored over its tail.
        storeLane(dst, s, LANE_ZERO_POINT_ZEROS);
        int at0 = s + 2 + (f - n);
        int k = 0;
        while (k < n)
        {
            storeLane(dst, at0 + k, laneWindow(l0, l1, l2, p + k));
            k += 8;
        }
        return s + 2 + f;
    }

    public static string d128ToString(d128 x, int formatStyle)
    {
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128.d128_isCanonicalFinite(x))
        {
            x = d128.d128_canonicalized(x);
            if (d128.d128_isFinite(x))
            {
                return d128ToString(x, formatStyle);
            }
        }
        if (d128.d128_isFIN(x))
        {
            return toFiniteString(d128.d128_signFlag(x), d128.d128_qExp(x), d128.d128_u128(x), formatStyle);
        }
        if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            return toIntelLibbidNonFinite(x);
        }
        return toNonFiniteString(x);
    }

    // [Inf+, Inf-, NaN+, NaN-, sNaN+, sNaN-]
    private static readonly string[] specialValueStrings = new string[] {
        "Infinity", "-Infinity", "NaN", "-NaN", "sNaN", "-sNaN"
    };

    // FORMAT_INTEL_LIBBID's non-finite values: a sign always, and no payload.
    private static readonly string[] intelLibbidSpecialStrings = new string[] {
        "+Inf", "-Inf", "+NaN", "-NaN", "+SNaN", "-SNaN"
    };

    private static string toNonFiniteString(d128 x)
    {
        int signBit = d128.d128_signBit(x);
        if (d128.d128_isINF(x))
        {
            return specialValueStrings[signBit];
        }
        int snanBit = !d128.d128_isNotSNAN(x) ? 1 : 0;
        int nanIndex = 2 + (snanBit << 1);
        string nanStr = specialValueStrings[nanIndex + signBit];
        U128 nanPayload = d128.d128_nanPayload(x);
        if (isZero_bool_128(nanPayload.dw0, nanPayload.dw1))
        {
            return nanStr;
        }

        int nanPrefLen = (snanBit == 1) ? 4 : 3;
        int prefLen = signBit + nanPrefLen;
        int digitLen = digitLen_int_128(nanPayload.dw0, nanPayload.dw1);
        int totalLen = prefLen + digitLen;

        return string.Create(totalLen, (signBit, snanBit, digitLen, nanPayload), (ascii, state) =>
        {
            if (state.signBit == 1)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            int i = state.signBit;
            if (state.snanBit == 1)
            {
                writeByte(ascii, i, ascii_s);
                i += 1;
            }
            writeByte(ascii, i, ascii_N);
            i += 1;
            writeByte(ascii, i, ascii_a);
            i += 1;
            writeByte(ascii, i, ascii_N);
            i += 1;
            u128ToASCII(state.digitLen, state.nanPayload, ascii, i);
        });
    }

    private static string toFiniteString(bool sign, int qExp, U128 u128, int formatStyle)
    {
        int digitLen = digitLen_int_128(u128.dw0, u128.dw1);
        int eExp = qExp + ((digitLen == 0) ? 0 : digitLen - 1);
        if (formatStyle == FORMAT_COEFFICIENT_QEXP)
        {
            return toCoefficientQExpString(sign, qExp, u128, digitLen);
        }
        if (formatStyle == FORMAT_INTEL_LIBBID)
        {
            return toIntelLibbidString(sign, qExp, u128, digitLen);
        }
        if (formatStyle != FORMAT_EXPONENTIAL)
        {
            if (qExp == 0)
            {
                return toIntegerString(sign, u128);
            }
            if (qExp < 0 && eExp >= minPlainExponent)
            {
                return toDecimalPointString(sign, qExp, u128, digitLen);
            }
            if (formatStyle == FORMAT_ENGINEERING)
            {
                return toEngineeringString(sign, eExp, u128, digitLen);
            }
        }
        return toExponentialString(sign, eExp, u128, digitLen);
    }

    private const int minPlainExponent = -6;

    private static readonly string[] smallIntegerStrings = new string[] {
        "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15",
        "-0", "-1", "-2", "-3", "-4", "-5", "-6", "-7", "-8", "-9", "-10", "-11", "-12", "-13", "-14", "-15"
    };

    private const int smallIntegerMaxxPow2 = 4;
    private const long smallIntegerMaxx = 1L << smallIntegerMaxxPow2;
    private const int smallIntegerBCE = (1 << (smallIntegerMaxxPow2 + 1)) - 1;

    private static string toIntegerString(bool sign, U128 u128)
    {
        long signBit = ((sign) ? 1L : 0L);
        if (cmp_int_128x128(u128.dw0, u128.dw1, smallIntegerMaxx, 0) < 0)
        {
            long raw = (signBit << smallIntegerMaxxPow2) + u128.dw0;
            int i = (int)(raw & smallIntegerBCE);
            return smallIntegerStrings[i];
        }
        int digitLen = digitLen_int_128(u128.dw0, u128.dw1);
        int signLen = (int)signBit;
        int totalLen = signLen + digitLen;

        return string.Create(totalLen, (sign, signLen, digitLen, u128), (ascii, state) =>
        {
            if (state.sign)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            u128ToASCII(state.digitLen, state.u128, ascii, state.signLen);
        });
    }

    private static string toDecimalPointString(bool sign, int qExp, U128 u128, int digitLen)
    {
        int digitsRightOfDecimal = -qExp;
        int leadingZeroCount = Math.Max(1 + digitsRightOfDecimal - digitLen, 0);
        int signLen = sign ? 1 : 0;
        int totalLen = signLen + leadingZeroCount + 1 + digitLen;

        return string.Create(totalLen, (sign, signLen, leadingZeroCount, digitsRightOfDecimal, digitLen, u128), (ascii, state) =>
        {
            if (state.sign)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            if (state.leadingZeroCount > 0)
            {
                writeByte(ascii, state.signLen, ascii_0);
                writeByte(ascii, state.signLen + 1, ascii_dot);
                int idx = state.signLen + 2;
                while (idx < state.signLen + state.leadingZeroCount + 1)
                {
                    writeByte(ascii, idx, ascii_0);
                    idx += 1;
                }
                u128ToASCII(state.digitLen, state.u128, ascii, state.signLen + state.leadingZeroCount + 1);
                return;
            }

            // leadingZeroCount == 0
            u128ToASCII(state.digitLen, state.u128, ascii, state.signLen);
            int iDot = ascii.Length - state.digitsRightOfDecimal - 1;
            int i = ascii.Length - 1;
            while (i > iDot)
            {
                writeByte(ascii, i, readByte(ascii, i - 1));
                i -= 1;
            }
            writeByte(ascii, iDot, ascii_dot);
        });
    }

    private static string toExponentialString(bool sign, int eExp, U128 u128, int digitLen)
    {
        int eExpMask = eExp >> 31;
        int eExpAbs = (eExp ^ eExpMask) - eExpMask;
        int signLen = sign ? 1 : 0;
        int decimalPointLen = (digitLen > 1) ? 1 : 0;
        int printedDigitLen = Math.Max(digitLen, 1);
        byte expSignByte = (eExp < 0) ? ascii_minus : ascii_plus;
        int expDigitLen = Math.Max(digitLen_int_32(eExpAbs), 1);
        int totalLen = signLen + decimalPointLen + printedDigitLen + 1 + 1 + expDigitLen;

        return string.Create(totalLen, (sign, signLen, decimalPointLen, printedDigitLen, u128, expSignByte, expDigitLen, eExpAbs), (ascii, state) =>
        {
            if (state.sign)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            u128ToASCII(state.printedDigitLen, state.u128, ascii, state.signLen + state.decimalPointLen);
            if (state.decimalPointLen > 0)
            {
                writeByte(ascii, state.signLen, readByte(ascii, state.signLen + 1));
                writeByte(ascii, state.signLen + 1, ascii_dot);
            }
            int iE = state.signLen + state.decimalPointLen + state.printedDigitLen;
            writeByte(ascii, iE, ascii_E);
            writeByte(ascii, iE + 1, state.expSignByte);
            renderTailDigitsBeforeIndex(state.expDigitLen, state.eExpAbs, ascii, ascii.Length);
        });
    }

    private static string toEngineeringString(bool sign, int eExp, U128 u128, int digitLen)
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
            if (eExp >= 0)
            {
                fnzExpAdjustment = eExp % 3;
            }
            else
            {
                fnzExpAdjustment = ((eExp % 3) + 3) % 3;
            }
        }
        int adjustedExp = eExp + zerExpAdjustment - fnzExpAdjustment;

        long adjustedExpMask = (long)adjustedExp >> 63;
        long adjustedExpAbs = ((long)adjustedExp ^ adjustedExpMask) - adjustedExpMask;
        byte expSign = (adjustedExp < 0) ? ascii_minus : ascii_plus;
        int expDigitLen = Math.Max(digitLen_int_32((int)adjustedExpAbs), 1);

        int i;
        if (isZero)
        {
            i = signLen + 1 + ((zerExpAdjustment == 0) ? 0 : 1 + zerExpAdjustment);
        }
        else
        {
            int expAlignZeroCount = Math.Min(Math.Max(0, 1 + fnzExpAdjustment - digitLen), 2);
            int leftOfRadixPointCount = 1 + fnzExpAdjustment;
            int decimalPointLen = (digitLen > leftOfRadixPointCount) ? 1 : 0;
            i = signLen + decimalPointLen + digitLen + expAlignZeroCount;
        }

        int totalLen = i + ((adjustedExp == 0) ? 0 : 1 + 1 + expDigitLen);

        return string.Create(totalLen, (sign, signLen, isZero, zerExpAdjustment, fnzExpAdjustment, adjustedExp, adjustedExpAbs, expSign, expDigitLen, u128, digitLen, i), (ascii, state) =>
        {
            if (state.sign)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            if (state.isZero)
            {
                writeByte(ascii, state.signLen, ascii_0);
                if (state.zerExpAdjustment > 0)
                {
                    writeByte(ascii, state.signLen + 1, ascii_dot);
                    writeByte(ascii, state.signLen + 2, ascii_0);
                    if (state.zerExpAdjustment > 1)
                    {
                        writeByte(ascii, state.signLen + 3, ascii_0);
                    }
                }
            }
            else
            {
                int expAlignZeroCount = Math.Min(Math.Max(0, 1 + state.fnzExpAdjustment - state.digitLen), 2);
                int leftOfRadixPointCount = 1 + state.fnzExpAdjustment;
                int decimalPointLen = (state.digitLen > leftOfRadixPointCount) ? 1 : 0;
                u128ToASCII(state.digitLen, state.u128, ascii, state.signLen + decimalPointLen);

                if (expAlignZeroCount >= 1)
                {
                    int startZeroIdx = state.signLen + decimalPointLen + state.digitLen;
                    if (expAlignZeroCount > 1)
                    {
                        writeByte(ascii, startZeroIdx, ascii_0);
                        writeByte(ascii, startZeroIdx + 1, ascii_0);
                    }
                    else
                    {
                        writeByte(ascii, startZeroIdx, ascii_0);
                    }
                }
                else if (state.digitLen > leftOfRadixPointCount)
                {
                    int j = 0;
                    while (j < leftOfRadixPointCount)
                    {
                        writeByte(ascii, state.signLen + j, readByte(ascii, state.signLen + j + 1));
                        j += 1;
                    }
                    writeByte(ascii, state.signLen + leftOfRadixPointCount, ascii_dot);
                }
            }

            if (state.adjustedExp != 0)
            {
                writeByte(ascii, state.i, ascii_E);
                writeByte(ascii, state.i + 1, state.expSign);
                uIntToASCII(state.expDigitLen, (int)state.adjustedExpAbs, ascii, state.i + 2);
            }
        });
    }

    private static string toCoefficientQExpString(bool sign, int qExp, U128 u128, int digitLen)
    {
        int signLen = sign ? 1 : 0;
        int qExpAbs = Math.Abs(qExp);
        int printedDigitLen = Math.Max(digitLen, 1);
        byte expSignByte = (qExp < 0) ? ascii_minus : ascii_plus;
        int expDigitLen = Math.Max(digitLen_int_32(qExpAbs), 1);
        int totalLen = signLen + printedDigitLen + 1 + 1 + expDigitLen;

        return string.Create(totalLen, (sign, signLen, qExpAbs, printedDigitLen, expSignByte, expDigitLen, u128), (ascii, state) =>
        {
            if (state.sign)
            {
                writeByte(ascii, 0, ascii_minus);
            }
            u128ToASCII(state.printedDigitLen, state.u128, ascii, state.signLen);
            int idx = state.signLen + state.printedDigitLen;
            writeByte(ascii, idx, ascii_E);
            writeByte(ascii, idx + 1, state.expSignByte);
            u64ToASCII(state.expDigitLen, state.qExpAbs, ascii, idx + 2);
        });
    }

    // FORMAT_INTEL_LIBBID, the text of Intel libbid's bid128_to_string: the coefficient and
    // qExp form with a sign always, + or -.
    private static string toIntelLibbidString(bool sign, int qExp, U128 u128, int digitLen)
    {
        string signText = sign ? "-" : "+";
        return signText + toCoefficientQExpString(false, qExp, u128, digitLen);
    }

    // FORMAT_INTEL_LIBBID's infinities and NaNs: +Inf, -Inf, +NaN, -NaN, +SNaN, -SNaN. A NaN's
    // payload is not shown, as bid128_to_string does not show it.
    private static string toIntelLibbidNonFinite(d128 x)
    {
        int signBit = d128.d128_signBit(x);
        int index = d128.d128_isINF(x) ? 0 : (d128.d128_isNotSNAN(x) ? 2 : 4);
        return intelLibbidSpecialStrings[index + signBit];
    }
}

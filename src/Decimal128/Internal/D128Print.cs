// decimal128 to-string formatting. `d128_format` is the boundary entry. Its style codes
// are the canonical package-boundary values, consistent with the Int-only Core
// boundary: FORMAT_AUTO, the GDAS to-scientific form (plain when the exponent is <= 0
// and the adjusted exponent is >= -6, scientific otherwise); FORMAT_EXPONENTIAL;
// FORMAT_ENGINEERING; and FORMAT_COEFFICIENT_QEXP, the raw coefficient and qExp.
//
// In C#: renders directly into a heap-allocated string.

using System;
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

    // Renders `x` as text in `formatStyle`, one of the `FORMAT_*` styles.
    public static string d128_format(d128 x, int formatStyle)
    {
        return d128ToString(x, formatStyle);
    }

    public static string d128ToString(d128 x, int formatStyle)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            return toFiniteString(d128.d128_signFlag(x), d128.d128_qExp(x), d128.d128_u128(x), formatStyle);
        }
        return toNonFiniteString(x);
    }

    // [Inf+, Inf-, NaN+, NaN-, sNaN+, sNaN-]
    private static readonly string[] specialValueStrings = new string[] {
        "Infinity", "-Infinity", "NaN", "-NaN", "sNaN", "-sNaN"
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
}

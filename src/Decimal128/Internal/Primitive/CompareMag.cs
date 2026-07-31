// Magnitude compare of two FNZ (finite nonzero) values, used by add/subtract and
// the compare family. A binary-exponent bracket pre-check (compareBExpMagnitude)
// resolves most cases without aligning; ties fall through to an aligned 128-bit
// compare. The full IEEE compare surface lands with the compare operators.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.BExpMinMax;

namespace Decimal128.Internal;

internal static class CompareMag
{
    private static int eExpFnz(int qExp, int digitLen)
    {
        verify("", digitLen > 0);
        return qExp + digitLen - 1;
    }

    private static int compareBExpMagnitudeFnzFnz(int xQExp, int xBitLen, int xDigitLen, int yQExp, int yBitLen, int yDigitLen)
    {
        int xE = eExpFnz(xQExp, xDigitLen);
        int yE = eExpFnz(yQExp, yDigitLen);
        if (xE != yE)
        {
            return (int)((long)(xE - yE) >> 63) | 1; // -1 or 1
        }
        if (calcBExpMin(xBitLen, xQExp) > calcBExpMax(yBitLen, yQExp))
        {
            return 1;
        }
        if (calcBExpMax(xBitLen, xQExp) < calcBExpMin(yBitLen, yQExp))
        {
            return -1;
        }
        return 0;
    }

    public static int cmpMagFnzFnz(d128 x, d128 y)
    {
        verify("", d128.d128_isFNZ(x) && d128.d128_isFNZ(y));
        int qDelta = d128.d128_qExp(x) - d128.d128_qExp(y);
        if (qDelta >= 34)
        {
            return 1;
        }
        if (qDelta <= -34)
        {
            return -1;
        }
        U128 xCoeff = d128.d128_u128(x);
        U128 yCoeff = d128.d128_u128(y);
        int xBitLen = bitLen_int_128(xCoeff.dw0, xCoeff.dw1);
        int yBitLen = bitLen_int_128(yCoeff.dw0, yCoeff.dw1);
        int xDigitLen = digitLen_int_128_withBitLen(xCoeff.dw0, xCoeff.dw1, xBitLen);
        int yDigitLen = digitLen_int_128_withBitLen(yCoeff.dw0, yCoeff.dw1, yBitLen);
        int cmpBExp = compareBExpMagnitudeFnzFnz(d128.d128_qExp(x), xBitLen, xDigitLen, d128.d128_qExp(y), yBitLen, yDigitLen);
        if (cmpBExp != 0)
        {
            return cmpBExp;
        }
        U128 xAligned = xCoeff;
        U128 yAligned = yCoeff;
        qDelta = d128.d128_qExp(x) - d128.d128_qExp(y);
        if (qDelta > 0)
        {
            xAligned = mulPow10_128_128(xAligned.dw0, xAligned.dw1, qDelta);
        }
        else if (qDelta < 0)
        {
            yAligned = mulPow10_128_128(yAligned.dw0, yAligned.dw1, -qDelta);
        }
        return cmp_int_128x128(xAligned.dw0, xAligned.dw1, yAligned.dw0, yAligned.dw1);
    }
}

// The length family (PrimitiveLayer.md D6, D22).
// Implements bitLen / digitLen over 128- and 256-bit magnitudes.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal static class CalcBitLenDigitLen
{
    public static int calcBitLenInt(int x)
    {
        verify("", x >= 0);
        return 32 - BitOperations.LeadingZeroCount((uint)x);
    }

    public static int digitLen_int_32(int x)
    {
        verify("", x >= 0);
        int bitLen = calcBitLenInt(x);
        ulong x64 = (ulong)x;
        return calcDigitLen64(bitLen, x64);
    }

    public static int calcDigitLen64(int bitLen, ulong x)
    {
        int loDigitCount = (bitLen * 1233) >> 12;
        int hiDigitCount = loDigitCount + 1;
        if (x < (ulong)PrimitiveTables.pow10_128_dw0(loDigitCount))
        {
            return loDigitCount;
        }
        return hiDigitCount;
    }

    public static int bitLen_int_128(long xDw0, long xDw1)
    {
        if (xDw1 != 0)
        {
            return 128 - BitOperations.LeadingZeroCount((ulong)xDw1);
        }
        return 64 - BitOperations.LeadingZeroCount((ulong)xDw0);
    }

    public static int digitLen_int_128(long xDw0, long xDw1)
    {
        return digitLen_int_128_withBitLen(xDw0, xDw1, bitLen_int_128(xDw0, xDw1));
    }

    public static int digitLen_int_128_withBitLen(long xDw0, long xDw1, int bitLen)
    {
        int loDigitCount = (bitLen * 1233) >> 12;
        int hiDigitCount = loDigitCount + 1;
        if (cmp_int_128x128(xDw0, xDw1, PrimitiveTables.pow10_128_dw0(loDigitCount), PrimitiveTables.pow10_128_dw1(loDigitCount)) < 0)
        {
            return loDigitCount;
        }
        return hiDigitCount;
    }

    public static int bitLen_int_256(long xDw0, long xDw1, long xDw2, long xDw3)
    {
        if ((xDw2 | xDw3) != 0)
        {
            if (xDw3 != 0)
            {
                return 256 - BitOperations.LeadingZeroCount((ulong)xDw3);
            }
            return 192 - BitOperations.LeadingZeroCount((ulong)xDw2);
        }
        if (xDw1 != 0)
        {
            return 128 - BitOperations.LeadingZeroCount((ulong)xDw1);
        }
        return 64 - BitOperations.LeadingZeroCount((ulong)xDw0);
    }

    public static int digitLen_int_256(long xDw0, long xDw1, long xDw2, long xDw3)
    {
        if ((xDw2 | xDw3) != 0)
        {
            return digitLen_int_256_withBitLen(xDw0, xDw1, xDw2, xDw3, bitLen_int_256(xDw0, xDw1, xDw2, xDw3));
        }
        return digitLen_int_128_withBitLen(xDw0, xDw1, bitLen_int_128(xDw0, xDw1));
    }

    public static int digitLen_int_256_withBitLen(long xDw0, long xDw1, long xDw2, long xDw3, int bitLen)
    {
        if (bitLen <= 128)
        {
            return digitLen_int_128_withBitLen(xDw0, xDw1, bitLen);
        }
        // bitLen > 128: needs the POW10_256 lookup. 10^39 has bit length 130.
        int loDigitCount = Math.Max((bitLen * 1233) >> 12, 39);
        int b = loDigitCount - 39;
        U256 pow = new U256(PrimitiveTables.pow10_256_dw0(b), PrimitiveTables.pow10_256_dw1(b), PrimitiveTables.pow10_256_dw2(b), PrimitiveTables.pow10_256_dw3(b));
        U256 x = new U256(xDw0, xDw1, xDw2, xDw3);
        if (less(x, pow))
        {
            return loDigitCount;
        }
        return loDigitCount + 1;
    }

    public static bool less(U256 x, U256 y)
    {
        int ch = cmp_int_128x128(x.dw2, x.dw3, y.dw2, y.dw3);
        if (ch != 0)
        {
            return ch < 0;
        }
        return cmp_int_128x128(x.dw0, x.dw1, y.dw0, y.dw1) < 0;
    }

    public static int digitLen(this U256 x)
    {
        return digitLen_int_256(x.dw0, x.dw1, x.dw2, x.dw3);
    }
}

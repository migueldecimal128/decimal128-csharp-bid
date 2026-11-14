// Double bridges for the square-root seed (Core MagnitudeSqrt).

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class U256Double
{
    // scalb2 returns x * 2^n, building the power of two directly.
    private static double scalb2(double x, int n)
    {
        return x * BitConverter.UInt64BitsToDouble((ulong)(n + 1023) << 52);
    }

    // u256ToFloorDouble renders the top (at most) 53 bits of x scaled by their bit
    // position — x floored to double precision.
    public static double u256ToFloorDouble(U256 x)
    {
        int bitLen = CalcBitLenDigitLen.bitLen_int_256(x.dw0, x.dw1, x.dw2, x.dw3);
        if (bitLen == 0)
        {
            return 0.0;
        }
        int hiBitLen = Math.Min(53, bitLen);
        int hiBitIndex = bitLen - hiBitLen;
        U256 topBits = U256.shr_256_256(x.dw0, x.dw1, x.dw2, x.dw3, hiBitIndex);
        double hiBits = (ulong)topBits.dw0;
        return scalb2(hiBits, hiBitIndex);
    }

    // u128FromDouble widens a finite, non-negative double's integer value to a
    // U128, truncating any fraction.
    public static U128 u128FromDouble(double d)
    {
        ulong b = BitConverter.DoubleToUInt64Bits(d);
        int exp = (int)((b >> 52) & 0x7FF) - 1023;
        if (exp < 0)
        {
            return new U128(0);
        }
        ulong significand = (b & ((1UL << 52) - 1)) | (1UL << 52);
        if (exp <= 52)
        {
            return U128Arith.fromLoHi_128_64x64((long)(significand >> (52 - exp)), 0);
        }
        return U128Arith.shl_128_128((long)significand, 0, exp - 52);
    }
}

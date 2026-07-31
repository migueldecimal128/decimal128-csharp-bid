// Conservative lower/upper bounds on the binary exponent of a finite decimal
// value x = coeff·10^qExp, via fixed-point qExp·log2(10). Branch-free; the
// returned bounds always bracket the true binary exponent.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class BExpMinMax
{
    // log2(10) ≈ const / 2^32 (FLOOR <= true <= CEIL).
    private const long log2_10_floor = 14_267_572_564L;
    private const long log2_10_ceil  = 14_267_572_565L;

    public static int calcBExpMin(int bitLen, int qExp)
    {
        long bitLenNonZeroMask = ((long)(0 - bitLen)) >> 63;
        long bitLenLess1 = (long)(bitLen - 1);
        long scaledFloor = ((long)qExp * log2_10_floor) >> 32;
        long scaledCeil = ((long)qExp * log2_10_ceil) >> 32;
        long bExpMinWhenPos = (bitLenLess1 + scaledFloor) & bitLenNonZeroMask;
        long bExpMinWhenNeg = (bitLenLess1 + scaledCeil) & bitLenNonZeroMask;
        long signMask = (long)qExp >> 63;
        return (int)((bExpMinWhenNeg & signMask) | (bExpMinWhenPos & ~signMask));
    }

    public static int calcBExpMax(int bitLen, int qExp)
    {
        long bitLenNonZeroMask = ((long)(0 - bitLen)) >> 63;
        long scaledNegCeil = ((long)qExp * (0 - log2_10_ceil)) >> 32;
        long scaledNegFloor = ((long)qExp * (0 - log2_10_floor)) >> 32;
        long bExpMaxWhenPos = (bitLen - scaledNegCeil - 1) & bitLenNonZeroMask;
        long bExpMaxWhenNeg = (bitLen - scaledNegFloor - 1) & bitLenNonZeroMask;
        long signMask = (long)qExp >> 63;
        return (int)((bExpMaxWhenNeg & signMask) | (bExpMaxWhenPos & ~signMask));
    }
}

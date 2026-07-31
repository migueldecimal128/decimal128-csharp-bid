// D38 magnitude comparison. Transliterated from the Swift Core D38Compare.swift.

using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.D38;

namespace Decimal128.Internal;

internal static class D38Compare
{
    public static int d38_cmpMag(D38 x, D38 y)
    {
        int qDelta = d38_qExp(x) - d38_qExp(y);
        if (qDelta == 0)
        {
            return cmp_int_128x128(x.coeffLo64, x.coeffHi64, y.coeffLo64, y.coeffHi64);
        }
        U256 xAligned;
        U256 yAligned;
        if (qDelta > 0)
        {
            xAligned = mulPow10_256_128(x.coeffLo64, x.coeffHi64, qDelta);
            yAligned = new U256(y.coeffLo64, y.coeffHi64, 0, 0);
        }
        else
        {
            xAligned = new U256(x.coeffLo64, x.coeffHi64, 0, 0);
            yAligned = mulPow10_256_128(y.coeffLo64, y.coeffHi64, -qDelta);
        }
        return xAligned.CompareTo(yAligned);
    }
}

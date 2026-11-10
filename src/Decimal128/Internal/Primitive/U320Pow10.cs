// Comparisons against 10^p for the D48 domain (D48CsharpWorkOrder.md CS-4; Swift
// U320Pow10.swift): the digit count, and the residue of a remainder against a power of
// ten or a general divisor. Every power of ten is read at its own width from regions
// A/B (10^0..10^77, POW10) or region C (10^78..10^96, POW10_320); none is built as a
// five-limb value.

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal static class U320Pow10
{
    // -1, 0 or 1 as x <, ==, > 10^p, 0 <= p <= 96. Compares only the limbs 10^p
    // occupies; any nonzero limb of x above them makes x larger.
    public static int cmp_int_320_pow10(U320 x, int p)
    {
        verify("", (p >= 0) && (p <= 96));
        if (p <= 38)
        {
            if ((x.dw2 | x.dw3 | x.dw4) != 0L)
            {
                return 1;
            }
            return cmp_int_128x128(x.dw0, x.dw1, pow10_128_dw0(p), pow10_128_dw1(p));
        }
        if (p <= 77)
        {
            if (x.dw4 != 0L)
            {
                return 1;
            }
            int j = p - 39;
            return U320.cmp_int_320x320(new U320(x.dw0, x.dw1, x.dw2, x.dw3, 0L),
                new U320(pow10_256_dw0(j), pow10_256_dw1(j), pow10_256_dw2(j), pow10_256_dw3(j), 0L));
        }
        int i = p - 78;
        return U320.cmp_int_320x320(x,
            new U320(pow10_320_dw0(i), pow10_320_dw1(i), pow10_320_dw2(i), pow10_320_dw3(i), pow10_320_dw4(i)));
    }

    // Decimal digit count; 0 for x == 0 (as digitLen_int_128). The bit-length estimate
    // picks 10^lo, and the comparison runs at that power's width.
    public static int digitLen_320(U320 x)
    {
        int bits = U320.bitLen_int_320(x);
        if (bits == 0)
        {
            return 0;
        }
        int lo = (bits * 1233) >> 12;  // <= 96 for bits <= 320
        return (cmp_int_320_pow10(x, lo) < 0) ? lo : lo + 1;
    }

    // Residue of `rem` against 10^p, 0 <= rem < 10^p, p <= 48: for the add/sub paths
    // where the smaller operand drops entirely. rem < 10^48 < 2^160, so 2*rem and 10^p
    // both fit three limbs.
    public static Residue residueFromRemainderPow10_320(U320 rem, int p)
    {
        verify("", (p >= 0) && (p <= 48));
        verify("rem >= 10^p", cmp_int_320_pow10(rem, p) < 0);
        if (rem.isZero)
        {
            return Residue.EXACT;
        }
        int c = cmp_int_320_pow10(U320.add_320_320x320(rem, rem), p);
        if (c < 0)
        {
            return Residue.LT_HALF;
        }
        if (c == 0)
        {
            return Residue.HALF;
        }
        return Residue.GT_HALF;
    }

    // Residue of `rem` against a general divisor, 0 <= rem < divisor <= 10^96 (so
    // 2*rem < 2^320): the D48 divide's remainder.
    public static Residue residueFromRemainderDivisor_320(U320 rem, U320 divisor)
    {
        verify("rem >= divisor", U320.cmp_int_320x320(rem, divisor) < 0);
        if (rem.isZero)
        {
            return Residue.EXACT;
        }
        int c = U320.cmp_int_320x320(U320.add_320_320x320(rem, rem), divisor);
        if (c < 0)
        {
            return Residue.LT_HALF;
        }
        if (c == 0)
        {
            return Residue.HALF;
        }
        return Residue.GT_HALF;
    }
}

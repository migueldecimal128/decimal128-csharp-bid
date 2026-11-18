// Residue classification (PrimitiveLayer.md §4; CrossPlatformArchitecture.md §6.4).
// A residue classifies the remainder discarded by a truncating operation.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

// Residue is a 2-bit value defined at the primitive layer (D17/§6.4).
// Bit 1 is the rounding bit, and Bit 0 is the sticky bit.
internal enum Residue : int
{
    EXACT   = 0, // 0b00
    LT_HALF = 1, // 0b01
    HALF    = 2, // 0b10
    GT_HALF = 3  // 0b11
}

internal static class ResidueClassify
{
    // Debug spelling of a residue value.
    public static string residueName(Residue residue)
    {
        if (residue == Residue.EXACT)
        {
            return "EXACT";
        }
        else if (residue == Residue.LT_HALF)
        {
            return "LT_HALF";
        }
        else if (residue == Residue.HALF)
        {
            return "HALF";
        }
        else if (residue == Residue.GT_HALF)
        {
            return "GT_HALF";
        }
        else
        {
            return "<<< INVALID RESIDUE >>>";
        }
    }

    private const int digitResidueMap = 0b11_11_11_11_10_01_01_01_01_00;

    // Residue of a single discarded decimal digit: 0 -> EXACT, 1-4 -> LT_HALF, 5
    // -> HALF, 6-9 -> GT_HALF.
    public static Residue residueFromDecimalDigit(int digit)
    {
        verify("", digit < 10);
        return (Residue)((digitResidueMap >> (digit << 1)) & 3);
    }

    // Residue of the remainder of a truncating division. The divPow10 kernels
    // classify in place and return Quot*Residue directly (the D17 shape). The
    // _pow10 forms look up the 10^pow10 divisor; the _divisor forms take an
    // arbitrary divisor (also used by Core's general-division residue).
    public static Residue residueFromRemainderPow10_64(long remainder, int pow10)
    {
        return residueFromRemainderDivisor_64(remainder, PrimitiveTables.pow10_128_dw0(pow10));
    }

    public static Residue residueFromRemainderDivisor_64(long remainder, long divisor)
    {
        if (ushr_64_64(remainder, 63) == 0)
        {
            if (remainder == 0)
            {
                return Residue.EXACT;
            }
            long doubled = (long)((ulong)remainder << 1);
            int c = ucmp_int_64x64(doubled, divisor);
            int ge = (c >= 0) ? 1 : 0;
            int eq = (c == 0) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.GT_HALF;
    }

    // Residue of a 128-bit remainder against 10^pow10.
    public static Residue residueFromRemainderPow10_128(long remDw0, long remDw1, int pow10)
    {
        verify("", pow10 >= 0 && pow10 <= 38);
        return residueFromRemainderDivisor_128(remDw0, remDw1, PrimitiveTables.pow10_128_dw0(pow10), PrimitiveTables.pow10_128_dw1(pow10));
    }

    public static Residue residueFromRemainderDivisor_128(long remDw0, long remDw1, long divDw0, long divDw1)
    {
        if ((remDw1 >> 63) == 0)
        {
            if (isZero_bool_128(remDw0, remDw1))
            {
                return Residue.EXACT;
            }
            U128 doubled = shl_128_128(remDw0, remDw1, 1);
            int c = cmp_int_128x128(doubled.dw0, doubled.dw1, divDw0, divDw1);
            int ge = (c >= 0) ? 1 : 0;
            int eq = (c == 0) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.GT_HALF;
    }
}

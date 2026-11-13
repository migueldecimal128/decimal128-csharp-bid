// Core-layer residue helpers (D17).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Tier0;

namespace Decimal128.Internal;

internal static class ResidueCore
{
    public static Residue residueMerge(Residue leftResidue, Residue rightResidue)
    {
        verify("", ((int)leftResidue | (int)rightResidue) <= 3);
        return (Residue)(((int)leftResidue | (int)rightResidue >> 1 | (int)rightResidue & 1) & 3);
    }

    public static Residue residueSubtractionInverse(Residue residue)
    {
        verify("", (int)residue <= 3);
        const int inverseMap = 0x1230;
        return (Residue)((inverseMap >> ((int)residue << 2)) & 0x3);
    }

    public static Residue residueFromRemainderDivisor_256(U256 remainder, U256 divisor)
    {
        if ((remainder.dw3 >> 63) == 0)
        {
            if ((remainder.dw2 | remainder.dw0) == 0 && (remainder.dw3 | remainder.dw1) == 0)
            {
                return Residue.EXACT;
            }
            U256 doubled = shl1_256_256(remainder.dw0, remainder.dw1, remainder.dw2, remainder.dw3);
            int ge = !CalcBitLenDigitLen.less(doubled, divisor) ? 1 : 0;
            int eq = (doubled == divisor) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.GT_HALF;
    }

    public static Residue residueFromDecadeWithDigitLen_128(long dw0, long dw1, int digitLen)
    {
        if (digitLen >= 0 && digitLen <= 38)
        {
            U128 halfPow10 = shr_128_128(pow10_128_dw0(digitLen), pow10_128_dw1(digitLen), 1);
            int c = cmp_int_128x128(dw0, dw1, halfPow10.dw0, halfPow10.dw1);
            int ge = (c >= 0) ? 1 : 0;
            int eq = (c == 0) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        verify("", digitLen == 39);
        return Residue.LT_HALF;
    }

    public static Residue residueFromDecadeWithDigitLen_256(U256 u256, int digitLen)
    {
        if ((u256.dw2 | u256.dw3) == 0)
        {
            verify("", digitLen >= 0 && digitLen <= 39);
            return residueFromDecadeWithDigitLen_128(u256.dw0, u256.dw1, digitLen);
        }
        if (digitLen >= 39 && digitLen <= 77)
        {
            int i = digitLen - 39;
            U256 halfPow10 = shr1_256_256(pow10_256_dw0(i), pow10_256_dw1(i), pow10_256_dw2(i), pow10_256_dw3(i));
            int ge = !CalcBitLenDigitLen.less(u256, halfPow10) ? 1 : 0;
            int eq = (u256 == halfPow10) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        impossible("invalid digitLen");
        return 0; // unreachable
    }

    private const int digitResidueMap = 0b11_11_11_11_10_01_01_01_01_00;

    public static Residue residueFromDecimalDigit(int digit)
    {
        verify("", digit < 10);
        return (Residue)((digitResidueMap >> (digit << 1)) & 3);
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

    public static Residue residueFromRemainderPow10_64(long remainder, int pow10)
    {
        return residueFromRemainderDivisor_64(remainder, pow10_128_dw0(pow10));
    }

    public static Residue residueFromRemainderPow10_128(long remDw0, long remDw1, int pow10)
    {
        verify("", pow10 >= 0 && pow10 <= 38);
        return residueFromRemainderDivisor_128(remDw0, remDw1, pow10_128_dw0(pow10), pow10_128_dw1(pow10));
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

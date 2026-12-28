// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// A residue classifies the remainder discarded by a truncating operation, relative to
// half an ulp of the kept result (D17):
//   RESIDUE_EXACT   (0) -- remainder == 0
//   RESIDUE_LT_HALF (1) -- 0 < 2*remainder < divisor
//   RESIDUE_HALF    (2) -- 2*remainder == divisor
//   RESIDUE_GT_HALF (3) -- 2*remainder > divisor
// Encoding: bit 1 is the round bit (>= half), bit 0 is the sticky bit -- residue =
// (round << 1) | sticky. A residue is a plain 2-bit Int defined at the primitive layer
// (no wrapper type). The primitive layer holds the constants and the classifiers over
// 64- and 128-bit remainders; the Core helpers merge residues, map them through
// subtraction, and classify 256-bit remainders and decades. Direction semantics -- what
// a residue means under a rounding mode -- live in Round.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal enum Residue : int
{
    RESIDUE_EXACT   = 0, // 0b00
    RESIDUE_LT_HALF = 1, // 0b01
    RESIDUE_HALF    = 2, // 0b10
    RESIDUE_GT_HALF = 3  // 0b11
}

internal static class ResidueClassify
{
    // Debug spelling of a residue value.
    internal static string residueName(Residue residue)
    {
        if (residue == Residue.RESIDUE_EXACT)
        {
            return "EXACT";
        }
        else if (residue == Residue.RESIDUE_LT_HALF)
        {
            return "LT_HALF";
        }
        else if (residue == Residue.RESIDUE_HALF)
        {
            return "HALF";
        }
        else if (residue == Residue.RESIDUE_GT_HALF)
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
    internal static Residue residueFromDecimalDigit(int digit)
    {
        verify("", digit < 10);
        return (Residue)((digitResidueMap >> (digit << 1)) & 3);
    }

    // Residue of the remainder of a truncating division. The divPow10 kernels
    // classify in place and return Quot*Residue directly (the D17 shape). The
    // _pow10 forms look up the 10^pow10 divisor; the _divisor forms take an
    // arbitrary divisor (also used by Core's general-division residue).
    internal static Residue residueFromRemainderPow10_64(long remainder, int pow10)
    {
        return residueFromRemainderDivisor_64(remainder, PrimitiveTables.pow10_128_dw0(pow10));
    }

    internal static Residue residueFromRemainderDivisor_64(long remainder, long divisor)
    {
        if (ushr_64_64(remainder, 63) == 0)
        {
            if (remainder == 0)
            {
                return Residue.RESIDUE_EXACT;
            }
            long doubled = (long)((ulong)remainder << 1);
            int c = ucmp_int_64x64(doubled, divisor);
            int ge = (c >= 0) ? 1 : 0;
            int eq = (c == 0) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.RESIDUE_GT_HALF;
    }

    // Residue of a 128-bit remainder against 10^pow10.
    internal static Residue residueFromRemainderPow10_128(long remDw0, long remDw1, int pow10)
    {
        verify("", pow10 >= 0 && pow10 <= 38);
        return residueFromRemainderDivisor_128(remDw0, remDw1, PrimitiveTables.pow10_128_dw0(pow10), PrimitiveTables.pow10_128_dw1(pow10));
    }

    internal static Residue residueFromRemainderDivisor_128(long remDw0, long remDw1, long divDw0, long divDw1)
    {
        if ((remDw1 >> 63) == 0)
        {
            if (isZero_bool_128(remDw0, remDw1))
            {
                return Residue.RESIDUE_EXACT;
            }
            U128 doubled = shl_128_128(remDw0, remDw1, 1);
            int c = cmp_int_128x128(doubled.dw0, doubled.dw1, divDw0, divDw1);
            int ge = (c >= 0) ? 1 : 0;
            int eq = (c == 0) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.RESIDUE_GT_HALF;
    }
}

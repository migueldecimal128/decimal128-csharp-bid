// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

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
    // Merges two residues from a single quantity (left = the higher-order
    // truncation).
    internal static Residue residueMerge(Residue leftResidue, Residue rightResidue)
    {
        verify("", ((int)leftResidue | (int)rightResidue) <= 3);
        return (Residue)(((int)leftResidue | (int)rightResidue >> 1 | (int)rightResidue & 1) & 3);
    }

    // The residue of the additive inverse (subtraction) of a value.
    internal static Residue residueSubtractionInverse(Residue residue)
    {
        verify("", (int)residue <= 3);
        const int inverseMap = 0x1230;
        return (Residue)((inverseMap >> ((int)residue << 2)) & 0x3);
    }

    // Residue of a 256-bit remainder against a 256-bit divisor.
    internal static Residue residueFromRemainderDivisor_256(U256 remainder, U256 divisor)
    {
        if ((remainder.dw3 >> 63) == 0)
        {
            if (isZero_bool_128(remainder.dw2 | remainder.dw0, remainder.dw3 | remainder.dw1))
            {
                return Residue.RESIDUE_EXACT;
            }
            U256 doubled = shl1_256_256(remainder.dw0, remainder.dw1, remainder.dw2, remainder.dw3);
            int ge = !CalcBitLenDigitLen.less(doubled, divisor) ? 1 : 0;
            int eq = (doubled == divisor) ? 1 : 0;
            return (Residue)((ge << 1) | (1 ^ eq));
        }
        return Residue.RESIDUE_GT_HALF;
    }

    // Residue of truncating an entire decade (all digitLen digits) from a value.
    internal static Residue residueFromDecadeWithDigitLen_128(long dw0, long dw1, int digitLen)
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
        return Residue.RESIDUE_LT_HALF;
    }

    internal static Residue residueFromDecadeWithDigitLen_256(U256 u256, int digitLen)
    {
        if (isZero_bool_128(u256.dw2, u256.dw3))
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
}

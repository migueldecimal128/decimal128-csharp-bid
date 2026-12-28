// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The length family (PrimitiveLayer.md D6, D22): bitLen/digitLen over 128- and 256-bit
// magnitudes. Limb forms only (D23/D24): operands are ascending dword limbs; trailing
// scalars (the precomputed bitLen) last. digitLen is the two-step (bitLen * 1233) >> 12
// floor estimate plus one unsigned POW10 compare; bitLen composes from leading-zero
// counts. Lengths are always recomputed, never cached (D7). digitLen_int_32 is the
// scalar (32-bit-operand) member of the contract length family (D32, narrowing D22);
// helpers such as calcBitLenInt and calcDigitLen64 are platform-local decomposition per
// D6, not contract.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal static class CalcBitLenDigitLen
{
    // Bit length of a non-negative Int; calcBitLenInt(0) == 0.
    internal static int calcBitLenInt(int x)
    {
        verify("", x >= 0);
        return 32 - BitOperations.LeadingZeroCount((uint)x);
    }

    // Decimal digit length of a small non-negative scalar (qExp etc.): the same
    // (bitLen * 1233) >> 12 estimate plus one POW10 compare as the 128-bit form.
    internal static int digitLen_int_32(int x)
    {
        verify("", x >= 0);
        int bitLen = calcBitLenInt(x);
        ulong x64 = (ulong)x;
        return calcDigitLen64(bitLen, x64);
    }

    // Digit length of a 64-bit value given its bit length: the (bitLen * 1233) >>
    // 12 estimate plus one unsigned POW10 compare.
    internal static int calcDigitLen64(int bitLen, ulong x)
    {
        int loDigitCount = (bitLen * 1233) >> 12;
        int hiDigitCount = loDigitCount + 1;
        if (x < (ulong)PrimitiveTables.pow10_128_dw0(loDigitCount))
        {
            return loDigitCount;
        }
        return hiDigitCount;
    }

    internal static int bitLen_int_128(long xDw0, long xDw1)
    {
        if (xDw1 != 0)
        {
            return 128 - BitOperations.LeadingZeroCount((ulong)xDw1);
        }
        return 64 - BitOperations.LeadingZeroCount((ulong)xDw0);
    }

    internal static int digitLen_int_128(long xDw0, long xDw1)
    {
        return digitLen_int_128_withBitLen(xDw0, xDw1, bitLen_int_128(xDw0, xDw1));
    }

    internal static int digitLen_int_128_withBitLen(long xDw0, long xDw1, int bitLen)
    {
        int loDigitCount = (bitLen * 1233) >> 12;
        int hiDigitCount = loDigitCount + 1;
        if (cmp_int_128x128(xDw0, xDw1, PrimitiveTables.pow10_128_dw0(loDigitCount), PrimitiveTables.pow10_128_dw1(loDigitCount)) < 0)
        {
            return loDigitCount;
        }
        return hiDigitCount;
    }

    internal static int bitLen_int_256(long xDw0, long xDw1, long xDw2, long xDw3)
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

    internal static int digitLen_int_256(long xDw0, long xDw1, long xDw2, long xDw3)
    {
        if ((xDw2 | xDw3) != 0)
        {
            return digitLen_int_256_withBitLen(xDw0, xDw1, xDw2, xDw3, bitLen_int_256(xDw0, xDw1, xDw2, xDw3));
        }
        return digitLen_int_128_withBitLen(xDw0, xDw1, bitLen_int_128(xDw0, xDw1));
    }

    internal static int digitLen_int_256_withBitLen(long xDw0, long xDw1, long xDw2, long xDw3, int bitLen)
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

    internal static bool less(U256 x, U256 y)
    {
        int ch = cmp_int_128x128(x.dw2, x.dw3, y.dw2, y.dw3);
        if (ch != 0)
        {
            return ch < 0;
        }
        return cmp_int_128x128(x.dw0, x.dw1, y.dw0, y.dw1) < 0;
    }

}

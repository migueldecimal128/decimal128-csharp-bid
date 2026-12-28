// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// double bridges for the square-root seed (Core U256Sqrt). Both are decimal-agnostic
// bit math: render a 256-bit unsigned integer down to a double (floor of its top 53
// bits) so the hardware sqrt can produce a ~15-digit seed, then widen that seed back
// into a 128-bit unsigned integer.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class U256Double
{
    // `x * 2^n` built by constructing the power of two directly -- no libm
    // dependency. `n` must keep `n + 1023` inside the double exponent field
    // (0 < n + 1023 < 2047), which holds for every bit index of a U256.
    private static double scalb2(double x, int n)
    {
        return x * BitConverter.UInt64BitsToDouble((ulong)(n + 1023) << 52);
    }

    // Renders the top (at most) 53 bits of `x`, scaled by their bit position --
    // i.e. `x` floored to double precision. Used only to seed the Newton
    // iteration, so discarding the low bits is immaterial.
    internal static double u256ToFloorDouble(U256 x)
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

    // Widens a finite, non-negative double's integer value to a 128-bit
    // unsigned integer, truncating any fraction. The seed value -- `sqrt` of a
    // ~48-digit radicand -- is <= ~24 digits ~= 80 bits, so it always fits U128.
    internal static U128 u128FromDouble(double d)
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

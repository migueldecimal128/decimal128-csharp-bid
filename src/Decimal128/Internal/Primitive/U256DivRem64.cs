// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The simple-division unit (PrimitiveLayer.md D3, Section 4.4): the full 256/64
// quotient and 64-bit remainder, divisor nonzero. It calls only downward, so the whole
// ladder ships behind the single uniform entry point divRem_q256r64_256x64; the
// dispatcher specializes by divisor width (power-of-two, 16-bit, 32-bit, 33-64-bit),
// and everything below it is platform-local decomposition (PrimitiveLayer.md Section
// 3.4). In every port but Zig, the 33-64-bit case uses Moller-Granlund Algorithm 4
// (DIV2BY1): one single-word reciprocal build, then four reciprocal-multiply steps
// with <= 2 corrections each -- no per-limb hardware divide.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class U256DivRem64
{
    // Returns `(x / y0, x % y0)` -- the simple-division unit
    // (PrimitiveLayer.md D3, Section 4.4), full 256/64 quotient and 64-bit
    // remainder, divisor nonzero.
    internal static quot256Rem64 divRem_q256r64_256x64(long xDw0, long xDw1, long xDw2, long xDw3, long y0)
    {
        ulong d = (ulong)y0;
        U256 x = new U256(xDw0, xDw1, xDw2, xDw3);

        if (d <= 1)
        {
            if (d == 0)
            {
                impossible("division by zero");
            }
            return new quot256Rem64(x.dw0, x.dw1, x.dw2, x.dw3, 0); // d == 1
        }

        ulong dw0 = (ulong)x.dw0;
        if (x.bitLen() <= 64)
        {
            return new quot256Rem64((long)(dw0 / d), 0, 0, 0, (long)(dw0 % d));
        }

        // Power-of-two divisor: shift + mask.
        if ((d & (d - 1)) == 0)
        {
            int ntz = BitOperations.TrailingZeroCount(d); // >= 1 since d >= 2
            ulong mask = (1UL << ntz) - 1UL;
            ulong r = dw0 & mask;
            U256 s = U256.shr_256_256_typed(x, ntz);
            return new quot256Rem64(s.dw0, s.dw1, s.dw2, s.dw3, (long)r);
        }

        // Specialize by divisor width.
        if ((d >> 32) == 0)
        {
            if ((d >> 16) == 0)
            {
                return divRem16(x, d);
            }
            return divRem32(x, d);
        }
        // 33–64-bit divisor.
        return divRem256by64(x.dw0, x.dw1, x.dw2, x.dw3, y0);
    }

    // Moller-Granlund Algorithm 4 division: U256 / ulong, base 2^64, for the
    // 33-64-bit-divisor strategy of `divRem_q256r64_256x64`. One reciprocal build
    // (`vReciprocal_64_64_mg`) + four DIV2BY1 steps replace the four serial
    // hardware divides -- no per-limb hardware divide, no Knuth machinery.
    // Module-internal (not Core-facing), so Core reaches 256/64 only through the
    // canonical dispatcher. Precondition: 33-64-bit divisor (`y >> 32 != 0`), so
    // the normalization shift <= 31 and the top normalized limb `u4 < dn`.
    internal static quot256Rem64 divRem256by64(long xDw0, long xDw1, long xDw2, long xDw3, long y)
    {
        ulong x0 = (ulong)xDw0;
        ulong x1 = (ulong)xDw1;
        ulong x2 = (ulong)xDw2;
        ulong x3 = (ulong)xDw3;
        ulong d0 = (ulong)y;
        verify("", (d0 >> 32) != 0);

        int shift = BitOperations.LeadingZeroCount(d0); // 0..31
        ulong dn = d0;
        if (shift != 0)
        {
            dn = d0 << shift;
        }
        long v = ReciprocalDivMg.vReciprocal_64_64_mg((long)dn);

        ulong u0, u1, u2, u3, u4;
        if (shift == 0)
        {
            u0 = x0; u1 = x1; u2 = x2; u3 = x3; u4 = 0;
        }
        else
        {
            int rs = 64 - shift;
            u0 = x0 << shift;
            u1 = (x1 << shift) | (x0 >> rs);
            u2 = (x2 << shift) | (x1 >> rs);
            u3 = (x3 << shift) | (x2 >> rs);
            u4 = x3 >> rs;
        }

        ulong r = u4;
        var s3 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg((long)r, (long)u3, (long)dn, v);
        ulong q3 = (ulong)s3.quotDw0;
        r = (ulong)s3.remDw0;

        var s2 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg((long)r, (long)u2, (long)dn, v);
        ulong q2 = (ulong)s2.quotDw0;
        r = (ulong)s2.remDw0;

        var s1 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg((long)r, (long)u1, (long)dn, v);
        ulong q1 = (ulong)s1.quotDw0;
        r = (ulong)s1.remDw0;

        var s0 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg((long)r, (long)u0, (long)dn, v);
        ulong q0 = (ulong)s0.quotDw0;
        r = (ulong)s0.remDw0;

        ulong remainder = r;
        if (shift != 0)
        {
            remainder = r >> shift;
        }
        return new quot256Rem64((long)q0, (long)q1, (long)q2, (long)q3, (long)remainder);
    }

    private static quot256Rem64 divRem32(U256 x, ulong y0)
    {
        if ((y0 >> 16) == 0)
        {
            return divRem16(x, y0);
        }
        verify("", (y0 >> 32) == 0);
        int bitLen = x.bitLen();
        if (bitLen <= 64)
        {
            return divMod64x32((ulong)x.dw0, y0);
        }
        if (bitLen <= 128)
        {
            return divMod128x32((ulong)x.dw1, (ulong)x.dw0, y0);
        }
        if (bitLen <= 192)
        {
            return divMod192x32((ulong)x.dw2, (ulong)x.dw1, (ulong)x.dw0, y0);
        }
        return divMod256x32((ulong)x.dw3, (ulong)x.dw2, (ulong)x.dw1, (ulong)x.dw0, y0);
    }

    private static quot256Rem64 divRem16(U256 x, ulong y0)
    {
        demand("", y0 > 1 && (y0 >> 16) == 0);
        int bitLen = x.bitLen();
        if (bitLen <= 64)
        {
            return divMod64x32((ulong)x.dw0, y0); // intentionally x32
        }
        if (bitLen <= 128)
        {
            return divMod128x16((ulong)x.dw1, (ulong)x.dw0, y0);
        }
        if (bitLen <= 192)
        {
            return divMod192x16((ulong)x.dw2, (ulong)x.dw1, (ulong)x.dw0, y0);
        }
        return divMod256x16((ulong)x.dw3, (ulong)x.dw2, (ulong)x.dw1, (ulong)x.dw0, y0);
    }

    // --- x32 kernels (32-bit chunking) ---

    private static quot256Rem64 divMod64x32(ulong x0, ulong y0)
    {
        verify("", (y0 >> 32) == 0);
        ulong q0 = x0 / y0;
        ulong r = x0 - q0 * y0;
        return new quot256Rem64((long)q0, 0, 0, 0, (long)r);
    }

    private static quot256Rem64 divMod128x32(ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 32) == 0);
        ulong q1 = x1 / y0;
        ulong rem = x1 - q1 * y0;
        ulong d1 = (rem << 32) | (x0 >> 32);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 32) | (x0 & (ulong)mask32L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q0 = (w1 << 32) | w0;
        return new quot256Rem64((long)q0, (long)q1, 0, 0, (long)rem);
    }

    private static quot256Rem64 divMod192x32(ulong x2, ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 32) == 0);
        ulong q2 = x2 / y0;
        ulong rem = x2 - q2 * y0;
        ulong d3 = (rem << 32) | (x1 >> 32);
        ulong w3 = d3 / y0;
        rem = d3 - w3 * y0;
        ulong d2 = (rem << 32) | (x1 & (ulong)mask32L);
        ulong w2 = d2 / y0;
        rem = d2 - w2 * y0;
        ulong d1 = (rem << 32) | (x0 >> 32);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 32) | (x0 & (ulong)mask32L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q1 = (w3 << 32) | w2;
        ulong q0 = (w1 << 32) | w0;
        return new quot256Rem64((long)q0, (long)q1, (long)q2, 0, (long)rem);
    }

    private static quot256Rem64 divMod256x32(ulong x3, ulong x2, ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 32) == 0);
        ulong q3 = x3 / y0;
        ulong rem = x3 - q3 * y0;
        ulong d5 = (rem << 32) | (x2 >> 32);
        ulong w5 = d5 / y0;
        rem = d5 - w5 * y0;
        ulong d4 = (rem << 32) | (x2 & (ulong)mask32L);
        ulong w4 = d4 / y0;
        rem = d4 - w4 * y0;
        ulong d3 = (rem << 32) | (x1 >> 32);
        ulong w3 = d3 / y0;
        rem = d3 - w3 * y0;
        ulong d2 = (rem << 32) | (x1 & (ulong)mask32L);
        ulong w2 = d2 / y0;
        rem = d2 - w2 * y0;
        ulong d1 = (rem << 32) | (x0 >> 32);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 32) | (x0 & (ulong)mask32L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q2 = (w5 << 32) | w4;
        ulong q1 = (w3 << 32) | w2;
        ulong q0 = (w1 << 32) | w0;
        return new quot256Rem64((long)q0, (long)q1, (long)q2, (long)q3, (long)rem);
    }

    // --- x16 kernels (48-bit chunking) ---

    private static quot256Rem64 divMod128x16(ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 16) == 0);
        ulong q1 = x1 / y0;
        ulong rem = x1 - q1 * y0;
        ulong d1 = (rem << 32) | (x0 >> 32);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 32) | (x0 & (ulong)mask32L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q0 = (w1 << 32) | w0;
        return new quot256Rem64((long)q0, (long)q1, 0, 0, (long)rem);
    }

    private static quot256Rem64 divMod192x16(ulong x2, ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 16) == 0);
        ulong q2 = x2 / y0;
        ulong rem = x2 - q2 * y0;
        ulong d2 = (rem << 48) | (x1 >> 16);
        ulong w2 = d2 / y0;
        rem = d2 - w2 * y0;
        ulong d1 = (rem << 48) | ((x1 & (ulong)mask16L) << 32) | (x0 >> 32);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 32) | (x0 & (ulong)mask32L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q1 = (w2 << 16) | (w1 >> 32);
        ulong q0 = (w1 << 32) | w0;
        return new quot256Rem64((long)q0, (long)q1, (long)q2, 0, (long)rem);
    }

    private static quot256Rem64 divMod256x16(ulong x3, ulong x2, ulong x1, ulong x0, ulong y0)
    {
        verify("", (y0 >> 16) == 0);
        ulong q3 = x3 / y0;
        ulong rem = x3 - q3 * y0;
        ulong d3 = (rem << 48) | (x2 >> 16);
        ulong w3 = d3 / y0;
        rem = d3 - w3 * y0;
        ulong d2 = (rem << 48) | ((x2 & (ulong)mask16L) << 32) | (x1 >> 32);
        ulong w2 = d2 / y0;
        rem = d2 - w2 * y0;
        ulong d1 = (rem << 48) | ((x1 & (ulong)mask32L) << 16) | (x0 >> 48);
        ulong w1 = d1 / y0;
        rem = d1 - w1 * y0;
        ulong d0 = (rem << 48) | (x0 & (ulong)mask48L);
        ulong w0 = d0 / y0;
        rem = d0 - w0 * y0;
        ulong q2 = (w3 << 16) | (w2 >> 32);
        ulong q1 = (w2 << 32) | (w1 >> 16);
        ulong q0 = (w1 << 48) | w0;
        return new quot256Rem64((long)q0, (long)q1, (long)q2, (long)q3, (long)rem);
    }
}

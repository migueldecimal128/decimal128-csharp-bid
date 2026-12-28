// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The 128-bit divRem family (PrimitiveLayer.md Section 4.2, D15).
//
// In C#: native UInt128 division and remainder.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class U128DivRem
{
    // Returns `(x / y, x % y)` for a 64-bit divisor; `y` nonzero.
    internal static quot128Rem64 divRem_q128r64_128x64(long xDw0, long xDw1, long y)
    {
        // Hardware divides where they suffice: one for a one-word dividend, three for a
        // divisor below 2^32. UInt128.DivRem, a software routine, takes the rest.
        Verify.demand("division by zero", y != 0);
        ulong d = (ulong)y;
        ulong x0 = (ulong)xDw0, x1 = (ulong)xDw1;
        if (x1 == 0)
        {
            ulong q0 = x0 / d;
            return new quot128Rem64((long)q0, 0, (long)(x0 - q0 * d));
        }
        if ((d >> 32) == 0)
        {
            // A divisor below 2^32: three hardware divides, the high word and then the
            // low word's 32-bit halves (each remainder is below d, so every partial
            // dividend fits 64 bits). UInt128.DivRem is a software routine.
            ulong q1 = x1 / d;
            ulong n = ((x1 - q1 * d) << 32) | (x0 >> 32);
            ulong w1 = n / d;
            n = ((n - w1 * d) << 32) | (x0 & 0xFFFF_FFFFUL);
            ulong w0 = n / d;
            return new quot128Rem64((long)((w1 << 32) | w0), (long)q1, (long)(n - w0 * d));
        }
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        (UInt128 q, UInt128 r) = UInt128.DivRem(x, (UInt128)d);
        return new quot128Rem64((long)(ulong)q, (long)(ulong)(q >> 64), (long)(ulong)r);
    }

    // Returns `(x / y, x % y)` for a 192-bit dividend `(xDw2:xDw1:xDw0)` and a 64-bit
    // divisor, when the quotient fits 128 bits (PrimitiveLayer.md D54). Precondition:
    // `xDw2 <u y`, which is exactly that bound and also excludes `y == 0`. Two quotient
    // words, high first: one M&G reciprocal build + two DIV2BY1 steps.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static quot128Rem64 divRem_q128r64_192x64(long xDw0, long xDw1, long xDw2, long y)
    {
        // y < 2^32 takes four native 64-bit divides on 32-bit chunks instead (M&G alone
        // regressed P-gen there: the reciprocal build is a software UInt128 divide; two
        // chained UInt128.DivRem measured slower still).
        Verify.verify("quotient exceeds 128 bits", (ulong)xDw2 < (ulong)y);
        ulong d = (ulong)y;
        ulong x0 = (ulong)xDw0, x1 = (ulong)xDw1, x2 = (ulong)xDw2;
        // r < y < 2^32 at every step, so each n fits 64 bits and each chunk
        // quotient fits 32 bits.
        if ((d >> 32) == 0)
        {
            ulong n = (x2 << 32) | (x1 >> 32);
            ulong w3 = n / d;
            n = ((n - w3 * d) << 32) | (x1 & 0xFFFF_FFFFUL);
            ulong w2 = n / d;
            n = ((n - w2 * d) << 32) | (x0 >> 32);
            ulong w1 = n / d;
            n = ((n - w1 * d) << 32) | (x0 & 0xFFFF_FFFFUL);
            ulong w0 = n / d;
            return new quot128Rem64((long)((w1 << 32) | w0), (long)((w3 << 32) | w2), (long)(n - w0 * d));
        }
        int shift = System.Numerics.BitOperations.LeadingZeroCount(d);
        ulong dn = d << shift;
        long v = ReciprocalDivMg.vReciprocal_64_64_mg((long)dn);
        ulong u2 = x2, u1 = x1, u0 = x0;
        if (shift != 0)
        {
            u2 = (x2 << shift) | (x1 >> (64 - shift));
            u1 = (x1 << shift) | (x0 >> (64 - shift));
            u0 = x0 << shift;
        }
        quot64Rem64 s1 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg((long)u2, (long)u1, (long)dn, v);
        quot64Rem64 s0 = ReciprocalDivMg.divRem_q64r64_128x64x64_v_mg(s1.remDw0, (long)u0, (long)dn, v);
        return new quot128Rem64(s0.quotDw0, s1.quotDw0, (long)((ulong)s0.remDw0 >> shift));
    }

    // Returns `(x / y, x % y)`; `y` nonzero (D15).
    internal static quot128Rem128 divRem_q128r128_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        Verify.demand("division by zero", y != 0);
        (UInt128 q, UInt128 r) = UInt128.DivRem(x, y);
        return new quot128Rem128((long)(ulong)q, (long)(ulong)(q >> 64), (long)(ulong)r, (long)(ulong)(r >> 64));
    }
}

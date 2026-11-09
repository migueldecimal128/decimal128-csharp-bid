// Core 256÷128 division with residue (the divide hot path). Delegates to the
// primitive 256÷64 / 128÷128 kernels where the operands fit, and to the
// Möller–Granlund reciprocal divide for the wide case (x > 2^128, y > 2^64).
// Two MG wrappers: a branch-light 2-step form for the ≤128-bit quotient the D128
// divide contract guarantees, and a schoolbook loop for the full U256 quotient
// (sqrt / D38). 128-bit rem intermediates are synthesized from (remHi, remLo).

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.U256DivRem64;
using static Decimal128.Internal.ReciprocalDivMg;
using static Decimal128.Internal.ResidueCore;

namespace Decimal128.Internal;

internal static class U256Div
{
    private static U128 shlU128(U128 x, int n)
    {
        return shl_128_128(x.dw0, x.dw1, n);
    }

    private static U128 shrU128(U128 x, int n)
    {
        return shr_128_128(x.dw0, x.dw1, n);
    }

    public static quot256Rem128 u256DivRem128(U256 x, U128 y)
    {
        if (y.dw1 == 0) // y < 2^64
        {
            quot256Rem64 qr = divRem_q256r64_256x64(x.dw0, x.dw1, x.dw2, x.dw3, y.dw0);
            return new quot256Rem128(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3, qr.remDw0, 0);
        }
        if (isZero_bool_128(x.dw2, x.dw3)) // x < 2^128
        {
            if (cmp_int_128x128(x.dw0, x.dw1, y.dw0, y.dw1) < 0)
            {
                return new quot256Rem128(0, 0, 0, 0, x.dw0, x.dw1);
            }
            quot128Rem128 qr = divRem_q128r128_128x128(x.dw0, x.dw1, y.dw0, y.dw1);
            return new quot256Rem128(qr.quotDw0, qr.quotDw1, 0, 0, qr.remDw0, qr.remDw1);
        }
        return div_256_128_q256r128_mg(x, y);
    }

    public static quot128Rem128 u256DivRem_128(U256 x, U128 y)
    {
        // The D128 divide path (quotient <= 128 bits by contract) routes a one-word
        // divisor through the 192/64 primitive (D54) and its class-N case
        // (x > 2^128, y > 2^64) through the branch-light 2-step M&G divide;
        // sqrt/D38 reach the wide-quotient loop via u256DivRem128 directly.
        if (y.dw1 == 0)
        {
            // The 128-bit quotient bound means x.dw3 == 0 and x.dw2 <u y, so two
            // chained 128/64 steps suffice.
            verify("quotient exceeds 128 bits", x.dw3 == 0 && (ulong)x.dw2 < (ulong)y.dw0);
            quot128Rem64 q = divRem_q128r64_192x64(x.dw0, x.dw1, x.dw2, y.dw0);
            return new quot128Rem128(q.quotDw0, q.quotDw1, q.remDw0, 0);
        }
        if (x.dw2 != 0 || x.dw3 != 0)
        {
            return div_256_128_q128r128_mg(x, y);
        }
        quot256Rem128 qr = u256DivRem128(x, y);
        verify("", (qr.quotDw2 | qr.quotDw3) == 0);
        return new quot128Rem128(qr.quotDw0, qr.quotDw1, qr.remDw0, qr.remDw1);
    }

    public static quot128Residue u256DivResidue_128(U256 x, U128 y)
    {
        quot128Rem128 qr = u256DivRem_128(x, y);
        Residue res = residueFromRemainderDivisor_128(qr.remDw0, qr.remDw1, y.dw0, y.dw1);
        return new quot128Residue(qr.quotDw0, qr.quotDw1, res);
    }

    // div_256_128_q128r128_mg: x > 2^128, y > 2^64, quotient <= 2^128. One reciprocal
    // build + two DIV3BY2 steps.
    public static quot128Rem128 div_256_128_q128r128_mg(U256 x, U128 y)
    {
        verify("", y.dw1 != 0);
        int shift = BitOperations.LeadingZeroCount((ulong)y.dw1); // 0..63
        U128 d = y;
        if (shift != 0)
        {
            d = shlU128(y, shift);
        }
        long d1 = d.dw1;
        long d0 = d.dw0;
        long v = vReciprocal_64_128_mg(d1, d0);

        var (u0, u1, u2, u3, u4) = normalizeDividend(x, shift);
        verify("quotient exceeds 128 bits", u4 == 0);

        ulong remHi = u3;
        ulong remLo = u2; // top 128 bits; < d (qh == 0)

        quot64Rem128 s1 = divRem_q64r128_192x128x64_v_mg((long)remHi, (long)remLo, (long)u1, d1, d0, v);
        ulong qHi = (ulong)s1.quotDw0;
        remHi = (ulong)s1.remDw1;
        remLo = (ulong)s1.remDw0;

        quot64Rem128 s2 = divRem_q64r128_192x128x64_v_mg((long)remHi, (long)remLo, (long)u0, d1, d0, v);
        ulong qLo = (ulong)s2.quotDw0;
        remHi = (ulong)s2.remDw1;
        remLo = (ulong)s2.remDw0;

        var (denormLo, denormHi) = denormalizeRemainder(remLo, remHi, shift);
        return new quot128Rem128((long)qLo, (long)qHi, (long)denormLo, (long)denormHi);
    }

    // div_256_128_q256r128_mg: x > 2^128, y > 2^64, full quotient (sqrt / D38).
    public static quot256Rem128 div_256_128_q256r128_mg(U256 x, U128 y)
    {
        verify("", y.dw1 != 0);
        int shift = BitOperations.LeadingZeroCount((ulong)y.dw1);
        U128 d = y;
        if (shift != 0)
        {
            d = shlU128(y, shift);
        }
        long d1 = d.dw1;
        long d0 = d.dw0;
        long v = vReciprocal_64_128_mg(d1, d0);

        var (u0, u1, u2, u3, u4) = normalizeDividend(x, shift);

        ulong remHi = u4;
        ulong remLo = u3;
        ulong qh = 0;
        if (cmp_int_128x128((long)remLo, (long)remHi, d0, d1) >= 0)
        {
            U128 dd = sub_128_128x128((long)remLo, (long)remHi, d0, d1);
            remLo = (ulong)dd.dw0;
            remHi = (ulong)dd.dw1;
            qh = 1;
        }

        quot64Rem128 s2 = divRem_q64r128_192x128x64_v_mg((long)remHi, (long)remLo, (long)u2, d1, d0, v);
        ulong q2 = (ulong)s2.quotDw0;
        remHi = (ulong)s2.remDw1;
        remLo = (ulong)s2.remDw0;

        quot64Rem128 s1 = divRem_q64r128_192x128x64_v_mg((long)remHi, (long)remLo, (long)u1, d1, d0, v);
        ulong q1 = (ulong)s1.quotDw0;
        remHi = (ulong)s1.remDw1;
        remLo = (ulong)s1.remDw0;

        quot64Rem128 s0 = divRem_q64r128_192x128x64_v_mg((long)remHi, (long)remLo, (long)u0, d1, d0, v);
        ulong q0 = (ulong)s0.quotDw0;
        remHi = (ulong)s0.remDw1;
        remLo = (ulong)s0.remDw0;

        var (denormLo, denormHi) = denormalizeRemainder(remLo, remHi, shift);
        return new quot256Rem128((long)q0, (long)q1, (long)q2, (long)qh, (long)denormLo, (long)denormHi);
    }

    // normalizeDividend shifts x left by shift (0..63) into 5 limbs u0..u4.
    private static (ulong u0, ulong u1, ulong u2, ulong u3, ulong u4) normalizeDividend(U256 x, int shift)
    {
        ulong x0 = (ulong)x.dw0;
        ulong x1 = (ulong)x.dw1;
        ulong x2 = (ulong)x.dw2;
        ulong x3 = (ulong)x.dw3;
        if (shift == 0)
        {
            return (x0, x1, x2, x3, 0);
        }
        int rs = 64 - shift;
        ulong u0 = x0 << shift;
        ulong u1 = (x1 << shift) | (x0 >> rs);
        ulong u2 = (x2 << shift) | (x1 >> rs);
        ulong u3 = (x3 << shift) | (x2 >> rs);
        ulong u4 = x3 >> rs;
        return (u0, u1, u2, u3, u4);
    }

    // denormalizeRemainder undoes the normalization shift on the final remainder.
    private static (ulong, ulong) denormalizeRemainder(ulong remLo, ulong remHi, int shift)
    {
        if (shift == 0)
        {
            return (remLo, remHi);
        }
        U128 r = shrU128(U128.fromLoHi_128_64x64((long)remLo, (long)remHi), shift);
        return ((ulong)r.dw0, (ulong)r.dw1);
    }
}

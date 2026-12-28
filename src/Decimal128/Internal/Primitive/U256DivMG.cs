// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Moller & Granlund reciprocal-divide wrappers (core), replacing Knuth Algorithm D for
// the x > 2^128, y > 2^64 case: instead of one hardware divide per quotient limb, build
// a reciprocal once and issue DIV3BY2 steps (Alg. 5, in the Primitive layer). Two
// wrappers, deliberately distinct:
//   - the divide hot path needs only a <= 128-bit quotient (D128 contract) -> the
//     branch-light 2-step div_256_128_q128r128_mg;
//   - sqrt consumes the full U256 quotient -> the div_256_128_q256r128_mg schoolbook
//     loop.
// Do NOT collapse the hot path into the loop.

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
using static Decimal128.Internal.ResidueClassify;
using static Decimal128.Internal.U256Div;

namespace Decimal128.Internal;

internal static class U256DivMG
{
    // M&G 256/128 division for the D128 divide: x > 2^128, y > 2^64,
    // quotient <= 2^128 (divide contract). One reciprocal build + two DIV3BY2 steps.
    internal static quot128Rem128 div_256_128_q128r128_mg(U256 x, U128 y)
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

        // Normalize the dividend into limbs u0..u4.
        ulong x0 = (ulong)x.dw0;
        ulong x1 = (ulong)x.dw1;
        ulong x2 = (ulong)x.dw2;
        ulong x3 = (ulong)x.dw3;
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

        ulong remainderLo, remainderHi;
        if (shift == 0)
        {
            remainderLo = remLo; remainderHi = remHi;
        }
        else
        {
            remainderLo = (remLo >> shift) | (remHi << (64 - shift));
            remainderHi = remHi >> shift;
        }
        return new quot128Rem128((long)qLo, (long)qHi, (long)remainderLo, (long)remainderHi);
    }

    // Full-quotient M&G 256/128 division: x > 2^128, y > 2^64, quotient up to
    // ~192 bits. The sqrt / D38 callers consume the whole U256 quotient (unlike the
    // divide path's <=128-bit `div_256_128_q128r128_mg`). Schoolbook over the 5-limb
    // dividend / 2-limb divisor: the top two limbs give the 2^192 digit
    // (qh in {0,1}, normalized-divisor property), then one DIV3BY2 per lower limb.
    internal static quot256Rem128 div_256_128_q256r128_mg(U256 x, U128 y)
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

        // Normalize the dividend into limbs u0..u4.
        ulong x0 = (ulong)x.dw0;
        ulong x1 = (ulong)x.dw1;
        ulong x2 = (ulong)x.dw2;
        ulong x3 = (ulong)x.dw3;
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

        ulong remainderLo, remainderHi;
        if (shift == 0)
        {
            remainderLo = remLo; remainderHi = remHi;
        }
        else
        {
            remainderLo = (remLo >> shift) | (remHi << (64 - shift));
            remainderHi = remHi >> shift;
        }
        return new quot256Rem128((long)q0, (long)q1, (long)q2, (long)qh, (long)remainderLo, (long)remainderHi);
    }
}

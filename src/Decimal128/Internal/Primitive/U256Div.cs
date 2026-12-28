// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// 256-bit division dispatch: fast paths for narrow divisors and narrow dividends,
// otherwise Moller-Granlund reciprocal division (U256DivMG). The divider behind the
// D128 divide (u256DivResidue_128) and the sqrt wide-quotient consumer.
//
// In C#: two MG wrappers -- a branch-light 2-step form for the <= 128-bit quotient the
// D128 divide contract guarantees, and a schoolbook loop for the full U256 quotient
// (sqrt); the 128-bit remainder intermediates are synthesized from (remHi, remLo).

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
using static Decimal128.Internal.U256DivMG;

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

    // Returns `(x / y, x % y)`.
    internal static quot256Rem128 u256DivRem128(U256 x, U128 y)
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

    internal static quot128Rem128 u256DivRem_128(U256 x, U128 y)
    {
        // The D128 divide path (quotient <= 128 bits by contract) routes a one-word
        // divisor through the 192/64 primitive (D54) and its class-N case
        // (x > 2^128, y > 2^64) through the branch-light 2-step M&G divide;
        // sqrt reaches the wide-quotient loop via u256DivRem128 directly.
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

    // x / y with the residue of the discarded remainder (128-bit divisor; the
    // quotient fits in 128 bits). The divider behind D128 divide.
    internal static quot128Residue u256DivResidue_128(U256 x, U128 y)
    {
        quot128Rem128 qr = u256DivRem_128(x, y);
        Residue res = residueFromRemainderDivisor_128(qr.remDw0, qr.remDw1, y.dw0, y.dw1);
        return new quot128Residue(qr.quotDw0, qr.quotDw1, res);
    }

}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Trailing-zero decimal-digit stripping (D18, relocated by D20): strips up to
// maxToStrip trailing zero digits from a nonzero c. Bulk removal goes through the
// exact-remainder Barrett pow10 unit in chunks of BARRETT_POW10_MAX; a nonzero
// remainder ends the bulk phase and the dword tail helper finishes the job. The
// trailing-zero count is platform-local (D21).

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.DivPow10Barrett;
using static Decimal128.Internal.MulPow10;

namespace Decimal128.Internal;

internal static class U128Strip
{
    // Strips up to `maxToStrip` trailing zero decimal digits from `c`
    // (D18 shape). Bulk removal goes through the
    // exact-remainder Barrett pow10 unit in chunks of BARRETT_POW10_MAX;
    // a nonzero remainder ends the bulk phase and the dword tail helper
    // finishes the job.
    internal static stripped128StripCount strip_s128sc_128(long cDw0, long cDw1, int maxToStrip)
    {
        verify("", (cDw0 | cDw1) != 0);
        U128 stripped = U128Arith.fromLoHi_128_64x64(cDw0, cDw1);
        int remaining = maxToStrip;
        int stripCount128 = 0;
        while (true)
        {
            int ntzBits = BitOperations.TrailingZeroCount((ulong)stripped.dw0);
            if (ntzBits == 0 || remaining == 0)
            {
                return new stripped128StripCount(stripped.dw0, stripped.dw1, stripCount128);
            }
            int chunk = Math.Min(ntzBits, Math.Min(remaining, barrettPow10Max));
            quot128Rem64 qr = divPow10_q128r64_128_barrett(stripped.dw0, stripped.dw1, chunk);
            U128 q = U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
            ulong rem = (ulong)qr.remDw0;
            if (rem != 0)
            {
                var (stripped64, stripCount64) = u64StripTrailingZeroDigits(rem, remaining);
                U128 scaled = mulPow10_128_128(q.dw0, q.dw1, chunk - stripCount64);
                U128 strippedFinal = add_128_128x128(scaled.dw0, scaled.dw1, (long)stripped64, 0);
                return new stripped128StripCount(strippedFinal.dw0, strippedFinal.dw1, stripCount128 + stripCount64);
            }
            stripped = q;
            stripCount128 += chunk;
            remaining -= chunk;
        }
    }

    // Strips up to maxToStrip trailing zero digits from a single dword (< 10^14),
    // descending by powers of two; returns the stripped value and the count.
    internal static (ulong, int) u64StripTrailingZeroDigits(ulong dw, int maxToStrip)
    {
        verify("", dw != 0);
        verify("", dw < (ulong)PrimitiveTables.pow10_128_dw0(14));
        ulong t = dw;
        int ntzBits = BitOperations.TrailingZeroCount(dw);
        int limit = maxToStrip;
        int ntzd = 0;

        if (ntzBits >= 8 && limit >= 8 && t >= 100000000UL && t % 100000000UL == 0)
        {
            t /= 100000000UL;
            ntzBits = BitOperations.TrailingZeroCount(t);
            limit -= 8;
            ntzd += 8;
        }
        if (ntzBits >= 4 && limit >= 4 && t >= 10000UL && t % 10000UL == 0)
        {
            t /= 10000UL;
            ntzBits = BitOperations.TrailingZeroCount(t);
            limit -= 4;
            ntzd += 4;
        }
        if (ntzBits >= 2 && limit >= 2 && t >= 100UL && t % 100UL == 0)
        {
            t /= 100UL;
            ntzBits = BitOperations.TrailingZeroCount(t);
            limit -= 2;
            ntzd += 2;
        }
        if (ntzBits >= 1 && limit >= 1 && t >= 10UL && t % 10UL == 0)
        {
            t /= 10UL;
            ntzd += 1;
        }
        return (t, ntzd);
    }
}

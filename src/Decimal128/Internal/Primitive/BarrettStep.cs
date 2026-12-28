// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Single Barrett-reduction step for a 64-bit dividend chunk (D10).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class BarrettStep
{
    // Single Barrett-reduction step for a 64-bit dividend chunk (D10).
    //
    // Given dividend `dw`, denominator `denom`, and precomputed reciprocal
    // `mu = floor(2^64 / denom)`, returns `(q, r)` with `dw = q * denom + r`
    // and `0 <= r < denom`.
    //
    // `qHat = (dw * mu) >> 64` is never above the true quotient and at most 1
    // below it, so a single conditional subtract corrects `q` and `r` exactly.
    // Requires `dw < 2^64` and a `mu`/`denom` pair satisfying the contract
    // above (e.g. a tabulated `5^k` denominator); a wider dividend could need
    // more than one correction.
    internal static quot64Rem64 divRem_q64r64_64x64x64_mu_barrettStep(long dw, long denom, long mu)
    {
        ulong qHat = (ulong)Tier0.umulHi_64_64x64(dw, mu);
        ulong d = (ulong)denom;
        ulong rHat = (ulong)dw - qHat * d;
        ulong rMinusDenom = rHat - d;
        if (rHat < d)
        {
            return new quot64Rem64((long)qHat, (long)rHat);
        }
        return new quot64Rem64((long)(qHat + 1), (long)rMinusDenom);
    }
}

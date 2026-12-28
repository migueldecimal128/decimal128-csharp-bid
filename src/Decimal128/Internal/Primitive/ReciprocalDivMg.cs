// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Moller & Granlund 2011 ("Improved division by invariant integers") reciprocal
// division primitives (tier-1, like barrettStep). Each division STEP estimates a
// quotient word by multiplying the numerator by a precomputed reciprocal v, then
// applies <= 2 compare-subtract corrections -- no hardware divide in the step. One
// 128/64 divide remains in the reciprocal build (vReciprocal_*); a table+Newton build
// would remove even that (MgDivideProductionMigrationWorkOrder.md Section 9).
// Algorithm numbering (M&G): Alg. 3 = single-word reciprocal; Alg. 4 = DIV2BY1 (2-word
// / 1-word); Alg. 5 = DIV3BY2 (3-word / 2-word). GMP symbols: invert_limb, invert_pi1,
// udiv_qrnnd_preinv, udiv_qr_3by2.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class ReciprocalDivMg
{
    // Single-word reciprocal `v` of a normalized 1-word divisor `d` (top bit set):
    // `v = floor((2^128 - 1) / d) - 2^64`. The value DIV2BY1 (Alg. 4) consumes.
    // One 128/64 divide. Precondition: `d` normalized (`d >= 2^63`).
    internal static long vReciprocal_64_64_mg(long d)
    {
        ulong dd = (ulong)d;
        ulong x = (0UL - dd) - 1UL;
        
        // bits.Div64(x, ^uint64(0), dd)
        UInt128 num = ((UInt128)x << 64) | ~0UL;
        ulong qLo = (ulong)(num / dd);
        
        return (long)qLo;
    }

    // Single-word reciprocal `v` of the normalized 2-word divisor `(d1:d0)` (d1's
    // top bit set): extends the Alg. 3 single-word reciprocal of `d1` to the
    // two-word divisor. Returns the value DIV3BY2 (Alg. 5) consumes. One 128/64
    // divide. Precondition: `d1 >= 2^63`.
    internal static long vReciprocal_64_128_mg(long d1, long d0)
    {
        ulong D1 = (ulong)d1;
        ulong D0 = (ulong)d0;
        ulong v = (ulong)vReciprocal_64_64_mg((long)D1);
        ulong p = D1 * v + D0;
        if (p < D0)
        {
            v = v - 1;
            if (p >= D1)
            {
                v = v - 1;
                p = p - D1;
            }
            p = p - D1;
        }
        // t1, t0 := bits.Mul64(D0, v)
        ulong t1 = Math.BigMul(D0, v, out ulong t0);
        p = p + t1;
        if (p < t1)
        {
            v = v - 1;
            if ((p >= D1) && ((p > D1) || (t0 >= D0)))
            {
                v = v - 1;
            }
        }
        return (long)v;
    }

    // Divide the 2-word numerator `(u1:u0)` by the normalized 1-word divisor `d`
    // (top bit set) using the precomputed reciprocal `v`. Requires `u1 < d`.
    // Returns the 64-bit quotient and the `< d` remainder. No hardware divide.
    internal static quot64Rem64 divRem_q64r64_128x64x64_v_mg(long u1, long u0, long d, long v)
    {
        ulong U1 = (ulong)u1;
        ulong U0 = (ulong)u0;
        ulong D = (ulong)d;
        ulong V = (ulong)v;

        // (q : q0) = v*u1 + (u1 : u0); then q += 1.
        ulong pHi = Math.BigMul(U1, V, out ulong pLo);
        // qLo, c := bits.Add64(pLo, U0, 0)
        ulong qLo = pLo + U0;
        ulong c = (qLo < pLo) ? 1UL : 0UL;
        
        ulong qHi = pHi + U1 + c;
        ulong q = qHi;
        ulong q0 = qLo;
        q = q + 1;
        ulong r = U0 - q * D;

        if (r > q0)
        {
            q = q - 1;
            r = r + D;
        }
        if (r >= D)
        {
            q = q + 1;
            r = r - D;
        }
        return new quot64Rem64((long)q, (long)r);
    }

    // Divide the 3-word numerator `(n2:n1:n0)` by the normalized 2-word divisor
    // `(d1:d0)` using the precomputed reciprocal `v`. Requires `(n2:n1) < (d1:d0)`.
    // Returns the 64-bit quotient and the `< d` 128-bit remainder. No hardware divide.
    internal static quot64Rem128 divRem_q64r128_192x128x64_v_mg(long n2, long n1, long n0, long d1, long d0, long v)
    {
        ulong N2 = (ulong)n2;
        ulong N1 = (ulong)n1;
        ulong N0 = (ulong)n0;
        ulong D1 = (ulong)d1;
        ulong D0 = (ulong)d0;
        ulong V = (ulong)v;

        // (q : q0) = n2*v + (n2 : n1)
        ulong pHi = Math.BigMul(N2, V, out ulong pLo);
        // qLo, c := bits.Add64(pLo, N1, 0)
        ulong qLo = pLo + N1;
        ulong c = (qLo < pLo) ? 1UL : 0UL;
        ulong qHi = pHi + N2 + c;
        ulong q = qHi;
        ulong q0 = qLo;

        // rem = (n1 : n0) - q*d - d
        ulong pdHi = Math.BigMul(q, D0, out ulong pdLo);
        pdHi = pdHi + q * D1;
        
        // remLo, b := bits.Sub64(N0, pdLo, 0)
        ulong remLo = N0 - pdLo;
        ulong b = (N0 < pdLo) ? 1UL : 0UL;
        // remHi, _ := bits.Sub64(N1, pdHi, b)
        ulong remHi = N1 - pdHi - b;
        ulong borrow1 = (N1 < pdHi) ? 1UL : 0UL;
        ulong borrow2 = ((N1 - pdHi) < b) ? 1UL : 0UL;
        
        // remLo, b = bits.Sub64(remLo, D0, 0)
        ulong nextRemLo = remLo - D0;
        b = (remLo < D0) ? 1UL : 0UL;
        remLo = nextRemLo;
        
        // remHi, _ = bits.Sub64(remHi, D1, b)
        remHi = remHi - D1 - b;
        
        q = q + 1;

        // Correction 1: estimate was one too large.
        if (remHi >= q0)
        {
            q = q - 1;
            // remLo, c = bits.Add64(remLo, D0, 0)
            ulong nextLo = remLo + D0;
            c = (nextLo < remLo) ? 1UL : 0UL;
            remLo = nextLo;
            
            // remHi, _ = bits.Add64(remHi, D1, c)
            remHi = remHi + D1 + c;
        }
        // Correction 2: still one short (rare). rem >= d (128-bit compare).
        if (remHi > D1 || (remHi == D1 && remLo >= D0))
        {
            q = q + 1;
            // remLo, b = bits.Sub64(remLo, D0, 0)
            ulong nextLo = remLo - D0;
            b = (remLo < D0) ? 1UL : 0UL;
            remLo = nextLo;
            
            // remHi, _ = bits.Sub64(remHi, D1, b)
            remHi = remHi - D1 - b;
        }
        return new quot64Rem128((long)q, (long)remLo, (long)remHi);
    }

    // --- Divide-free reciprocals (M&G Alg. 2: a table seed and Newton steps) ---

    // Single-word reciprocal `v = floor((2^128 - 1) / d) - 2^64` of a normalized 1-word
    // divisor `d` (top bit set), without a divide: Moller & Granlund 2011, Alg. 2 (a table
    // seed and three Newton steps, then one adjustment). The same value as
    // vReciprocal_64_64_mg, whose 128/64 divide is a software routine on arm64.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong vReciprocal_64_64_mgNewton(ulong d)
    {
        ulong d0 = d & 1;
        ulong d40 = (d >> 24) + 1;
        ulong d63 = (d >> 1) + d0;
        ulong v0 = PrimitiveTables.recip_v0((int)(d >> 55));
        ulong v1 = (v0 << 11) - ((v0 * v0 * d40) >> 40) - 1;
        ulong v2 = (v1 << 13) + ((v1 * ((1UL << 60) - v1 * d40)) >> 47);
        ulong e = ((v2 >> 1) & (0 - d0)) - v2 * d63; // modulo 2^64
        ulong h = Math.BigMul(v2, e, out _);
        ulong v3 = (v2 << 31) + (h >> 1);
        h = Math.BigMul(v3, d, out ulong l);
        ulong c = (l + d < l) ? 1UL : 0UL;
        return v3 - (h + d + c);
    }

    // vReciprocal_64_128_mg for the normalized 2-word divisor (d1:d0), started from the
    // divide-free vReciprocal_64_64_mgNewton: the same value, no 128/64 divide.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong vReciprocal_64_128_mgNewton(ulong d1, ulong d0)
    {
        ulong v = vReciprocal_64_64_mgNewton(d1);
        ulong p = d1 * v + d0;
        if (p < d0)
        {
            v = v - 1;
            if (p >= d1)
            {
                v = v - 1;
                p = p - d1;
            }
            p = p - d1;
        }
        ulong t1 = Math.BigMul(d0, v, out ulong t0);
        p = p + t1;
        if (p < t1)
        {
            v = v - 1;
            if ((p >= d1) && ((p > d1) || (t0 >= d0)))
            {
                v = v - 1;
            }
        }
        return v;
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// 192-bit-dividend (3x3) recipmul divPow10 kernel (DivPow10RecipMul192WorkOrder.md),
// pow10 1..77: divPow10_q128res_256_recipmul (D47) one tier down. When the stripped
// dividend A = x >> (pow10-1) fits 3 limbs (A < 2^191), the reciprocal M also fits 3
// limbs (m3 == 0, by the N=191 gate), so the recip multiply is a 192x192->384 comba --
// 9 64x64 macs instead of the 4x4's 16. Everything else (strip, shift, residue
// classification) is the 256 kernel's tail. Backs the Core div_256_pow10_q128res
// dispatch when bitLen(x) <= 190 + pow10; the tables are in DivPow10RecipMul192Tables.
//
// In C#: the table is a flat long[].

using System;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U256;
using static Decimal128.Internal.DivPow10RecipMul192Tables;

namespace Decimal128.Internal;

internal static class DivPow10RecipMul192
{
    private static void macCol384(ulong a, ulong b, ref ulong acc0, ref ulong acc1, ref ulong acc2)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        ulong sum0 = acc0 + lo;
        ulong c = (sum0 < acc0) ? 1UL : 0UL;
        ulong sum1 = acc1 + hi;
        ulong carry1 = (sum1 < acc1) ? 1UL : 0UL;
        ulong nextSum1 = sum1 + c;
        ulong cOut = carry1 + ((nextSum1 < sum1) ? 1UL : 0UL);
        acc0 = sum0;
        acc1 = nextSum1;
        acc2 += cOut;
    }

    // Full 192x192 -> 384 product, M supplied as its three dwords m0/m1/m2.
    // A comba over the 256 kernel's accumulator and mac/emit helpers, 9 macs across
    // 6 columns:
    //   r0: a0*m0
    //   r1: a1*m0 + a0*m1
    //   r2: a2*m0 + a1*m1 + a0*m2
    //   r3: a2*m1 + a1*m2
    //   r4: a2*m2
    //   r5: final carry
    private static (U256, U256) mul384_192x192(ulong a0, ulong a1, ulong a2, ulong m0, ulong m1, ulong m2)
    {
        // Returns (pLo, pHi): the low / high 192 bits, each with a zero top limb
        // (P < 2^383); mirrors mul512_256x256.
        ulong acc0 = 0;
        ulong acc1 = 0;
        ulong acc2 = 0;

        macCol384(a0, m0, ref acc0, ref acc1, ref acc2);
        ulong r0 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol384(a1, m0, ref acc0, ref acc1, ref acc2);
        macCol384(a0, m1, ref acc0, ref acc1, ref acc2);
        ulong r1 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol384(a2, m0, ref acc0, ref acc1, ref acc2);
        macCol384(a1, m1, ref acc0, ref acc1, ref acc2);
        macCol384(a0, m2, ref acc0, ref acc1, ref acc2);
        ulong r2 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol384(a2, m1, ref acc0, ref acc1, ref acc2);
        macCol384(a1, m2, ref acc0, ref acc1, ref acc2);
        ulong r3 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol384(a2, m2, ref acc0, ref acc1, ref acc2);
        ulong r4 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        ulong r5 = acc0;

        U256 pLo = new U256((long)r0, (long)r1, (long)r2, 0);
        U256 pHi = new U256((long)r3, (long)r4, (long)r5, 0);
        return (pLo, pHi);
    }

    // Dword accessors over the flat RMP10_192_M table: the three dwords of M live at
    // [k*3 + 0/1/2] in ascending significance (m3 is implicitly 0 by the N=191 gate).
    private static long rmp10_192_dw0(int k)
    {
        return rmp10_192_m[k * 3];
    }
    private static long rmp10_192_dw1(int k)
    {
        return rmp10_192_m[k * 3 + 1];
    }
    private static long rmp10_192_dw2(int k)
    {
        return rmp10_192_m[k * 3 + 2];
    }

    // True iff any of the low `n` bits (0 <= n < 256) of x are set.
    private static bool lowBitsNonZero_192(long d0, long d1, long d2, long d3, int n)
    {
        if (n <= 0)
        {
            return false;
        }
        ulong u0 = (ulong)d0;
        ulong u1 = (ulong)d1;
        ulong u2 = (ulong)d2;
        ulong u3 = (ulong)d3;
        if (n < 64)
        {
            return (u0 & ((1UL << n) - 1UL)) != 0;
        }
        if (n == 64)
        {
            return u0 != 0;
        }
        if (n < 128)
        {
            return u0 != 0 || (u1 & ((1UL << (n - 64)) - 1UL)) != 0;
        }
        if (n == 128)
        {
            return (u0 | u1) != 0;
        }
        if (n < 192)
        {
            return (u0 | u1) != 0 || (u2 & ((1UL << (n - 128)) - 1UL)) != 0;
        }
        if (n == 192)
        {
            return (u0 | u1 | u2) != 0;
        }
        return (u0 | u1 | u2) != 0 || (u3 & ((1UL << (n - 192)) - 1UL)) != 0;
    }

    // 3x3 recipmul kernel for x / 10^pow10 when the stripped dividend A = x >>
    // (pow10 - 1) fits 3 limbs (A < 2^191), pow10 1..77. A narrowed sibling of the
    // 4x4 divPow10_q128res_256_recipmul: the reciprocal M also fits 3 limbs, so
    // the reciprocal multiply is a 192*192->384 comba, 9 64*64 macs against the
    // 4x4's 16 (PrimitiveLayer.md D52). Same 128-bit quotient and classified
    // residue. Backs Core's div_256_pow10_q128res dispatch when bitLen(x) <= 190 +
    // pow10.
    internal static quot128Residue divPow10_q128res_192_recipmul(U256 x, int pow10)
    {
        demand("recipmul192: pow10 outside [1, 77]", pow10 > 0 && pow10 <= 77);
        int k = pow10;
        long m0 = rmp10_192_dw0(k);
        long m1 = rmp10_192_dw1(k);
        long m2 = rmp10_192_dw2(k);
        int s192 = rmp10_192_s192[k]; // = S192 - 192, in 1..173
        int sh = k - 1;               // 0..76

        // Strip k-1 low bits (the 2^(k-1) factor of 10^k); track them as sticky.
        U256 a = U256.shr_256_256(x.dw0, x.dw1, x.dw2, x.dw3, sh);
        bool stickyAlfa = lowBitsNonZero_192(x.dw0, x.dw1, x.dw2, x.dw3, sh);

        // P = A * M  (384-bit), M = m2:m1:m0.
        var (pLo, pHi) = mul384_192x192((ulong)a.dw0, (ulong)a.dw1, (ulong)a.dw2,
            (ulong)m0, (ulong)m1, (ulong)m2);

        // quotPlusRound = P >> S192 = pHi >> s192.
        U256 quotPlusRound = U256.shr_256_256(pHi.dw0, pHi.dw1, pHi.dw2, pHi.dw3, s192);
        U256 q = U256.shr_256_256(quotPlusRound.dw0, quotPlusRound.dw1, quotPlusRound.dw2, quotPlusRound.dw3, 1);
        bool roundBit = (quotPlusRound.dw0 & 1) != 0;

        // stickyBeta = (P mod 2^S192) >= M: low s192 bits of pHi nonzero
        // (fraction >= 2^192 > M), else compare the low 192 bits (pLo) against M.
        bool highFrac = lowBitsNonZero_192(pHi.dw0, pHi.dw1, pHi.dw2, pHi.dw3, s192);
        bool pLoGeM = U256AddSub.cmp_int_256x256(pLo.dw0, pLo.dw1, pLo.dw2, pLo.dw3, m0, m1, m2, 0) >= 0;
        bool sticky = stickyAlfa || highFrac || pLoGeM;

        Residue res = Residue.RESIDUE_EXACT;
        if (roundBit && sticky)
        {
            res = Residue.RESIDUE_GT_HALF;
        }
        else if (roundBit)
        {
            res = Residue.RESIDUE_HALF;
        }
        else if (sticky)
        {
            res = Residue.RESIDUE_LT_HALF;
        }
        return new quot128Residue(q.dw0, q.dw1, res);
    }
}

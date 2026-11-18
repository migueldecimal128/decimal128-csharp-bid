// 320-bit-dividend recipmul divPow10 kernel for the D48 domain (D48CsharpWorkOrder.md
// CS-6; Swift DivPow10RecipMul320.swift, Java DivPow10RecipMul320.java). The 256-bit
// kernel (D47) one tier up: strip k-1 low bits (the 2^(k-1) factor of 10^k), multiply
// by the 5^k reciprocal M = ceil(2^S / 5^k) (<= 320 bits, five dwords) with the 5x5
// comba, take P >> S = 2q + roundBit, and classify the residue from the product bits.
// Contract: 1 <= k <= 96, x < 10^96 (every D48 intermediate). Tables in
// DivPow10RecipMul320Tables (generated).
//
// Go's Phase 5 kernel shape from the start, as Java / Kotlin: the strip, the q shift,
// both low-bit tests and the round bit as straight-line limb moves, and the 5x5 comba
// written out. The fixed-k entries call generated bodies with k, S and M folded in
// (DivPow10RecipMul320FixedK).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.DivPow10RecipMul320Tables;

namespace Decimal128.Internal;

internal static class DivPow10RecipMul320
{
    // The 320-bit-dividend recipmul divPow10 kernel for the D48 domain: x / 10^k
    // with the residue of the discarded digits. Contract: 1 <= k <= 96, x < 10^96
    // (every D48 intermediate).
    public static quot320Residue divPow10_q320res_320_recipmul(U320 x, int k)
    {
        return recipmul320(x, k);
    }

    // Fixed-k entry points for d48_finalize_320's common drops: a 95-96-digit
    // product loses 47 or 48 digits, a 49-digit quotient 1. With k a constant, the
    // table reads, the shift amounts and the limb selection fold at compile time.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static quot320Residue divPow10_q320res_320_recipmul_48(U320 x)
    {
        return DivPow10RecipMul320FixedK.recipmul320_k48(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static quot320Residue divPow10_q320res_320_recipmul_47(U320 x)
    {
        return DivPow10RecipMul320FixedK.recipmul320_k47(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static quot320Residue divPow10_q320res_320_recipmul_1(U320 x)
    {
        return DivPow10RecipMul320FixedK.recipmul320_k1(x);
    }

    private static quot320Residue recipmul320(U320 x, int k)
    {
        verify("", (k >= 1) && (k <= 96));
        verify("x >= 10^96", U320Pow10.cmp_int_320_pow10(x, 96) < 0);
        int kk = k & RMP10_320_BCE;
        int b = kk * 5;
        ulong m0 = (ulong)RMP10_320_M[b];
        ulong m1 = (ulong)RMP10_320_M[b + 1];
        ulong m2 = (ulong)RMP10_320_M[b + 2];
        ulong m3 = (ulong)RMP10_320_M[b + 3];
        ulong m4 = (ulong)RMP10_320_M[b + 4];
        int s = RMP10_320_S[kk];
        verify("", (s >= 322) && (s <= 447));   // gen_recipmul320: S - 320 in 2..127

        ulong x0 = (ulong)x.dw0, x1 = (ulong)x.dw1, x2 = (ulong)x.dw2, x3 = (ulong)x.dw3, x4 = (ulong)x.dw4;

        // Strip k-1 low bits (the 2^(k-1) factor of 10^k); track them as sticky. k-1 is
        // 0..95, so the shift moves whole limbs by 0 or 1.
        int na = k - 1;
        int sa = na & 63;
        int ta = 63 - sa;
        ulong maskA = (1UL << sa) - 1UL;
        ulong a0, a1, a2, a3, a4;
        bool stickyAlfa;
        if (na < 64)
        {
            a0 = (x0 >> sa) | ((x1 << 1) << ta);
            a1 = (x1 >> sa) | ((x2 << 1) << ta);
            a2 = (x2 >> sa) | ((x3 << 1) << ta);
            a3 = (x3 >> sa) | ((x4 << 1) << ta);
            a4 = x4 >> sa;
            stickyAlfa = (x0 & maskA) != 0UL;
        }
        else
        {
            a0 = (x1 >> sa) | ((x2 << 1) << ta);
            a1 = (x2 >> sa) | ((x3 << 1) << ta);
            a2 = (x3 >> sa) | ((x4 << 1) << ta);
            a3 = x4 >> sa;
            a4 = 0UL;
            stickyAlfa = (x0 | (x1 & maskA)) != 0UL;
        }

        // P = A * M (640-bit) with the 5x5 comba; pLo = (r0..r4), pHi = (r5..r9).
        ulong acc0 = 0UL;
        ulong acc1 = 0UL;
        ulong acc2 = 0UL;
        // column 0
        macCol320(a0, m0, ref acc0, ref acc1, ref acc2);
        ulong r0 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 1
        macCol320(a0, m1, ref acc0, ref acc1, ref acc2);
        macCol320(a1, m0, ref acc0, ref acc1, ref acc2);
        ulong r1 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 2
        macCol320(a0, m2, ref acc0, ref acc1, ref acc2);
        macCol320(a1, m1, ref acc0, ref acc1, ref acc2);
        macCol320(a2, m0, ref acc0, ref acc1, ref acc2);
        ulong r2 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 3
        macCol320(a0, m3, ref acc0, ref acc1, ref acc2);
        macCol320(a1, m2, ref acc0, ref acc1, ref acc2);
        macCol320(a2, m1, ref acc0, ref acc1, ref acc2);
        macCol320(a3, m0, ref acc0, ref acc1, ref acc2);
        ulong r3 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 4
        macCol320(a0, m4, ref acc0, ref acc1, ref acc2);
        macCol320(a1, m3, ref acc0, ref acc1, ref acc2);
        macCol320(a2, m2, ref acc0, ref acc1, ref acc2);
        macCol320(a3, m1, ref acc0, ref acc1, ref acc2);
        macCol320(a4, m0, ref acc0, ref acc1, ref acc2);
        ulong r4 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 5
        macCol320(a1, m4, ref acc0, ref acc1, ref acc2);
        macCol320(a2, m3, ref acc0, ref acc1, ref acc2);
        macCol320(a3, m2, ref acc0, ref acc1, ref acc2);
        macCol320(a4, m1, ref acc0, ref acc1, ref acc2);
        ulong r5 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 6
        macCol320(a2, m4, ref acc0, ref acc1, ref acc2);
        macCol320(a3, m3, ref acc0, ref acc1, ref acc2);
        macCol320(a4, m2, ref acc0, ref acc1, ref acc2);
        ulong r6 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 7
        macCol320(a3, m4, ref acc0, ref acc1, ref acc2);
        macCol320(a4, m3, ref acc0, ref acc1, ref acc2);
        ulong r7 = acc0; acc0 = acc1; acc1 = acc2; acc2 = 0UL;
        // column 8
        macCol320(a4, m4, ref acc0, ref acc1, ref acc2);
        ulong r8 = acc0;
        ulong r9 = acc1;

        // P >> S = pHi >> (S - 320) = 2q + roundBit: q is pHi shifted one bit further
        // (sh + 1 is 3..128, a whole-limb move of 0, 1 or 2).
        int sh = s - 320;
        int nq = sh + 1;
        ulong h0 = r5, h1 = r6, h2 = r7, h3 = r8, h4 = r9;
        if (nq >= 128)
        {
            h0 = r7; h1 = r8; h2 = r9; h3 = 0UL; h4 = 0UL;
        }
        else if (nq >= 64)
        {
            h0 = r6; h1 = r7; h2 = r8; h3 = r9; h4 = 0UL;
        }
        int sq = nq & 63;
        int tq = 63 - sq;
        ulong q0 = (h0 >> sq) | ((h1 << 1) << tq);
        ulong q1 = (h1 >> sq) | ((h2 << 1) << tq);
        ulong q2 = (h2 >> sq) | ((h3 << 1) << tq);
        ulong q3 = (h3 >> sq) | ((h4 << 1) << tq);
        ulong q4 = h4 >> sq;

        // The round bit (bit sh of pHi) and the fraction bits below it (pHi mod 2^sh),
        // from limb 0 or 1 of pHi.
        ulong maskB = (1UL << (sh & 63)) - 1UL;
        ulong roundLimb;
        bool lowFraction;
        if (sh < 64)
        {
            roundLimb = r5;
            lowFraction = (r5 & maskB) != 0UL;
        }
        else
        {
            roundLimb = r6;
            lowFraction = (r5 | (r6 & maskB)) != 0UL;
        }
        bool roundBit = ((roundLimb >> (sh & 63)) & 1UL) != 0UL;

        // stickyBeta = (P mod 2^S) >= M, without a 640-bit compare: high fraction bits
        // (pHi mod 2^(S-320)) nonzero -> >= 2^320 > M; else compare pLo with M.
        bool stickyBeta = lowFraction
            || (U320.cmp_int_320x320(new U320((long)r0, (long)r1, (long)r2, (long)r3, (long)r4),
                                     new U320((long)m0, (long)m1, (long)m2, (long)m3, (long)m4)) >= 0);
        bool sticky = stickyAlfa || stickyBeta;

        Residue residue;
        if (roundBit && sticky)
        {
            residue = Residue.GT_HALF;
        }
        else if (roundBit)
        {
            residue = Residue.HALF;
        }
        else if (sticky)
        {
            residue = Residue.LT_HALF;
        }
        else
        {
            residue = Residue.EXACT;
        }
        return new quot320Residue((long)q0, (long)q1, (long)q2, (long)q3, (long)q4, residue);
    }

    // x / 10^k with the residue of the discarded digits, 0 <= k <= 96, x < 10^96.
    public static quot320Residue divPow10_q320res(U320 x, int k)
    {
        if (k == 0)
        {
            return new quot320Residue(x, Residue.EXACT);
        }
        return divPow10_q320res_320_recipmul(x, k);
    }

    // As divPow10_q320res, but any k >= 0: beyond 96 the quotient is 0 and x
    // (< 10^96 <= 10^(k-1)) is under half a unit unless it is zero.
    public static quot320Residue divPow10_checked_q320res(U320 x, int k)
    {
        // Calls the kernel directly (one call layer fewer on the FMA alignment path) and
        // sends k = 1, the alignment's common gap of one digit, to the fixed-k body.
        verify("", k >= 0);
        if (k == 0)
        {
            return new quot320Residue(x, Residue.EXACT);
        }
        if (k == 1)
        {
            return DivPow10RecipMul320FixedK.recipmul320_k1(x);
        }
        if (k <= 96)
        {
            return recipmul320(x, k);
        }
        return new quot320Residue(U320.zero, x.isZero ? Residue.EXACT : Residue.LT_HALF);
    }
}

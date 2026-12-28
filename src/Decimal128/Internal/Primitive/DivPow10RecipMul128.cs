// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Single reciprocal-multiply kernel for x / 10^pow10 (128-bit dividend), pow10 1..38,
// returning the quotient and a classified residue: one 128x128->256 multiply plus a
// shift, uniform across the whole range. Backs the Core divPow10 dispatch for
// pow10 >= 2 (pow10 == 1 keeps the divide-by-10 magic). M = ceil(2^S / 5^k) with
// S = S128 + 128: multiplying the 2^(k-1)-stripped dividend by M and shifting right by
// S yields 2*(x / 10^k) -- stripping one bit short of 2^k deliberately keeps the
// half-ulp bit as the LSB. Both tables are 1-based (index 0 unused).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;

namespace Decimal128.Internal;

internal static class DivPow10RecipMul128
{
    private static readonly UInt128[] rmp10_128_m = new UInt128[39]
    {
        new UInt128(0, 0),
        new UInt128(unchecked((ulong)-3689348814741910324L), unchecked((ulong)-3689348814741910323L)),
        new UInt128(2951479051793528258L, unchecked((ulong)-8116567392432202711L)),
        new UInt128(4722366482869645213L, unchecked((ulong)-5607810198407703691L)),
        new UInt128(3777893186295716170L, unchecked((ulong)-796899343984252629L)),
        new UInt128(1511157274518286468L, 7059937891890119595L),
        new UInt128(302231454903657293L, unchecked((ulong)-5966710051105796727L)),
        new UInt128(120892581961462917L, 8681362423783412279L),
        new UInt128(96714065569170333L, unchecked((ulong)-433607690457090823L)),
        new UInt128(77371252455336267L, 3342462662376237665L),
        new UInt128(30948500982134506L, unchecked((ulong)-2352363749791415257L)),
        new UInt128(6189700196426901L, 6908224879525537595L),
        new UInt128(4951760157141521L, 1837231088878519753L),
        new UInt128(3961408125713216L, unchecked((ulong)-2219563943639094521L)),
        new UInt128(1584563250285286L, unchecked((ulong)-4577174392197548131L)),
        new UInt128(1267650600228229L, 7406306930467692465L),
        new UInt128(126765060022822L, unchecked((ulong)-1104043714324185915L)),
        new UInt128(202824096036516L, unchecked((ulong)-5455818757660607787L)),
        new UInt128(40564819207303L, 6287533877951699089L),
        new UInt128(129807421463370L, unchecked((ulong)-5705333293747935177L)),
        new UInt128(3245185536584L, 4930221287926428315L),
        new UInt128(10384593717069L, unchecked((ulong)-6359384767086891331L)),
        new UInt128(8307674973655L, unchecked((ulong)-5087507813669513065L)),
        new UInt128(3323069989462L, 5343694504016015421L),
        new UInt128(1329227995784L, unchecked((ulong)-1551871013135504155L)),
        new UInt128(265845599156L, unchecked((ulong)-310374202627100831L)),
        new UInt128(212676479325L, unchecked((ulong)-7626996991585501311L)),
        new UInt128(42535295865L, 2163949416424810061L),
        new UInt128(34028236692L, 1731159533139848049L),
        new UInt128(27222589353L, unchecked((ulong)-5993770002971942207L)),
        new UInt128(43556142965L, unchecked((ulong)-2211334375271286885L)),
        new UInt128(17422457186L, 6494163879375305893L),
        new UInt128(1742245718L, unchecked((ulong)-6729281241546290057L)),
        new UInt128(2787593149L, unchecked((ulong)-3388152356990243445L)),
        new UInt128(557518629L, unchecked((ulong)-677630471398048689L)),
        new UInt128(446014903L, unchecked((ulong)-542104377118438951L)),
        new UInt128(713623846L, 6511330626094318325L),
        new UInt128(285449538L, unchecked((ulong)-8463514193788003639L)),
        new UInt128(57089907L, unchecked((ulong)-5382051653499511051L))
    };

    private static readonly int[] rmp10_128_s128 = new int[39]
    {
        0, 2, 2, 5, 7, 8, 8, 9, 11, 13, 14, 14, 16, 18, 19, 21, 20, 23, 23, 27, 24, 28, 30, 31, 32,
        32, 34, 34, 36, 38, 41, 42, 41, 44, 44, 46, 49, 50, 50
    };

    // Storage: the native rmp10_128_m table holds one whole UInt128 per k (not
    // interleaved).

    // Dword accessors over the RMP10_128_M table; dw0/dw1 are the low/high 64 bits
    // of the 5^k reciprocal M. Mirrors rmp10_256_dw*.
    private static long rmp10_128_dw0(int k)
    {
        return (long)(ulong)rmp10_128_m[k];
    }
    private static long rmp10_128_dw1(int k)
    {
        return (long)(ulong)(rmp10_128_m[k] >> 64);
    }

    // Single reciprocal-multiply kernel for x / 10^pow10 (128-bit dividend), pow10
    // 1..38, returning the quotient and the classified residue. One 128*128->256
    // multiply plus a shift, uniform across the whole range. Backs Core's divPow10
    // dispatch for pow10 >= 2 (pow10 == 1 keeps the divide-by-10 magic).
    internal static quot128Residue divPow10_q128res_128_recipmul(long xDw0, long xDw1, int pow10)
    {
        demand("recipmul: pow10 outside [1, 38]", pow10 > 0 && pow10 <= 38);
        int k = pow10;
        long mDw0 = rmp10_128_dw0(pow10);
        long mDw1 = rmp10_128_dw1(pow10);
        int s128 = rmp10_128_s128[pow10];

        // Strip k-1 low bits (the 2^(k-1) factor of 10^k); track them as sticky.
        U128 dividendAlfa = shr_128_128(xDw0, xDw1, k - 1);
        bool stickyAlfa = false;
        if (k - 1 > 0)
        {
            U128 one = shl_128_128(1, 0, k - 1);
            U128 alfaMask = sub_128_128x128(one.dw0, one.dw1, 1, 0);
            U128 masked = and_128_128x128(xDw0, xDw1, alfaMask.dw0, alfaMask.dw1);
            stickyAlfa = !isZero_bool_128(masked.dw0, masked.dw1);
        }

        // Multiply the stripped dividend by the 5^k reciprocal -> 256-bit product.
        U256 p = mul_256_128x128(dividendAlfa.dw0, dividendAlfa.dw1, mDw0, mDw1);
        U128 pHi = new U128(p.hi);
        U128 pLo = new U128(p.lo);

        // quotPlusRound = prod >> S = pHi >> s128.
        U128 quotPlusRound = shr_128_128(pHi.dw0, pHi.dw1, s128);
        U128 q = shr_128_128(quotPlusRound.dw0, quotPlusRound.dw1, 1);
        bool roundBit = (quotPlusRound.dw0 & 1) != 0;

        // stickyBeta = (prod mod 2^S != 0) || (pLo >= M).
        bool stickyBeta = false;
        if (s128 > 0)
        {
            U128 one = shl_128_128(1, 0, s128);
            U128 fracMask = sub_128_128x128(one.dw0, one.dw1, 1, 0);
            U128 highFrac = and_128_128x128(pHi.dw0, pHi.dw1, fracMask.dw0, fracMask.dw1);
            stickyBeta = !isZero_bool_128(highFrac.dw0, highFrac.dw1);
        }
        if (!stickyBeta && cmp_int_128x128(pLo.dw0, pLo.dw1, mDw0, mDw1) >= 0)
        {
            stickyBeta = true;
        }

        bool sticky = stickyAlfa || stickyBeta;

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

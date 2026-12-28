// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The 128- and 256-bit exact-remainder Barrett pow10 unit (D20). Divides a U128 or U256
// by 10^k (k in 1..BARRETT_POW10_MAX), returning the full quotient and the exact 64-bit
// remainder. 10^k = 2^k * 5^k: the 2^k part is a shift, the 5^k part is Barrett
// reduction over the tabulated reciprocals. The residue-classifying entries (D42) wrap
// these for the Core divPow10 dispatch.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.BarrettStep;
using static Decimal128.Internal.ResidueClassify;

namespace Decimal128.Internal;

internal static class DivPow10Barrett
{
    internal const int barrettPow10Max = 13;

    internal static readonly ulong[] barrettPow5Mu = new ulong[14]
    {
        0,
        3_689_348_814_741_910_323UL,
        737_869_762_948_382_064UL,
        147_573_952_589_676_412UL,
        29_514_790_517_935_282UL,
        5_902_958_103_587_056UL,
        1_180_591_620_717_411UL,
        236_118_324_143_482UL,
        47_223_664_828_696UL,
        9_444_732_965_739UL,
        1_888_946_593_147UL,
        377_789_318_629UL,
        75_557_863_725UL,
        15_111_572_745UL
    };

    // --- 128-bit entry ---

    // Computes `x / 10^pow10` and returns the exact remainder.
    //
    // Strategy: `10 = 2 * 5`, so dividing by `10^k` = dividing by `2^k` then by `5^k`.
    // The `2^k` part is a shift; the `5^k` part uses Barrett reduction.
    internal static quot128Rem64 divPow10_q128r64_128_barrett(long xDw0, long xDw1, int pow10)
    {
        verify("", pow10 >= 1);
        verify("", pow10 <= barrettPow10Max);
        ulong loBits = (ulong)xDw0 & ((1UL << pow10) - 1UL);
        U128 xShifted = shr_128_128(xDw0, xDw1, pow10);
        quot128Rem64 qr = barrett_128_pow5_q128r64(xShifted.dw0, xShifted.dw1, pow10);
        ulong remainder5 = (ulong)qr.remDw0;
        ulong remainder10 = (remainder5 << pow10) + loBits;
        return new quot128Rem64(qr.quotDw0, qr.quotDw1, (long)remainder10);
    }

    // Computes `x / 5^pow5` using Barrett reduction. Specialized by `pow5` and
    // dividend bit length.
    internal static quot128Rem64 barrett_128_pow5_q128r64(long xDw0, long xDw1, int pow5)
    {
        verify("", pow5 >= 1 && pow5 <= barrettPow10Max);
        long denom = pow5_64(pow5);
        long mu = (long)barrettPow5Mu[pow5];
        return barrett_128_32_mu_q128r64(xDw0, xDw1, denom, mu);
    }

    // 32-bit chunk kernel: divides a 128-bit dividend by denom (a tabulated 5^k,
    // with its reciprocal mu), three Barrett steps folding the high dword and the
    // two 32-bit halves of the low dword, high to low. Shared with the 256-bit
    // chunk ladder.
    internal static quot128Rem64 barrett_128_32_mu_q128r64(long xDw0, long xDw1, long denom, long mu)
    {
        long dwA = lo32_64(xDw0);
        long dwB = hi32_64(xDw0);
        long dwG = xDw1;

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        long rG = qrG.remDw0;
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((rG << 32) | dwB, denom, mu);
        long rB = qrB.remDw0;
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((rB << 32) | dwA, denom, mu);
        long rA = qrA.remDw0;

        long q1 = qrG.quotDw0;
        long q0 = (qrB.quotDw0 << 32) | qrA.quotDw0;
        return new quot128Rem64(q0, q1, rA);
    }

    // --- residue-classifying entries ---

    // `x / 10^pow10` (128-bit dividend): quotient + classified residue.
    internal static quot128Residue divPow10_q128res_128_barrett(long xDw0, long xDw1, int pow10)
    {
        quot128Rem64 qr = divPow10_q128r64_128_barrett(xDw0, xDw1, pow10);
        Residue res = residueFromRemainderPow10_64(qr.remDw0, pow10);
        return new quot128Residue(qr.quotDw0, qr.quotDw1, res);
    }

    // `x / 10^pow10` (256-bit dividend): 256-bit quotient + classified residue.
    internal static quot256Residue divPow10_q256res_256_barrett(long xDw0, long xDw1, long xDw2, long xDw3, int pow10)
    {
        quot256Rem64 qr = divPow10_q256r64_256_barrett(xDw0, xDw1, xDw2, xDw3, pow10);
        Residue res = residueFromRemainderPow10_64(qr.remDw0, pow10);
        return new quot256Residue(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3, res);
    }

    // --- 256-bit entry, width dispatch, and chunk ladder ---

    // Computes `x / 10^pow10` (256-bit dividend) and returns the exact remainder.
    //
    // Strategy: `10 = 2 * 5`, so dividing by `10^k` = dividing by `2^k` then by `5^k`.
    // The `2^k` part is a shift; the `5^k` part uses Barrett reduction.
    internal static quot256Rem64 divPow10_q256r64_256_barrett(long xDw0, long xDw1, long xDw2, long xDw3, int pow10)
    {
        verify("", pow10 >= 1 && pow10 <= barrettPow10Max);
        long loBits = xDw0 & ((1L << pow10) - 1L);
        U256 xShifted = shr_256_256(xDw0, xDw1, xDw2, xDw3, pow10);
        quot256Rem64 qr = barrett_256_pow5_q256r64(xShifted, pow10);
        long remainder10 = (qr.remDw0 << pow10) + loBits;
        return new quot256Rem64(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3, remainder10);
    }

    // Computes `x / 5^pow5` using Barrett reduction. Specialized by `pow5` and
    // dividend bit length.
    internal static quot256Rem64 barrett_256_pow5_q256r64(U256 x, int pow5)
    {
        verify("", pow5 >= 1 && pow5 <= barrettPow10Max);
        long denom = pow5_64(pow5);
        long mu = (long)barrettPow5Mu[pow5];
        int xBitLen = CalcBitLenDigitLen.bitLen_int_256(x.dw0, x.dw1, x.dw2, x.dw3);

        if (xBitLen <= 64)
        {
            return barrett_64_64_mu_q256r64(x.dw0, denom, mu);
        }
        if (pow5 <= 4)
        {
            if (xBitLen <= 118)
            {
                return barrett_118_54_mu_q256r64(x, denom, mu);
            }
            if (xBitLen <= 172)
            {
                return barrett_172_54_mu_q256r64(x, denom, mu);
            }
            if (xBitLen <= 226)
            {
                return barrett_226_54_mu_q256r64(x, denom, mu);
            }
            return barrett_256_54_mu_q256r64(x, denom, mu);
        }
        if (xBitLen <= 128)
        {
            return barrett_128_32_mu_q256r64(x.dw0, x.dw1, denom, mu);
        }
        if (xBitLen <= 192)
        {
            return barrett_192_32_mu_q256r64(x, denom, mu);
        }
        return barrett_256_32_mu_q256r64(x, denom, mu);
    }

    internal static quot256Rem64 barrett_64_64_mu_q256r64(long dw0, long denom, long mu)
    {
        quot64Rem64 qr0 = divRem_q64r64_64x64x64_mu_barrettStep(dw0, denom, mu);
        return new quot256Rem64(qr0.quotDw0, 0, 0, 0, qr0.remDw0);
    }

    internal static quot256Rem64 barrett_128_32_mu_q256r64(long xDw0, long xDw1, long denom, long mu)
    {
        quot128Rem64 qr = barrett_128_32_mu_q128r64(xDw0, xDw1, denom, mu);
        return new quot256Rem64(qr.quotDw0, qr.quotDw1, 0, 0, qr.remDw0);
    }

    internal static quot256Rem64 barrett_192_32_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = lo32_64(x.dw0);
        long dwB = hi32_64(x.dw0);
        long dwC = lo32_64(x.dw1);
        long dwD = hi32_64(x.dw1);
        long dwG = x.dw2;

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrD = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 32) | dwD, denom, mu);
        quot64Rem64 qrC = divRem_q64r64_64x64x64_mu_barrettStep((qrD.remDw0 << 32) | dwC, denom, mu);
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((qrC.remDw0 << 32) | dwB, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrB.remDw0 << 32) | dwA, denom, mu);

        long q2 = qrG.quotDw0;
        long q1 = (qrD.quotDw0 << 32) | qrC.quotDw0;
        long q0 = (qrB.quotDw0 << 32) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, q2, 0, qrA.remDw0);
    }

    internal static quot256Rem64 barrett_256_32_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = lo32_64(x.dw0);
        long dwB = hi32_64(x.dw0);
        long dwC = lo32_64(x.dw1);
        long dwD = hi32_64(x.dw1);
        long dwE = lo32_64(x.dw2);
        long dwF = hi32_64(x.dw2);
        long dwG = x.dw3;

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrF = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 32) | dwF, denom, mu);
        quot64Rem64 qrE = divRem_q64r64_64x64x64_mu_barrettStep((qrF.remDw0 << 32) | dwE, denom, mu);
        quot64Rem64 qrD = divRem_q64r64_64x64x64_mu_barrettStep((qrE.remDw0 << 32) | dwD, denom, mu);
        quot64Rem64 qrC = divRem_q64r64_64x64x64_mu_barrettStep((qrD.remDw0 << 32) | dwC, denom, mu);
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((qrC.remDw0 << 32) | dwB, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrB.remDw0 << 32) | dwA, denom, mu);

        long q3 = qrG.quotDw0;
        long q2 = (qrF.quotDw0 << 32) | qrE.quotDw0;
        long q1 = (qrD.quotDw0 << 32) | qrC.quotDw0;
        long q0 = (qrB.quotDw0 << 32) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, q2, q3, qrA.remDw0);
    }

    // --- 54-bit chunk kernels ---

    internal static quot256Rem64 barrett_118_54_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = x.dw0 & mask54L;
        long dwG = (x.dw1 << 10) | ushr_64_64(x.dw0, 54);

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 54) | dwA, denom, mu);

        long q1 = ushr_64_64(qrG.quotDw0, 10);
        long q0 = (qrG.quotDw0 << 54) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, 0, 0, qrA.remDw0);
    }

    internal static quot256Rem64 barrett_172_54_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = x.dw0 & mask54L;
        long dwB = ((x.dw1 << 10) | ushr_64_64(x.dw0, 54)) & mask54L;
        long dwG = (x.dw2 << 20) | ushr_64_64(x.dw1, 44);

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 54) | dwB, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrB.remDw0 << 54) | dwA, denom, mu);

        long q2 = ushr_64_64(qrG.quotDw0, 20);
        long q1 = (qrG.quotDw0 << 44) | ushr_64_64(qrB.quotDw0, 10);
        long q0 = (qrB.quotDw0 << 54) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, q2, 0, qrA.remDw0);
    }

    internal static quot256Rem64 barrett_226_54_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = x.dw0 & mask54L;
        long dwB = ((x.dw1 << 10) | ushr_64_64(x.dw0, 54)) & mask54L;
        long dwC = ((x.dw2 << 20) | ushr_64_64(x.dw1, 44)) & mask54L;
        long dwG = (x.dw3 << 30) | ushr_64_64(x.dw2, 34);

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrC = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 54) | dwC, denom, mu);
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((qrC.remDw0 << 54) | dwB, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrB.remDw0 << 54) | dwA, denom, mu);

        long q3 = ushr_64_64(qrG.quotDw0, 30);
        long q2 = (qrG.quotDw0 << 34) | ushr_64_64(qrC.quotDw0, 20);
        long q1 = (qrC.quotDw0 << 44) | ushr_64_64(qrB.quotDw0, 10);
        long q0 = (qrB.quotDw0 << 54) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, q2, q3, qrA.remDw0);
    }

    internal static quot256Rem64 barrett_256_54_mu_q256r64(U256 x, long denom, long mu)
    {
        long dwA = x.dw0 & mask54L;
        long dwB = ((x.dw1 << 10) | ushr_64_64(x.dw0, 54)) & mask54L;
        long dwC = ((x.dw2 << 20) | ushr_64_64(x.dw1, 44)) & mask54L;
        long dwD = ((x.dw3 << 30) | ushr_64_64(x.dw2, 34)) & mask54L;
        long dwG = ushr_64_64(x.dw3, 24);

        quot64Rem64 qrG = divRem_q64r64_64x64x64_mu_barrettStep(dwG, denom, mu);
        quot64Rem64 qrD = divRem_q64r64_64x64x64_mu_barrettStep((qrG.remDw0 << 54) | dwD, denom, mu);
        quot64Rem64 qrC = divRem_q64r64_64x64x64_mu_barrettStep((qrD.remDw0 << 54) | dwC, denom, mu);
        quot64Rem64 qrB = divRem_q64r64_64x64x64_mu_barrettStep((qrC.remDw0 << 54) | dwB, denom, mu);
        quot64Rem64 qrA = divRem_q64r64_64x64x64_mu_barrettStep((qrB.remDw0 << 54) | dwA, denom, mu);

        long q3 = (qrG.quotDw0 << 24) | ushr_64_64(qrD.quotDw0, 30);
        long q2 = (qrD.quotDw0 << 34) | ushr_64_64(qrC.quotDw0, 20);
        long q1 = (qrC.quotDw0 << 44) | ushr_64_64(qrB.quotDw0, 10);
        long q0 = (qrB.quotDw0 << 54) | qrA.quotDw0;
        return new quot256Rem64(q0, q1, q2, q3, qrA.remDw0);
    }
}

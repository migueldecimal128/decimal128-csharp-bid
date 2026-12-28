// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The Core divPow10 dispatch: divide a 128- or 256-bit coefficient by 10^pow10,
// returning the quotient and a classified residue. pow10 == 1 uses the divide-by-10
// magic; otherwise a single reciprocal-multiply kernel serves the q128res reductions of
// 128-, 192- and 256-bit dividends (D45/D47/D52). The Barrett q256res chunk loop runs
// only when the quotient is wider than 128 bits (more than 34 digits).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256;
using static Decimal128.Internal.DivPow10Barrett;
using static Decimal128.Internal.DivPow10RecipMul128;
using static Decimal128.Internal.DivPow10RecipMul192;
using static Decimal128.Internal.DivPow10RecipMul256;
using static Decimal128.Internal.DivMagic;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.CalcBitLenDigitLen;

namespace Decimal128.Internal;

internal static class DivPow10
{
    // x / 10^pow10 with the residue of the discarded digits. Tolerant entry point:
    // pow10 in 0...13000, in any relation to digitLen(x).
    internal static quot128Residue div_128_pow10_checked_q128res(U128 x, int pow10)
    {
        verify("", pow10 >= 0 && pow10 <= 13000);
        if (pow10 == 0)
        {
            return new quot128Residue(x.dw0, x.dw1, Residue.RESIDUE_EXACT);
        }
        int digitLen = digitLen_int_128(x.dw0, x.dw1);
        if (pow10 < digitLen)
        {
            return div_128_pow10_q128res(x, pow10);
        }
        Residue res;
        if (pow10 > digitLen)
        {
            res = (digitLen > 0) ? Residue.RESIDUE_LT_HALF : Residue.RESIDUE_EXACT;
        }
        else
        {
            res = residueFromDecadeWithDigitLen_128(x.dw0, x.dw1, digitLen);
        }
        return new quot128Residue(0, 0, res);
    }

    // x / 10^pow10 with the residue of the discarded digits. Requires 1 <= pow10 <
    // digitLen(x).
    internal static quot128Residue div_128_pow10_q128res(U128 x, int pow10)
    {
        verify("", pow10 >= 1 && pow10 < digitLen_int_128(x.dw0, x.dw1));
        if (pow10 == 1)
        {
            return div1e1_q128res_128_magic(x.dw0, x.dw1);
        }
        return divPow10_q128res_128_recipmul(x.dw0, x.dw1, pow10);
    }

    internal static quot256Residue div_256_pow10_checked_q256res(U256 x, int pow10)
    {
        verify("", pow10 >= 0 && pow10 <= 19000);
        if (pow10 == 0)
        {
            return new quot256Residue(x.dw0, x.dw1, x.dw2, x.dw3, Residue.RESIDUE_EXACT);
        }
        int digitLen = digitLen_int_256(x.dw0, x.dw1, x.dw2, x.dw3);
        if (pow10 < digitLen)
        {
            // Fits-128 fast path: when the quotient fits 128 bits, use the single-shot
            // recipmul kernel and widen it into the U256 result (zero high half) rather
            // than paying for the multi-chunk Barrett loop.
            if (digitLen - pow10 <= 34)
            {
                quot128Residue qr = div_256_pow10_q128res(x, pow10);
                return new quot256Residue(qr.quotDw0, qr.quotDw1, 0, 0, qr.residue);
            }
            return div_256_pow10_q256res(x, pow10);
        }
        Residue res;
        if (pow10 > digitLen)
        {
            res = (digitLen > 0) ? Residue.RESIDUE_LT_HALF : Residue.RESIDUE_EXACT;
        }
        else
        {
            res = residueFromDecadeWithDigitLen_256(x, digitLen);
        }
        return new quot256Residue(0, 0, 0, 0, res);
    }

    // currently only used by AddWide
    internal static quot256Residue div_256_pow10_q256res(U256 x, int pow10)
    {
        int pow10Remaining = pow10;
        Residue totalResidue = Residue.RESIDUE_EXACT;
        U256 quotient = x;
        while (pow10Remaining > 0 && !isZero_bool_128(quotient.dw2, quotient.dw3))
        {
            int chunk = Math.Min(pow10Remaining, barrettPow10Max);
            quot256Residue qr = divPow10_q256res_256_barrett(quotient.dw0, quotient.dw1, quotient.dw2, quotient.dw3, chunk);
            totalResidue = residueMerge(qr.residue, totalResidue);
            quotient = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
            pow10Remaining -= chunk;
        }
        while (pow10Remaining > 0)
        {
            verify("", (quotient.dw2 | quotient.dw3) == 0);
            int chunk = Math.Min(pow10Remaining, barrettPow10Max);
            quot128Residue qr = divPow10_q128res_128_barrett(quotient.dw0, quotient.dw1, chunk);
            totalResidue = residueMerge(qr.residue, totalResidue);
            quotient = new U256(qr.quotDw0, qr.quotDw1, 0, 0);
            pow10Remaining -= chunk;
        }
        return new quot256Residue(quotient.dw0, quotient.dw1, quotient.dw2, quotient.dw3, totalResidue);
    }

    internal static quot128Residue div_256_pow10_q128res(U256 x, int pow10)
    {
        if (pow10 == 0)
        {
            if (!isZero_bool_128(x.dw2, x.dw3))
            {
                impossible("div_256_pow10_q128res: pow10 == 0 quotient overflows U128");
            }
            return new quot128Residue(x.dw0, x.dw1, Residue.RESIDUE_EXACT);
        }
        if (isZero_bool_128(x.dw2, x.dw3))
        {
            return div_128_pow10_q128res(new U128(x.lo), pow10);
        }
        // 3x3 fast path: when the stripped dividend A = x>>(pow10-1) fits 3 limbs
        // (A < 2^191) the reciprocal also fits 3 limbs, so the recip multiply is a
        // 192x192 comba -- 9 macs vs the 4x4's 16 (DivPow10RecipMul192WorkOrder.md).
        // aBits(A) = bitLen(x)-(pow10-1), so A < 2^191  <=>  bitLen(x) <= 190 + pow10.
        if (CalcBitLenDigitLen.bitLen_int_256(x.dw0, x.dw1, x.dw2, x.dw3) <= 190 + pow10)
        {
            return divPow10_q128res_192_recipmul(x, pow10);
        }
        return divPow10_q128res_256_recipmul(x, pow10);
    }
}

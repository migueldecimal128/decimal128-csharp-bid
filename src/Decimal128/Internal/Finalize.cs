// The finalize/rounding engine: turn an (sign, qExp, coefficient, residue) tuple
// into a canonical decimal128, applying precision rounding, the underflow/
// subnormal diversion, overflow, and clamping. finalize_128_ctxnull/finalize_256_ctxnull
// are the general entries; finalizeAddSubFnz/finalizeSwampedFnz are the FE
// fast-path entries with narrowed, provable contracts.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.MulPow10;

namespace Decimal128.Internal;

internal static class Finalize
{
    private const long ulpBiasMap = 0b0_00000000_00001110_00000000_00001100_00001000L;

    public static bool needsRoundUp(Round rounding, bool sign, bool isOdd, Residue residue)
    {
        return ulpBias(forMagnitude(rounding, sign), isOdd, residue) != 0;
    }

    private static long ulpBias(Round roundingCode, bool isOdd, Residue residue)
    {
        verify("", ((int)residue & ~3) == 0);
        long biasMapEvenOdd = ulpBiasMap | (boolToInt64(isOdd) << 2);
        int bitIndex = ((int)roundingCode << 3) + (int)residue;
        return (biasMapEvenOdd >> bitIndex) & 1;
    }

    public static Round forMagnitude(Round roundingCode, bool sign)
    {
        const long magnitudeMap = 0x0003421000043210L;
        int index = (signBitOf(sign) << 3) | (int)roundingCode;
        int shift = index << 2;
        return (Round)((magnitudeMap >> shift) & 0xF);
    }

    public static bool roundingOverflowsToInfinity(Round rounding, bool sign)
    {
        const int table = 0x21033;
        int shift = ((int)rounding << 2) + signBitOf(sign);
        return ((table >> shift) & 1) != 0;
    }

    public static bool roundingUnderflowsToZero(Round rounding, bool sign)
    {
        const int table = 0x12333;
        int shift = ((int)rounding << 2) + signBitOf(sign);
        return ((table >> shift) & 1) != 0;
    }

    public static d128 finalize_128_ctxnull(bool sign, int qExpIn, U128 coeffIn, Residue residueIn, Round rounding, context? ctxnull)
    {
        // Fast path: EXACT residue and already in valid decimal128 range.
        if (residueIn == Residue.EXACT)
        {
            if (isCanonical34_128(qExpIn, coeffIn))
            {
                return d128.d128Pack(sign, qExpIn, coeffIn.dw0, coeffIn.dw1);
            }
            if (isZero_bool_128(coeffIn.dw0, coeffIn.dw1))
            {
                return d128.d128_zero(sign, qExpIn);
            }
        }
        if (isZero_bool_128(coeffIn.dw0, coeffIn.dw1))
        {
            return finalizeZero_ctxnull(sign, qExpIn, residueIn, rounding, ctxnull);
        }
        return finalize_128_nonTrivial_ctxnull(sign, qExpIn, coeffIn, residueIn, rounding, ctxnull);
    }

    public static d128 finalizeAddSubFnz_128_ctxnull(bool sign, int qExpIn, U128 coeffIn, Residue residueIn, Round rounding, context? ctxnull)
    {
        verify("", qExpIn >= -6176);
        verify("", cmp_int_128x128_pow10(coeffIn.dw0, coeffIn.dw1, 35) < 0);
        if (isZero_bool_128(coeffIn.dw0, coeffIn.dw1))
        {
            return finalizeZero_ctxnull(sign, qExpIn, residueIn, rounding, ctxnull);
        }
        long coeff0 = coeffIn.dw0;
        long coeff1 = coeffIn.dw1;
        int qExp = qExpIn;
        Residue res = residueIn;
        if (cmp_int_128x128_pow10(coeff0, coeff1, 34) >= 0)
        {
            quot128Residue qr = div_128_pow10_q128res(coeffIn, 1);
            coeff0 = qr.quotDw0;
            coeff1 = qr.quotDw1;
            res = residueMerge(qr.residue, res);
            qExp += 1;
        }
        return roundAndPack_128_ctxnull(sign, qExp, coeff0, coeff1, res, rounding, ctxnull);
    }

    public static d128 finalizeSwampedFnz_128_ctxnull(bool sign, int qExpIn, U128 coeffIn, Residue residueIn, Round rounding, context? ctxnull)
    {
        verify("", qExpIn >= -6176 && qExpIn <= 6111);
        verify("", !isZero_bool_128(coeffIn.dw0, coeffIn.dw1));
        verify("", cmp_int_128x128_pow10(coeffIn.dw0, coeffIn.dw1, 34) < 0);
        verify("", residueIn != Residue.EXACT);
        long coeff0 = coeffIn.dw0;
        long coeff1 = coeffIn.dw1;
        int qExp = qExpIn;
        bool isOdd = (coeff0 & 1) != 0;
        if (needsRoundUp(rounding, sign, isOdd, residueIn))
        {
            U128 incremented = add_128_128x128(coeff0, coeff1, 1, 0);
            coeff0 = incremented.dw0;
            coeff1 = incremented.dw1;
            if (cmp_int_128x128_pow10(coeff0, coeff1, 34) == 0)
            {
                coeff0 = pow10_128_dw0(33);
                coeff1 = pow10_128_dw1(33);
                qExp += 1;
                if (qExp > 6111)
                {
                    return finalizeOverflow_ctxnull(sign, rounding, ctxnull);
                }
            }
        }
        d128 z = d128.decimalFNZ_64x64(sign, qExp, coeff0, coeff1);
        if (ctxnull != null)
        {
            return context.ctxSignalInexact_ctxnull(ctxnull, z);
        }
        return z;
    }

    public static d128 finalize_128_quiet(bool sign, int qExpIn, U128 coeffIn, Residue residueIn)
    {
        if (residueIn == Residue.EXACT)
        {
            if (isCanonical34_128(qExpIn, coeffIn))
            {
                return d128.d128Pack(sign, qExpIn, coeffIn.dw0, coeffIn.dw1);
            }
            if (isZero_bool_128(coeffIn.dw0, coeffIn.dw1))
            {
                return d128.d128_zero(sign, qExpIn);
            }
        }
        if (isZero_bool_128(coeffIn.dw0, coeffIn.dw1))
        {
            return finalizeZero_quiet(sign, qExpIn, residueIn);
        }
        return finalize_128_nonTrivial_ctxnull(sign, qExpIn, coeffIn, residueIn, Round.ROUND_TIES_TO_EVEN, null);
    }

    private static d128 finalize_128_nonTrivial_ctxnull(bool sign, int qExpIn, U128 coeffIn, Residue residueIn, Round rounding, context? ctxnull)
    {
        int rangeTruncationNeeded = -6176 - qExpIn;
        int precisionTruncationNeeded = Math.Max(digitLen_int_128(coeffIn.dw0, coeffIn.dw1) - 34, 0);
        if (rangeTruncationNeeded > precisionTruncationNeeded)
        {
            return finalizeUnderflowRegion_128_ctxnull(sign, qExpIn, coeffIn, residueIn, rounding, ctxnull);
        }

        Residue totalResidue = residueIn;
        long coeff0 = coeffIn.dw0;
        long coeff1 = coeffIn.dw1;
        int qExp = qExpIn;
        if (precisionTruncationNeeded > 0)
        {
            quot128Residue qr = div_128_pow10_q128res(coeffIn, precisionTruncationNeeded);
            coeff0 = qr.quotDw0;
            coeff1 = qr.quotDw1;
            totalResidue = residueMerge(qr.residue, totalResidue);
            qExp += precisionTruncationNeeded;
            verify("", digitLen_int_128(coeff0, coeff1) == 34);
        }
        verify("", digitLen_int_128(coeff0, coeff1) <= 34);
        return roundAndPack_128_ctxnull(sign, qExp, coeff0, coeff1, totalResidue, rounding, ctxnull);
    }

    private static d128 finalizeZero_ctxnull(bool sign, int qExp, Residue residue, Round rounding, context? ctxnull)
    {
        verify("", qExp <= 6111);
        d128 z;
        bool isOdd = false;
        if (residue != Residue.EXACT && needsRoundUp(rounding, sign, isOdd, residue))
        {
            if (qExp < -6176)
            {
                return finalizeUnderflowRegion_128_ctxnull(sign, qExp, new U128(1), residue, rounding, ctxnull);
            }
            z = d128.decimalFNZ_64x64(sign, qExp, 1, 0);
        }
        else
        {
            z = d128.d128_zero(sign, qExp);
        }
        if (residue != Residue.EXACT && ctxnull != null)
        {
            return context.ctxSignalInexact_ctxnull(ctxnull, z);
        }
        return z;
    }

    public static d128 finalizeOverflow_ctxnull(bool sign, Round rounding, context? ctxnull)
    {
        d128 z;
        if (roundingOverflowsToInfinity(rounding, sign))
        {
            z = d128.d128_infinity(sign);
        }
        else
        {
            z = maxFiniteMagnitude(sign);
        }
        if (ctxnull != null)
        {
            return context.ctxSignalInexactOverflow_ctxnull(ctxnull, z);
        }
        return z;
    }

    private static d128 finalizeUnderflowRegion_128_ctxnull(bool sign, int qExp, U128 coeff, Residue residue, Round rounding, context? ctxnull)
    {
        verify("", qExp < -6176);
        int truncationNeeded = -6176 - qExp;
        int digitLen = digitLen_int_128(coeff.dw0, coeff.dw1);
        if (truncationNeeded > digitLen)
        {
            return finalizeUnderflowFullySwamped(sign, rounding, ctxnull);
        }
        if (truncationNeeded == digitLen)
        {
            Residue scaleResidue = residueFromDecadeWithDigitLen_128(coeff.dw0, coeff.dw1, digitLen);
            Residue totalRes = residueMerge(scaleResidue, residue);
            return finalizeUnderflowExactBoundary_ctxnull(sign, totalRes, rounding, ctxnull);
        }
        verify("", truncationNeeded > 0 && truncationNeeded < digitLen);
        quot128Residue qr = div_128_pow10_q128res(coeff, truncationNeeded);
        Residue totalResidue = residueMerge(qr.residue, residue);
        return finalizeSubnormal_ctxnull(sign, qr.quotDw0, qr.quotDw1, totalResidue, rounding, ctxnull);
    }

    private static d128 finalizeUnderflowRegion_256_ctxnull(bool sign, int qExp, U256 u256, Residue residue, Round rounding, context? ctxnull)
    {
        verify("", qExp < -6176);
        int truncationNeeded = -6176 - qExp;
        int digitLen = digitLen_int_256(u256.dw0, u256.dw1, u256.dw2, u256.dw3);
        if (truncationNeeded > digitLen)
        {
            return finalizeUnderflowFullySwamped(sign, rounding, ctxnull);
        }
        if (truncationNeeded == digitLen)
        {
            Residue scaleResidue = residueFromDecadeWithDigitLen_256(u256, digitLen);
            Residue totalRes = residueMerge(scaleResidue, residue);
            return finalizeUnderflowExactBoundary_ctxnull(sign, totalRes, rounding, ctxnull);
        }
        verify("", truncationNeeded > 0 && truncationNeeded < digitLen);
        quot128Residue qr = div_256_pow10_q128res(u256, truncationNeeded);
        Residue totalResidue = residueMerge(qr.residue, residue);
        return finalizeSubnormal_ctxnull(sign, qr.quotDw0, qr.quotDw1, totalResidue, rounding, ctxnull);
    }

    public static d128 finalizeUnderflowFullySwamped(bool sign, Round rounding, context? ctxnull)
    {
        d128 z;
        if (roundingUnderflowsToZero(rounding, sign))
        {
            z = d128.d128_zero(sign, -6176);
        }
        else
        {
            z = minFiniteMagnitude(sign);
        }
        if (ctxnull != null)
        {
            return context.ctxSignalInexactUnderflow_ctxnull(ctxnull, z);
        }
        return z;
    }

    private static d128 finalizeUnderflowExactBoundary_ctxnull(bool sign, Residue residue, Round rounding, context? ctxnull)
    {
        d128 z;
        bool isOdd = false;
        if (needsRoundUp(rounding, sign, isOdd, residue))
        {
            z = minFiniteMagnitude(sign);
        }
        else
        {
            z = d128.d128_zero(sign, -6176);
        }
        if (ctxnull != null)
        {
            return context.ctxSignalInexactUnderflow_ctxnull(ctxnull, z);
        }
        return z;
    }

    private static d128 finalizeSubnormal_ctxnull(bool sign, long coeffDw0, long coeffDw1, Residue residue, Round rounding, context? ctxnull)
    {
        verify("", digitLen_int_128(coeffDw0, coeffDw1) <= 34);
        long coeffT0 = coeffDw0;
        long coeffT1 = coeffDw1;
        int qExpT = -6176;
        bool isOdd = (coeffT0 & 1) != 0;
        if (residue != Residue.EXACT && needsRoundUp(rounding, sign, isOdd, residue))
        {
            U128 rounded = add_128_128x128(coeffT0, coeffT1, 1, 0);
            coeffT0 = rounded.dw0;
            coeffT1 = rounded.dw1;
            verify("", cmp_int_128x128_pow10(coeffT0, coeffT1, 34) <= 0);
            if (cmp_int_128x128_pow10(coeffT0, coeffT1, 34) == 0)
            {
                coeffT0 = pow10_128_dw0(33);
                coeffT1 = pow10_128_dw1(33);
                qExpT += 1;
            }
        }
        d128 z = d128.decimalFNZ_64x64(sign, qExpT, coeffT0, coeffT1);
        if (residue != Residue.EXACT && ctxnull != null)
        {
            return context.ctxSignalInexactUnderflow_ctxnull(ctxnull, z);
        }
        return z;
    }

    private static d128 roundAndPack_128_ctxnull(bool sign, int qExpIn, long coeffDw0, long coeffDw1, Residue totalResidue, Round rounding, context? ctxnull)
    {
        int qExp = qExpIn;
        long coeff0 = coeffDw0;
        long coeff1 = coeffDw1;
        verify("", digitLen_int_128(coeff0, coeff1) <= 34);
        bool applyRounding = totalResidue != Residue.EXACT;
        bool isOdd = (coeff0 & 1) != 0;
        if (applyRounding && needsRoundUp(rounding, sign, isOdd, totalResidue))
        {
            U128 incremented = add_128_128x128(coeff0, coeff1, 1, 0);
            coeff0 = incremented.dw0;
            coeff1 = incremented.dw1;
            if (cmp_int_128x128_pow10(coeff0, coeff1, 34) == 0)
            {
                coeff0 = pow10_128_dw0(33);
                coeff1 = pow10_128_dw1(33);
                qExp += 1;
            }
        }
        verify("", qExp >= -6176);
        verify("", digitLen_int_128(coeff0, coeff1) <= 34);
        if (qExp > 6111)
        {
            int qExcess = qExp - 6111;
            if (digitLen_int_128(coeff0, coeff1) + qExcess <= 34)
            {
                return finalizeClamping_128(sign, coeff0, coeff1, qExp);
            }
            return finalizeOverflow_ctxnull(sign, rounding, ctxnull);
        }
        d128 z = d128.decimalFNZ_64x64(sign, qExp, coeff0, coeff1);
        if (applyRounding && ctxnull != null)
        {
            return context.ctxSignalInexact_ctxnull(ctxnull, z);
        }
        return z;
    }

    public static bool isCanonical34_128(int qExp, U128 coeff)
    {
        return isLt_pow10_34_bool_128(coeff.dw0, coeff.dw1) && qExp >= -6176 && qExp <= 6111;
    }

    private static d128 finalizeClamping_128(bool sign, long coeffDw0, long coeffDw1, int qExp)
    {
        int qExcess = qExp - 6111;
        verify("", qExcess > 0 && qExcess <= 34 - digitLen_int_128(coeffDw0, coeffDw1));
        U128 coeffScaled = mulPow10_128_128(coeffDw0, coeffDw1, qExcess);
        verify("", digitLen_int_128(coeffScaled.dw0, coeffScaled.dw1) <= 34);
        return d128.decimalFNZ_64x64(sign, 6111, coeffScaled.dw0, coeffScaled.dw1);
    }

    public static d128 finalize_256_ctxnull(bool sign, int qExpIn, U256 u256In, Residue residueIn, Round rounding, context? ctxnull)
    {
        if (isZero_bool_128(u256In.dw2, u256In.dw3))
        {
            return finalize_128_ctxnull(sign, qExpIn, new U128(u256In.lo), residueIn, rounding, ctxnull);
        }
        return finalizeFullWidth_256_ctxnull(sign, qExpIn, u256In, residueIn, rounding, ctxnull);
    }

    private static d128 finalizeFullWidth_256_ctxnull(bool sign, int qExpIn, U256 u256In, Residue residueIn, Round rounding, context? ctxnull)
    {
        verify("", !isZero_bool_128(u256In.dw2, u256In.dw3));
        int rangeTruncationNeeded = -6176 - qExpIn;
        int precisionTruncationNeeded = Math.Max(digitLen_int_256(u256In.dw0, u256In.dw1, u256In.dw2, u256In.dw3) - 34, 0);
        if (rangeTruncationNeeded > precisionTruncationNeeded)
        {
            return finalizeUnderflowRegion_256_ctxnull(sign, qExpIn, u256In, residueIn, rounding, ctxnull);
        }
        verify("", precisionTruncationNeeded >= 5);
        quot128Residue qr = div_256_pow10_q128res(u256In, precisionTruncationNeeded);
        Residue totalResidue = residueMerge(qr.residue, residueIn);
        int qExp = qExpIn + precisionTruncationNeeded;
        verify("", digitLen_int_128(qr.quotDw0, qr.quotDw1) == 34);
        return roundAndPack_128_ctxnull(sign, qExp, qr.quotDw0, qr.quotDw1, totalResidue, rounding, ctxnull);
    }

    private static d128 finalizeZero_quiet(bool sign, int qExp, Residue residue)
    {
        verify("", qExp <= 6111);
        if (residue != Residue.GT_HALF)
        {
            return d128.d128_zero(sign, qExp);
        }
        if (qExp >= -6176)
        {
            return d128.d128Pack(sign, qExp, 1, 0);
        }
        return finalizeUnderflowRegion_128_ctxnull(sign, qExp, new U128(1), residue, Round.ROUND_TIES_TO_EVEN, null);
    }

    // --- magnitude limits ---

    public static d128 maxFiniteMagnitude(bool sign)
    {
        U128 c = sub_128_128x128(pow10_128_dw0(34), pow10_128_dw1(34), 1, 0);
        return d128.decimalFNZ_128(sign, 6111, c.dw0, c.dw1);
    }

    public static d128 minFiniteMagnitude(bool sign)
    {
        return d128.decimalFNZ_64x64(sign, -6176, 1, 0);
    }
}

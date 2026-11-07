// D38 finalize terminals: round a wide coefficient (with residue) to a 38-digit
// D38, round-half-even. Transliterated from the Swift Core D38Finalize.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.DivMagic;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D38;

namespace Decimal128.Internal;

internal static class D38Finalize
{
    public static D38 d38_finalize_128(bool sign, int qExp, U128 u128, Residue residue)
    {
        if (cmp_int_128x128_pow10(u128.dw0, u128.dw1, 38) < 0)
        {
            long roundUp = 0;
            if (residue == Residue.GT_HALF || (residue == Residue.HALF && (u128.dw0 & 1) != 0))
            {
                roundUp = 1;
            }
            U128 rounded = add_128_128x128(u128.dw0, u128.dw1, roundUp, 0);
            if (isZero_bool_128(rounded.dw0, rounded.dw1))
            {
                return D38_ZERO;
            }
            if (cmp_int_128x128_pow10(rounded.dw0, rounded.dw1, 38) < 0)
            {
                return new D38(sign, qExp, rounded.dw0, rounded.dw1);
            }
            verify("", cmp_int_128x128_pow10(rounded.dw0, rounded.dw1, 38) == 0);
            return new D38(sign, qExp + 1, pow10_128_dw0(37), pow10_128_dw1(37));
        }
        // u128 >= U128_POW10_38: scale down by 10, merging residues.
        quot128Residue qr = div1e1_q128res_128_magic(u128.dw0, u128.dw1);
        Residue totalResidue = residueMerge(qr.residue, residue);
        return d38_scaleDownTail(sign, qExp + 1, qr.quotDw0, qr.quotDw1, totalResidue);
    }

    public static D38 d38_finalize_256(bool sign, int qExp, U256 u256, Residue residue)
    {
        if (u256.dw2 == 0 && u256.dw3 == 0)
        {
            return d38_finalize_128(sign, qExp, U128.fromLoHi_128_64x64(u256.dw0, u256.dw1), residue);
        }
        int digitLen = digitLen_int_256(u256.dw0, u256.dw1, u256.dw2, u256.dw3);
        int qDelta = digitLen - 38;
        verify("", qDelta > 0);
        quot128Residue qr = div_256_pow10_q128res(u256, qDelta);
        Residue totalResidue = residueMerge(qr.residue, residue);
        return d38_scaleDownTail(sign, qExp + qDelta, qr.quotDw0, qr.quotDw1, totalResidue);
    }

    private static D38 d38_scaleDownTail(bool sign, int qExp, long u128Dw0, long u128Dw1, Residue residue)
    {
        long roundUp = 0;
        if (residue == Residue.GT_HALF || (residue == Residue.HALF && (u128Dw0 & 1) != 0))
        {
            roundUp = 1;
        }
        U128 candidate = add_128_128x128(u128Dw0, u128Dw1, roundUp, 0);
        if (cmp_int_128x128_pow10(candidate.dw0, candidate.dw1, 38) < 0)
        {
            if (isZero_bool_128(candidate.dw0, candidate.dw1))
            {
                return D38_ZERO;
            }
            return new D38(sign, qExp, candidate.dw0, candidate.dw1);
        }
        verify("", cmp_int_128x128_pow10(candidate.dw0, candidate.dw1, 38) == 0);
        // Round pushed us to == U128_POW10_38: scale down by 10 (exact).
        return new D38(sign, qExp + 1, pow10_128_dw0(37), pow10_128_dw1(37));
    }
}

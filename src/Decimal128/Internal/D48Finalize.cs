// Round a (sign, qExp, coefficient, residue) into a 48-digit D48 (round-half-even): one
// entry over U320 (Swift D48Finalize.swift, Zig d48_finalize.zig), where D38 has
// d38_finalize_128 and d38_finalize_256.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.U320Pow10;
using static Decimal128.Internal.DivPow10RecipMul320;
using static Decimal128.Internal.D48;

namespace Decimal128.Internal;

internal static class D48Finalize
{
    // 10^47 and 10^48 as limb literals (D-4): the carry check and the carry result; every
    // other power of ten is read at its width.
    private const long POW10_47_DW0 = 0x5986_8000_0000_0000L;
    private const long POW10_47_DW1 = unchecked((long)0xB4A0_5BC8_A8A4_DE84UL);
    private const long POW10_47_DW2 = 0x1184_27B3L;
    private const long POW10_48_DW0 = 0x7F41_0000_0000_0000L;
    private const long POW10_48_DW1 = 0x0E43_95D6_9670_B12BL;
    private const long POW10_48_DW2 = 0xAF29_8D05L;

    private static bool roundsHalfEven(Residue residue, U320 coeff)
    {
        return (residue == Residue.GT_HALF) || ((residue == Residue.HALF) && ((coeff.dw0 & 1L) != 0L));
    }

    // Round a < 10^48 coefficient by `residue`; a carry to 10^48 rescales to
    // 10^47 at qExp + 1.
    private static D48 d48_scaleDownTail(bool sign, int qExp, U320 coeff, Residue residue)
    {
        // dw3 = dw4 = 0. The carry check runs only after a round-up (CS-6; Go's Phase 5
        // option A, as Java / Kotlin).
        verify("", U320.cmp_int_320x320(coeff, new U320(POW10_48_DW0, POW10_48_DW1, POW10_48_DW2, 0L, 0L)) < 0);
        long c0 = coeff.dw0, c1 = coeff.dw1, c2 = coeff.dw2;
        if (!roundsHalfEven(residue, coeff))
        {
            if ((c0 | c1 | c2) == 0L)
            {
                return D48_ZERO;
            }
            return new D48(sign, qExp, c0, c1, c2);
        }
        // coeff + 1 over three limbs (coeff < 10^48 < 2^160: no carry out of dw2).
        long r0 = c0 + 1L;
        long r1 = c1 + ((r0 == 0L) ? 1L : 0L);
        long r2 = c2 + (((r0 | r1) == 0L) ? 1L : 0L);
        if ((r0 != POW10_48_DW0) || (r1 != POW10_48_DW1) || (r2 != POW10_48_DW2))
        {
            return new D48(sign, qExp, r0, r1, r2);
        }
        // Round pushed us to == 10^48: scale down by 10 (exact).
        return new D48(sign, qExp + 1, POW10_47_DW0, POW10_47_DW1, POW10_47_DW2);
    }

    // Rounds (sign, qExp, coefficient, residue) into a 48-digit D48
    // (ties-to-even): one entry over U320, where D38 has d38_finalize_128 and
    // _256.
    public static D48 d48_finalize_320(bool sign, int qExp, U320 coeff, Residue residue)
    {
        int digitLen = digitLen_320(coeff);
        if (digitLen <= 48)
        {
            return d48_scaleDownTail(sign, qExp, coeff, residue);
        }
        int qDelta = digitLen - 48;
        // Fast paths for the common drops: products of two 48-digit values have 95-96
        // digits; divide quotients 49.
        quot320Residue qr;
        if (qDelta == 48)
        {
            qr = divPow10_q320res_320_recipmul_48(coeff);
        }
        else if (qDelta == 47)
        {
            qr = divPow10_q320res_320_recipmul_47(coeff);
        }
        else if (qDelta == 1)
        {
            qr = divPow10_q320res_320_recipmul_1(coeff);
        }
        else
        {
            qr = divPow10_q320res(coeff, qDelta);
        }
        Residue totalResidue = residueMerge(qr.residue, residue);
        return d48_scaleDownTail(sign, qExp + qDelta, qr.quot, totalResidue);
    }
}

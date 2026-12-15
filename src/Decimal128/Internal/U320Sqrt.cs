// Exact integer floor square root at 48 digits, written for the D48 sqrt and kept with
// the other U320 primitives (as in decimal128-c) now that D48 is gone (nothing in the
// library uses it now); separate from U256Sqrt's sqrtFloorScaled, which d128_sqrt keeps
// using. Scales the coefficient into a 95-96 digit integer R whose exact floor root is 48
// digits, then classifies the exact remainder. The root is the Newton isqrt_320 kernel
// (U320Isqrt).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.U320Isqrt;

namespace Decimal128.Internal;

internal readonly struct SqrtFloor48
{
    public readonly int resultQExp;
    public readonly U320 s;
    public readonly Residue residue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SqrtFloor48(int resultQExp, U320 s, Residue residue)
    {
        this.resultQExp = resultQExp;
        this.s = s;
        this.residue = residue;
    }
}

internal static class U320Sqrt
{
    // Scales the coefficient into a 95-96 digit integer R whose exact floor root
    // has 48 digits, then classifies the exact remainder. The root is the Newton
    // isqrt_320 kernel.
    public static SqrtFloor48 sqrtFloorScaled48(U192 coeff, int qExp, int digitLen)
    {
        verify("", !coeff.isZero);
        int scaleUp = 96 - digitLen;
        if (((scaleUp - qExp) & 1) != 0) { scaleUp -= 1; }   // keep (scaleUp - qExp) even
        U320 r = mulPow10_320(new U320(coeff), scaleUp);

        U320 s = new U320(isqrt_320(r));                           // exact: s^2 <= R < (s+1)^2
        U320 rem = U320.sub_320_320x320(r, mul_320_192x192(s.u192, s.u192));   // 0 <= rem <= 2s

        // rem == 0 -> exact; rem <= s -> below half; else above half. A HALF tie is
        // impossible: (s+1/2)^2 = s^2+s+1/4 and rem is an integer.
        Residue residue =
            rem.isZero ? Residue.EXACT :
            (U320.cmp_int_320x320(rem, s) <= 0) ? Residue.LT_HALF :
                                                  Residue.GT_HALF;

        int resultQExp = (qExp - scaleUp) >> 1;   // (qExp - scaleUp) is even => exact
        return new SqrtFloor48(resultQExp, s, residue);
    }
}

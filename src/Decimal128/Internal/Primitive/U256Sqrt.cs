// Exact integer floor square root over U256, for the D128 squareRoot (the D48
// sqrt has its own, U320Sqrt). Scales the coefficient to a 75–76 digit integer R (parity
// chosen so (scaleUp − qExp) is even, keeping the exponent halving exact), takes
// its exact floor root s = floor(√R) (always 38 digits), and derives the round
// residue from the exact remainder.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.U256DivMG;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.U256Double;

namespace Decimal128.Internal;

internal struct sqrtFloor
{
    public int resultQExp;
    public U256 s;
    public Residue residue;

    public sqrtFloor(int resultQExp, U256 s, Residue residue)
    {
        this.resultQExp = resultQExp;
        this.s = s;
        this.residue = residue;
    }
}

internal static class U256Sqrt
{
    public static sqrtFloor sqrtFloorScaled(U128 coeff, int qExp, int digitLen)
    {
        int scaleUp = 76 - digitLen;
        if (((scaleUp - qExp) & 1) != 0)
        {
            scaleUp -= 1; // keep (scaleUp - qExp) even
        }
        U256 R = mulPow10_256_128(coeff.dw0, coeff.dw1, scaleUp);

        U256 s = isqrtFloor(R);
        U256 rem = subU(R, sqrU(s)); // exact remainder, 0 <= rem <= 2s

        // rem==0 exact; rem<=s below half; else above half. A HALF tie is impossible.
        Residue res;
        if (rem == U256.zero())
        {
            res = Residue.EXACT;
        }
        else if (!s.CompareTo(rem).Equals(-1)) // rem <= s  => !(s < rem) => s.CompareTo(rem) != -1
        {
            res = Residue.LT_HALF;
        }
        else
        {
            res = Residue.GT_HALF;
        }

        int resultQExp = (qExp - scaleUp) >> 1; // (qExp - scaleUp) even => exact
        return new sqrtFloor(resultQExp, s, res);
    }

    // Exact integer floor square root: returns the unique `s` with
    // `s^2 <= R < (s+1)^2`. Integer Newton -- one unconditional step from the seed
    // makes the iterate an overestimate (the integer-Newton invariant
    // `x >= floor(sqrtR)`), then it descends until it stops decreasing. A
    // bidirectional +/-1 pin makes the exact-floor guarantee independent of any
    // seed/rounding edge case.
    private static U256 isqrtFloor(U256 r)
    {
        U256 one = U256.one();
        U256 seed = u256FromU128(u128FromDouble(Math.Sqrt(u256ToFloorDouble(r))));
        U256 x = (seed.CompareTo(one) < 0) ? one : seed;
        x = shr1U(addU(x, divU(r, x))); // now x >= floor(√R)
        while (true)
        {
            U256 y = shr1U(addU(x, divU(r, x)));
            if (y.CompareTo(x) >= 0) // y >= x
            {
                break;
            }
            x = y;
        }
        while (r.CompareTo(sqrU(x)) < 0) // sqrU(x) > R => R < sqrU(x)
        {
            x = subU(x, one);
        }
        while (r.CompareTo(sqrU(addU(x, one))) >= 0) // sqrU(x+1) <= R => R >= sqrU(x+1)
        {
            x = addU(x, one);
        }
        return x;
    }

    private static U256 u256FromU128(U128 u)
    {
        return new U256(u.dw0, u.dw1, 0, 0);
    }

    private static U256 sqrU(U256 x)
    {
        return mul_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3, x.dw0, x.dw1, x.dw2, x.dw3);
    }

    private static U256 addU(U256 x, U256 y)
    {
        return add_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3, y.dw0, y.dw1, y.dw2, y.dw3);
    }

    private static U256 subU(U256 x, U256 y)
    {
        return sub_256_256x256(x.dw0, x.dw1, x.dw2, x.dw3, y.dw0, y.dw1, y.dw2, y.dw3);
    }

    private static U256 shr1U(U256 x)
    {
        return U256.shr1_256_256(x.dw0, x.dw1, x.dw2, x.dw3);
    }

    // `R / x` where `x = floor(sqrtR)` is <=38 digits < 2^127 -- it always fits U128, so
    // this takes the 256/128 path instead of general 256/256 Knuth. The seed
    // widens a U128 (hi==0) and every iterate stays ~= sqrtR, so the invariant holds.
    private static U256 divU(U256 R, U256 x)
    {
        verify("", isZero_bool_128(x.dw2, x.dw3));
        quot256Rem128 qr = u256DivRem128(R, new U128(x.lo));
        return new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
    }
}

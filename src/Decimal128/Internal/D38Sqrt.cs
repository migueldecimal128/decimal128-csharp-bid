// Correctly-rounded square root in the 38-digit D38 domain, used by the ln/log10
// Padé argument reduction. Transliterated from the Swift Core D38Sqrt.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U256Sqrt;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38Finalize;

namespace Decimal128.Internal;

internal static class D38Sqrt
{
    public static D38 d38_sqrt(D38 x)
    {
        if (d38_isZero(x))
        {
            // sqrt(+0) = +0 with halved exponent; internal domain has no signed zero.
            return new D38(false, d38_qExp(x) >> 1, 0, 0);
        }
        verify("", !d38_signFlag(x));

        // Shared exact-integer floor-root core; D38 finalizes at 38 digits.
        sqrtFloor f = sqrtFloorScaled(d38_u128(x), d38_qExp(x), d38_digitLen(x));
        return d38_finalize_256(false, f.resultQExp, f.s, f.residue);
    }
}

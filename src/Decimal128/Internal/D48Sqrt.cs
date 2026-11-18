// D48 square root (round-half-even) via the exact scaled integer floor root (Swift
// D48Sqrt.swift, Zig d48_sqrt.zig).

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D48;
using static Decimal128.Internal.D48Finalize;
using static Decimal128.Internal.U320Sqrt;

namespace Decimal128.Internal;

internal static class D48Sqrt
{
    // D48 square root (ties-to-even) via the exact scaled integer floor root.
    public static D48 d48_sqrt(D48 x)
    {
        if (d48_isZero(x))
        {
            // sqrt(+-0) = +0 with halved exponent; the internal domain has no -0.
            return d48_fromSignQExp_160(false, d48_qExp(x) >> 1, U192.zero);
        }
        verify("", !d48_signFlag(x));
        SqrtFloor48 f = sqrtFloorScaled48(d48_u160(x), d48_qExp(x), d48_digitLen(x));
        return d48_finalize_320(false, f.resultQExp, f.s, f.residue);
    }
}

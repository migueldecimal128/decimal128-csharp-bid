// Magnitude comparison over D48: -1 / 0 / +1 (Swift D48Compare.swift, Zig
// d48_compare.zig).
//
// One deliberate difference from d38_cmpMag (D48ZigPrototypeWorkOrder.md Phase 1): D38
// aligns by multiplying the larger-exponent coefficient up, which needs the exponent gap
// to fit the wide type. D48 first compares scientific exponents (exact for nonzero
// values), so any gap is safe; alignment then needs at most 47 extra digits.

using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.D48;

namespace Decimal128.Internal;

internal static class D48Compare
{
    // Magnitude comparison over D48: -1 / 0 / +1.
    //
    // One deliberate difference from d38_cmpMag: D38 aligns by multiplying the
    // larger-exponent coefficient up, which needs the exponent gap to fit the wide
    // type. D48 first compares scientific
    // exponents (exact for nonzero values), so any gap is safe; alignment then
    // needs at most 47 extra digits.
    public static int d48_cmpMag(D48 x, D48 y)
    {
        bool xZero = d48_isZero(x);
        bool yZero = d48_isZero(y);
        if (xZero || yZero)
        {
            return (xZero ? 0 : 1) - (yZero ? 0 : 1);
        }
        int xs = d48_sciExp(x);
        int ys = d48_sciExp(y);
        if (xs != ys)
        {
            return (xs > ys) ? 1 : -1;
        }
        // Same leading-digit position: |qDelta| = |digitLen difference| <= 47.
        int qDelta = d48_qExp(x) - d48_qExp(y);
        if (qDelta >= 0)
        {
            return U320.cmp_int_320x320(mulPow10_320(d48_u320(x), qDelta), d48_u320(y));
        }
        return U320.cmp_int_320x320(d48_u320(x), mulPow10_320(d48_u320(y), -qDelta));
    }
}

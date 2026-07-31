// D38 division (38-digit round-half-even, no flags), used by the Padé kernels.
// Transliterated from the Swift Core D38Div.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.U256Div;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D38;
using static Decimal128.Internal.D38Finalize;

namespace Decimal128.Internal;

internal static class D38Div
{
    public static D38 d38_divide(D38 x, D38 y)
    {
        verify("", !d38_isZero(y));
        if (d38_isZero(x))
        {
            return D38_ZERO;
        }
        bool zSign = d38_signFlag(x) != d38_signFlag(y);
        int digitLenDelta = d38_digitLen(x) - d38_digitLen(y);
        int numeratorScale = 38 - digitLenDelta;
        verify("", numeratorScale > 0);

        // Scale x's coefficient up so the quotient carries a full 38-39 digits.
        U256 scaledNumerator = mulPow10_256_128(x.coeffLo64, x.coeffHi64, numeratorScale);
        U128 yU128 = d38_u128(y);
        var qr = u256DivRem128(scaledNumerator, yU128);
        U256 quot = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
        Residue residue = residueFromRemainderDivisor_128(qr.remDw0, qr.remDw1, yU128.dw0, yU128.dw1);

        // x/y = quotient * 10^(qExp(x) - qExp(y) - numeratorScale).
        int qExp = d38_qExp(x) - d38_qExp(y) - numeratorScale;
        return d38_finalize_256(zSign, qExp, quot, residue);
    }
}

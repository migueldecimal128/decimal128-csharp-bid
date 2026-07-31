// The 38-digit internal extended-precision decimal type (4 guard digits over
// decimal128), used by the §9 transcendental kernels (exp/ln/log10/pow/pown). A
// bare finite carrier: no infinity/NaN, round-half-even, no flags/rounding mode.
// Transliterated from the Swift Core D38.swift (native-UInt128 sibling).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.D38Finalize;

namespace Decimal128.Internal;

internal readonly struct D38
{
    // Coefficient dword limbs (lo first); qExpAndSignBit packs (qExp << 1 | sign).
    public readonly long coeffLo64;
    public readonly long coeffHi64;
    public readonly int qExpAndSignBit;

    /// Explicit sign + qExp + coefficient dword limbs.
    public D38(bool signFlag, int qExp, long coeffLo64, long coeffHi64)
    {
        this.coeffLo64 = coeffLo64;
        this.coeffHi64 = coeffHi64;
        this.qExpAndSignBit = (qExp << 1) | (signFlag ? 1 : 0);
    }

    /// Raw-limb literal constructor: pre-packed qExpAndSignBit + coefficient limbs
    /// (the compile-time D38 constant/weight-table form).
    public D38(int qExpAndSignBit, long coeffLo64, long coeffHi64)
    {
        this.qExpAndSignBit = qExpAndSignBit;
        this.coeffLo64 = coeffLo64;
        this.coeffHi64 = coeffHi64;
    }

    public static readonly D38 D38_ZERO = new D38(0, 0, 0);

    public static D38 d38_multiply(D38 x, D38 y)
    {
        bool zSign = d38_signFlag(x) != d38_signFlag(y);
        int zExp = d38_qExp(x) + d38_qExp(y);
        U256 u256 = mul_256_128x128(x.coeffLo64, x.coeffHi64, y.coeffLo64, y.coeffHi64);
        return d38_finalize_256(zSign, zExp, u256, Residue.EXACT);
    }

    public static D38 d38_square(D38 x)
    {
        int zExp = d38_qExp(x) + d38_qExp(x);
        U256 u256 = mul_256_128x128(x.coeffLo64, x.coeffHi64, x.coeffLo64, x.coeffHi64);
        return d38_finalize_256(false, zExp, u256, Residue.EXACT);
    }

    public static int d38_qExp(D38 x) => x.qExpAndSignBit >> 1;

    public static int d38_signBit(D38 x) => x.qExpAndSignBit & 1;

    public static bool d38_signFlag(D38 x) => d38_signBit(x) != 0;

    public static bool d38_isZero(D38 x) => isZero_bool_128(x.coeffLo64, x.coeffHi64);

    public static D38 d38_negated(D38 x) => new D38(x.qExpAndSignBit ^ 1, x.coeffLo64, x.coeffHi64);

    public static int d38_digitLen(D38 x) => digitLen_int_128(x.coeffLo64, x.coeffHi64);

    public static U128 d38_u128(D38 x) => U128.fromLoHi_128_64x64(x.coeffLo64, x.coeffHi64);
}

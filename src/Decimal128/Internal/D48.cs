// D48 -- the 48-digit internal extended-precision domain: round-half-even, no flags, no
// rounding modes, finite only, no -0, unbounded exponent; 48 digits, with 96-digit
// (U320) exact intermediates. The coefficient is three dword limbs (lo first, D23;
// < 10^48 < 2^160); qExpAndSignBit packs the signed quantum exponent over the sign
// bit. This file holds the type, its accessors, and multiply/square (which route
// through d48_finalize_320).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.U320Mul;
using static Decimal128.Internal.U320Pow10;
using static Decimal128.Internal.D48Finalize;

namespace Decimal128.Internal;

internal readonly struct D48
{
    // Coefficient as three dword limbs (lo first, D23; < 10^48 < 2^160); qExpAndSignBit
    // packs the signed quantum exponent over the sign bit and comes last (the
    // value-struct field order, CrossPlatformArchitecture.md §4.8, as D38).
    public readonly long coeffDw0;
    public readonly long coeffDw1;
    public readonly long coeffDw2;
    public readonly int qExpAndSignBit;

    // Explicit sign + qExp + coefficient dword limbs (lo first).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public D48(bool signFlag, int qExp, long coeffDw0, long coeffDw1, long coeffDw2)
    {
        this.coeffDw0 = coeffDw0;
        this.coeffDw1 = coeffDw1;
        this.coeffDw2 = coeffDw2;
        this.qExpAndSignBit = (qExp << 1) | (signFlag ? 1 : 0);
    }

    // Raw-limb literal constructor: the pre-packed (qExp << 1 | sign) field first, then
    // the coefficient dwords (the generated constant tables' form).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public D48(int qExpAndSignBit, long coeffDw0, long coeffDw1, long coeffDw2)
    {
        this.qExpAndSignBit = qExpAndSignBit;
        this.coeffDw0 = coeffDw0;
        this.coeffDw1 = coeffDw1;
        this.coeffDw2 = coeffDw2;
    }

    public const int D48_DIGITS = 48;

    public static readonly D48 D48_ZERO = new D48(0, 0L, 0L, 0L);

    // From an explicit sign, qExp, and a coefficient below 10^48 (the value is
    // < 2^160, held as a U192).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static D48 d48_fromSignQExp_160(bool sign, int qExp, U192 coeff)
    {
        return new D48(sign, qExp, coeff.dw0, coeff.dw1, coeff.dw2);
    }

    // From an explicit sign, qExp, and raw coefficient dwords (lo first).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static D48 d48_fromSignQExp_64x64x64(bool sign, int qExp, long dw0, long dw1, long dw2)
    {
        return new D48(sign, qExp, dw0, dw1, dw2);
    }

    // From a packed qExpAndSignBit field and a coefficient below 10^48.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static D48 d48_fromQExpAndSignBit_160(int qExpAndSignBit, U192 coeff)
    {
        return new D48(qExpAndSignBit, coeff.dw0, coeff.dw1, coeff.dw2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int d48_qExp(D48 x)
    {
        return x.qExpAndSignBit >> 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int d48_signBit(D48 x)
    {
        return x.qExpAndSignBit & 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool d48_signFlag(D48 x)
    {
        return d48_signBit(x) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool d48_isZero(D48 x)
    {
        return (x.coeffDw0 | x.coeffDw1 | x.coeffDw2) == 0L;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static D48 d48_negated(D48 x)
    {
        return new D48(x.qExpAndSignBit ^ 1, x.coeffDw0, x.coeffDw1, x.coeffDw2);
    }

    // The coefficient as a U192 / U320 value.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static U192 d48_u160(D48 x)
    {
        return new U192(x.coeffDw0, x.coeffDw1, x.coeffDw2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static U320 d48_u320(D48 x)
    {
        return new U320(x.coeffDw0, x.coeffDw1, x.coeffDw2, 0L, 0L);
    }

    public static int d48_digitLen(D48 x)
    {
        return digitLen_320(d48_u320(x));
    }

    public static int d48_sciExp(D48 x)
    {
        return d48_qExp(x) + d48_digitLen(x) - 1;
    }

    public static D48 d48_multiply(D48 x, D48 y)
    {
        bool zSign = d48_signFlag(x) != d48_signFlag(y);
        int zExp = d48_qExp(x) + d48_qExp(y);
        U320 p = mul_320_192x192(d48_u160(x), d48_u160(y));
        return d48_finalize_320(zSign, zExp, p, Residue.EXACT);
    }

    public static D48 d48_square(D48 x)
    {
        int zExp = d48_qExp(x) + d48_qExp(x);
        U320 p = mul_320_192x192(d48_u160(x), d48_u160(x));
        return d48_finalize_320(false, zExp, p, Residue.EXACT);
    }

    // n as a D48 (exact, qExp 0); |n| is taken as unsigned, so the minimum is
    // safe.
    public static D48 d48_fromInt32(int n)
    {
        ulong mag = (n < 0) ? (ulong)(-(long)n) : (ulong)n;   // |n|, int.MinValue safe
        return new D48(n < 0, 0, (long)mag, 0L, 0L);
    }
}

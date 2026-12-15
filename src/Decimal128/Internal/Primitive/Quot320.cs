// The 320-bit quotient aggregates of the U320 helpers (written for D48; nothing else in
// the library uses them now), stored as dword limbs
// (PrimitiveLayer.md D23) and returned by value (CrossPlatformArchitecture.md Section
// 5). Quot320Residue: a 320-bit quotient with the residue of the discarded digits, for
// the divPow10_q320res_* family. Quot320Rem160: the quotient and remainder (below the
// <= 160-bit divisor) of divRem_320_160_mg.

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

// A 320-bit quotient with the residue of the discarded digits (divPow10_q320res_*).
internal readonly struct quot320Residue
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long quotDw2;
    public readonly long quotDw3;
    public readonly long quotDw4;
    public readonly Residue residue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public quot320Residue(long quotDw0, long quotDw1, long quotDw2, long quotDw3, long quotDw4, Residue residue)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.quotDw4 = quotDw4;
        this.residue = residue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public quot320Residue(U320 quotient, Residue residue)
        : this(quotient.dw0, quotient.dw1, quotient.dw2, quotient.dw3, quotient.dw4, residue)
    {
    }

    public U320 quot
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new U320(quotDw0, quotDw1, quotDw2, quotDw3, quotDw4);
    }
}

// A 320-bit quotient and a remainder below the (<= 160-bit) divisor (divRem_320_160_mg).
internal readonly struct quot320Rem160
{
    public readonly long quotDw0;
    public readonly long quotDw1;
    public readonly long quotDw2;
    public readonly long quotDw3;
    public readonly long quotDw4;
    public readonly long remDw0;
    public readonly long remDw1;
    public readonly long remDw2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public quot320Rem160(long quotDw0, long quotDw1, long quotDw2, long quotDw3, long quotDw4,
                         long remDw0, long remDw1, long remDw2)
    {
        this.quotDw0 = quotDw0;
        this.quotDw1 = quotDw1;
        this.quotDw2 = quotDw2;
        this.quotDw3 = quotDw3;
        this.quotDw4 = quotDw4;
        this.remDw0 = remDw0;
        this.remDw1 = remDw1;
        this.remDw2 = remDw2;
    }

    public U320 quot
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new U320(quotDw0, quotDw1, quotDw2, quotDw3, quotDw4);
    }

    public U192 rem
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new U192(remDw0, remDw1, remDw2);
    }
}

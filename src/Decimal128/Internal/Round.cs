using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;

namespace Decimal128.Internal;

// Round enumerates the five IEEE 754-2019 rounding directions in the core.
// Internal tables depend on this exact ordering (§6.4).
internal enum Round : int
{
    ROUND_TIES_TO_EVEN    = 0,
    ROUND_TIES_TO_AWAY    = 1,
    ROUND_TOWARD_ZERO     = 2,
    ROUND_TOWARD_POSITIVE = 3,
    ROUND_TOWARD_NEGATIVE = 4
}

// The rounding rules over Round (Swift's free functions in Round.swift). A C# enum
// cannot hold methods, so they live in this companion class.
internal static class RoundOps
{
    private const long ulpBiasMap = 0b0_00000000_00001110_00000000_00001100_00001000L;
    public static bool needsRoundUp(Round rounding, bool sign, bool isOdd, Residue residue)
    {
        return ulpBias(forMagnitude(rounding, sign), isOdd, residue) != 0;
    }

    private static long ulpBias(Round roundingCode, bool isOdd, Residue residue)
    {
        verify("", ((int)residue & ~3) == 0);
        long biasMapEvenOdd = ulpBiasMap | (boolToInt64(isOdd) << 2);
        int bitIndex = ((int)roundingCode << 3) + (int)residue;
        return (biasMapEvenOdd >> bitIndex) & 1;
    }

    public static Round forMagnitude(Round roundingCode, bool sign)
    {
        const long magnitudeMap = 0x0003421000043210L;
        int index = (signBitOf(sign) << 3) | (int)roundingCode;
        int shift = index << 2;
        return (Round)((magnitudeMap >> shift) & 0xF);
    }

    public static bool roundingOverflowsToInfinity(Round rounding, bool sign)
    {
        const int table = 0x21033;
        int shift = ((int)rounding << 2) + signBitOf(sign);
        return ((table >> shift) & 1) != 0;
    }

    public static bool roundingUnderflowsToZero(Round rounding, bool sign)
    {
        const int table = 0x12333;
        int shift = ((int)rounding << 2) + signBitOf(sign);
        return ((table >> shift) & 1) != 0;
    }
}

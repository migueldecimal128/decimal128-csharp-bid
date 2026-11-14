// D128NonComputational (moved from d128 to match the reference file layout).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.d128;

namespace Decimal128.Internal;

internal static class D128NonComputational
{
    public static d128 d128_negate(d128 x)
    {
        return new d128(x.bidLo64, x.bidHi64 ^ (1L << 63));
    }

    public static d128 d128_abs(d128 x)
    {
        return new d128(x.bidLo64, x.bidHi64 & ~(1L << 63));
    }

    public static d128 d128_copy(d128 x) => x;

    public static d128 d128_copySign(d128 x, d128 signDonor)
    {
        const long signBit = 1L << 63;
        return new d128(x.bidLo64, (x.bidHi64 & ~signBit) | (signDonor.bidHi64 & signBit));
    }
}

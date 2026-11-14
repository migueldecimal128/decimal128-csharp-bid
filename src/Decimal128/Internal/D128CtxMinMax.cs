// D128CtxMinMax (moved from D128MinMax to match the reference file layout).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D128TotalOrder;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128MinMax;

namespace Decimal128.Internal;

internal static class D128CtxMinMax
{
    public static d128 d128_minimum_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_minimum(x, y);
    }

    public static d128 d128_maximum_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_maximum(x, y);
    }

    public static d128 d128_minimumNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_minimumNumber(x, y);
    }

    public static d128 d128_maximumNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_maximumNumber(x, y);
    }

    public static d128 d128_minimumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_minimumMagnitude(x, y);
    }

    public static d128 d128_maximumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_maximumMagnitude(x, y);
    }

    public static d128 d128_minimumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_minimumMagnitudeNumber(x, y);
    }

    public static d128 d128_maximumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128_maximumMagnitudeNumber(x, y);
    }

}

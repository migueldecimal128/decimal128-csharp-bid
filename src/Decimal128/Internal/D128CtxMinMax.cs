// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Context-aware IEEE 754-2019 Section 5.3.1 min/max. The quiet forms (d128_minimum,
// d128_maximum, ...) raise no flags. The _ctx forms add flag observability: they check
// the inputs before dispatching to the quiet form and record invalidOperation on ctx
// when either operand is a signaling NaN, then return the quiet form's result (a
// quieted NaN per IEEE).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D128TotalOrder;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128MinMax;

namespace Decimal128.Internal;

internal static class D128CtxMinMax
{
    internal static d128 d128_minimum_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_minimum(x, y);
    }

    internal static d128 d128_maximum_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_maximum(x, y);
    }

    internal static d128 d128_minimumNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_minimumNumber(x, y);
    }

    internal static d128 d128_maximumNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_maximumNumber(x, y);
    }

    internal static d128 d128_minimumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_minimumMagnitude(x, y);
    }

    internal static d128 d128_maximumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_maximumMagnitude(x, y);
    }

    internal static d128 d128_minimumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_minimumMagnitudeNumber(x, y);
    }

    internal static d128 d128_maximumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSignaling(x) || d128.d128_isSignaling(y))
        {
            ctx.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return d128_maximumMagnitudeNumber(x, y);
    }

}

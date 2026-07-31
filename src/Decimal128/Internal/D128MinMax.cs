// IEEE 754-2019 §5.3.1 minimum / maximum operations.
// Eight variants from three orthogonal axes:
//   - min vs max
//   - numeric vs not (numeric: NaN treated as missing operand)
//   - magnitude vs not (compare |x| vs |y|; numeric value used to break ties)
// On magnitude ties, the numeric-value comparison determines the result
// (e.g. minimumMagnitude(-3, +3) returns -3). On numeric-value ties between
// distinct cohorts or signed zeros, totalOrder breaks the tie.
// These quiet free functions are value-only (flag-free even on signaling NaN);
// flag observability is provided by the _ctx forms.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D128TotalOrder;
using static Decimal128.Internal.CompareMag;

namespace Decimal128.Internal;

internal static class D128MinMax
{
    // Op encoding (matches the sibling ports).
    public const int maxMask = 1;
    public const int magMask = 2;
    public const int numMask = 4;

    public const int minOp       = 0;
    public const int maxOp       = maxMask;
    public const int minMagOp    = magMask;
    public const int maxMagOp    = maxMask | magMask;
    public const int minNumOp    = numMask;
    public const int maxNumOp    = maxMask | numMask;
    public const int minMagNumOp = magMask | numMask;
    public const int maxMagNumOp = maxMask | magMask | numMask;

    public static d128 d128_minimum(d128 x, d128 y) => minMaxImpl(x, y, minOp);

    public static d128 d128_maximum(d128 x, d128 y) => minMaxImpl(x, y, maxOp);

    public static d128 d128_minimumNumber(d128 x, d128 y) => minMaxImpl(x, y, minNumOp);

    public static d128 d128_maximumNumber(d128 x, d128 y) => minMaxImpl(x, y, maxNumOp);

    public static d128 d128_minimumMagnitude(d128 x, d128 y) => minMaxImpl(x, y, minMagOp);

    public static d128 d128_maximumMagnitude(d128 x, d128 y) => minMaxImpl(x, y, maxMagOp);

    public static d128 d128_minimumMagnitudeNumber(d128 x, d128 y) => minMaxImpl(x, y, minMagNumOp);

    public static d128 d128_maximumMagnitudeNumber(d128 x, d128 y) => minMaxImpl(x, y, maxMagNumOp);

    private static d128 minMaxImpl(d128 x, d128 y, int op)
    {
        // Classify at entry (work order §2): min/max return an operand, so the
        // returned bits must be the canonical encoding; the zero-cohort quantum
        // tiebreak also reads qExp.
        x = d128.d128_canonicalized(x);
        y = d128.d128_canonicalized(y);
        if (!d128.d128_isNAN(x) && !d128.d128_isNAN(y))
        {
            return minMaxNonNaN(x, y, op);
        }
        return minMaxNaN(x, y, op);
    }

    private static d128 minMaxNonNaN(d128 x, d128 y, int op)
    {
        int cmp;
        if ((op & magMask) != 0)
        {
            cmp = compareNumericMagnitude(x, y);
        }
        else
        {
            cmp = compareNumericSigned(x, y);
        }
        if (cmp == 0)
        {
            cmp = d128_compareTotal(x, y);
        }
        // cmp >= 0 means x >= y. For max we want x; for min we want y.
        bool pickX = (cmp >= 0) == ((op & maxMask) != 0);
        return pickX ? x : y;
    }

    private static d128 minMaxNaN(d128 x, d128 y, int op)
    {
        verify("", d128.d128_isNAN(x) || d128.d128_isNAN(y));
        if ((op & numMask) != 0)
        {
            // numeric variant: NaN treated as a missing operand.
            if (!d128.d128_isNAN(x))
            {
                return x;
            }
            if (!d128.d128_isNAN(y))
            {
                return y;
            }
            // both NaN: fall through to propagation
        }
        return propagateNAN(x, y);
    }

    private static d128 propagateNAN(d128 x, d128 y)
    {
        verify("", d128.d128_isNAN(x) || d128.d128_isNAN(y));
        if (d128.d128_isSNAN(x))
        {
            return d128.d128_quieted(x);
        }
        if (d128.d128_isSNAN(y))
        {
            return d128.d128_quieted(y);
        }
        if (d128.d128_isNAN(x))
        {
            return d128.d128_quieted(x);
        }
        return d128.d128_quieted(y);
    }

    private static int compareNumericSigned(d128 x, d128 y)
    {
        verify("", !d128.d128_isNAN(x) && !d128.d128_isNAN(y));
        if (d128.bothFinite(x, y))
        {
            if (d128.d128_isZER(x) && d128.d128_isZER(y))
            {
                return 0;
            }
            if (d128.d128_isZER(x))
            {
                if (d128.d128_signFlag(y))
                {
                    return 1;
                }
                return -1;
            }
            if (d128.d128_isZER(y))
            {
                if (d128.d128_signFlag(x))
                {
                    return -1;
                }
                return 1;
            }
            // both FNZ
            bool xSignFlag = d128.d128_signFlag(x);
            if (xSignFlag != d128.d128_signFlag(y))
            {
                if (xSignFlag)
                {
                    return -1;
                }
                return 1;
            }
            int cmpMag = cmpMagFnzFnz(x, y);
            if (xSignFlag)
            {
                return -cmpMag;
            }
            return cmpMag;
        }
        // at least one INF
        if (d128.d128_isINF(x) && d128.d128_isINF(y))
        {
            if (d128.d128_signFlag(x) == d128.d128_signFlag(y))
            {
                return 0;
            }
            if (d128.d128_signFlag(x))
            {
                return -1;
            }
            return 1;
        }
        if (d128.d128_isINF(x))
        {
            if (d128.d128_signFlag(x))
            {
                return -1;
            }
            return 1;
        }
        if (d128.d128_signFlag(y))
        {
            return 1;
        }
        return -1;
    }

    private static int compareNumericMagnitude(d128 x, d128 y)
    {
        verify("", !d128.d128_isNAN(x) && !d128.d128_isNAN(y));
        if (d128.d128_isFNZ(x) && d128.d128_isFNZ(y))
        {
            return cmpMagFnzFnz(x, y);
        }
        int xInf = d128.d128_isINF(x) ? 1 : 0;
        int yInf = d128.d128_isINF(y) ? 1 : 0;
        int xZer = d128.d128_isZER(x) ? 1 : 0;
        int yZer = d128.d128_isZER(y) ? 1 : 0;
        return (xInf - yInf) | (yZer - xZer);
    }

    private static void minMaxSignalSNaN(d128 x, d128 y, context ctx)
    {
        if (d128.d128_isSNAN(x) || d128.d128_isSNAN(y))
        {
            ctx.flags.set(Exception754.INVALID_OPERATION);
        }
    }

    public static d128 d128_minimum_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_minimum(x, y);
    }

    public static d128 d128_maximum_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_maximum(x, y);
    }

    public static d128 d128_minimumNumber_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_minimumNumber(x, y);
    }

    public static d128 d128_maximumNumber_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_maximumNumber(x, y);
    }

    public static d128 d128_minimumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_minimumMagnitude(x, y);
    }

    public static d128 d128_maximumMagnitude_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_maximumMagnitude(x, y);
    }

    public static d128 d128_minimumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_minimumMagnitudeNumber(x, y);
    }

    public static d128 d128_maximumMagnitudeNumber_ctx(d128 x, d128 y, context ctx)
    {
        minMaxSignalSNaN(x, y, ctx);
        return d128_maximumMagnitudeNumber(x, y);
    }
}

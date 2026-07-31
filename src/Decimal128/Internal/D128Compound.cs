// IEEE 754-2019 §9.2 compound(x, n) = (1+x)^n for x >= -1 and integer n. Form
// t = 1+x, reject x < -1, then delegate to pown(t, n). x = -1 (t = 0) and the
// special classes are handled directly; a zero result carries the preferred
// exponent floor(n*min(0, Q(x))). Transliterated from the Swift Core
// D128Compound.swift.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.D128Pown;

namespace Decimal128.Internal;

internal static class D128Compound
{
    private static readonly d128 D128_COMPOUND_ONE = d128.d128_fromInt64(1);

    // --- ladder ---
    public static d128 d128_compound_tte(d128 x, int n) => d128_compound_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    public static d128 d128_compound_rnd(d128 x, int n, Round rnd) => d128_compound_rnd_ctxnull(x, n, rnd, null);
    public static d128 d128_compound_ctx(d128 x, int n, context ctx) => d128_compound_rnd_ctxnull(x, n, ctx.round, ctx);

    public static d128 d128_compound_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            if (d128.d128_isZER(x))
            {
                return d128.d128_fromInt64(1);                    // (1 ± 0)^n = 1
            }
            return compoundFNZ(x, n, rounding, ctxnull);
        }
        if (d128.d128_isNAN(x))
        {
            // compound(x, 0) is 1 for a quiet NaN (IEEE 754-2019 §9.2).
            if (n == 0 && d128.d128_isQNAN(x))
            {
                return d128.d128_fromInt64(1);
            }
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        verify("", d128.d128_isINF(x));
        if (d128.d128_signFlag(x))
        {
            // -inf is below -1 -> invalid (even for n == 0).
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_COMPOUND_X_LT_NEG_ONE);
        }
        if (n > 0) { return d128.D128_POS_INFINITY; }           // (1 + inf)^(n>0) = +inf
        if (n == 0) { return d128.d128_fromInt64(1); }            // compound(+inf, 0) = 1
        return d128.d128_zero(false, 0);                        // n < 0 -> +0
    }

    private static d128 compoundFNZ(d128 x, int n, Round rounding, context? ctxnull)
    {
        // t = 1 + x.
        d128 t = d128_add_rnd_ctxnull(D128_COMPOUND_ONE, x, rounding, ctxnull);
        if (d128.d128_signFlag(t) && !d128.d128_isZER(t))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_COMPOUND_X_LT_NEG_ONE);   // x < -1
        }
        if (n == 0)
        {
            return d128.d128_fromInt64(1);
        }
        if (d128.d128_isZER(t))
        {
            // x = -1 exactly.
            if (n < 0)
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, false);    // +inf
            }
            // n > 0 -> +0 with the preferred exponent floor(n*min(0, Q(x))).
            int nCapped = System.Math.Min(n, 10000);              // keep the product inside int
            return d128.d128_zero(false, nCapped * System.Math.Min(0, d128.d128_qExp(x)));
        }
        d128 result = d128_pown_rnd_ctxnull(t, n, rounding, ctxnull);
        if (d128.d128_isZER(result))
        {
            long absN = ((long)n < 0) ? -(long)n : (long)n;
            int qPreferred = (int)System.Math.Max(System.Math.Min(absN * (long)System.Math.Min(0, d128.d128_qExp(x)), 6111L), -6176L);
            return d128.d128_zero(false, qPreferred);
        }
        return result;
    }
}

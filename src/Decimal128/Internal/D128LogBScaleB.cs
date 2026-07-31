// IEEE 754-2019 §5.3.3 logB and scaleB.
// logB(x) returns the adjusted (scientific) exponent of x as a D128. scaleB(x,n)
// returns x × 10^n, rounded within ctx. Both treat infinities and NaNs per the
// standard; logB(±0) signals divisionByZero.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128LogBScaleB
{
    // d128_logB_ctxnull returns logB(x): finite non-zero → D128 of its sciExp; ±0 → −∞ and
    // signals divisionByZero; ±∞ → +∞; qNaN propagates; sNaN signals invalid.
    public static d128 d128_logB_ctxnull(d128 x, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isZER(x))
        {
            return ctxSignalDivByZero_ctxnull(ctxnull, true);
        }
        if (d128.d128_isFNZ(x))
        {
            return d128.d128_fromInt64(d128.d128_sciExp(x));
        }
        if (d128.d128_isINF(x))
        {
            return d128.D128_POS_INFINITY;
        }
        // NaN: qNaN propagates, sNaN signals invalid_operation.
        return ctxNanOperand1_ctxnull(ctxnull, x);
    }

    // d128_isSameQuantum reports whether x and other share the same quantum (the
    // same encoded exponent qExp), per IEEE 754-2019 §5.7.3 — regardless of value.
    // It is quiet: two infinities share a quantum; a NaN shares one only with
    // another NaN; no flags are ever raised (sNaN does not signal here).
    public static bool d128_isSameQuantum(d128 x, d128 other)
    {
        // Classify at entry (work order §2): sameQuantum compares encoded
        // exponents of the data the operands represent.
        x = d128.d128_canonicalized(x);
        other = d128.d128_canonicalized(other);
        if (d128.d128_isFIN(x))
        {
            return d128.d128_isFIN(other) && d128.d128_qExp(x) == d128.d128_qExp(other);
        }
        if (d128.d128_isINF(x))
        {
            return d128.d128_isINF(other);
        }
        return d128.d128_isNAN(other);
    }

    // d128_quantumInt_ctxnull returns the encoded exponent qExp of a finite x; for a
    // non-finite x it signals invalidOperation and returns the int sentinel
    // int.MinValue.
    public static int d128_quantumInt_ctxnull(d128 x, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            return d128.d128_qExp(x);
        }
        _ = ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_QUANTUM_OF_NON_FINITE);
        return int.MinValue;
    }

    // d128_scaleB_ctxnull returns x × 10^pow10Delta, rounded as needed within ctx.
    // Infinities pass through unchanged; sNaNs signal invalid_operation.
    public static d128 d128_scaleB_ctxnull(d128 x, int pow10Delta, context? ctxnull)
    {
        x = d128.d128_canonicalized(x); // classify at entry (work order §2)
        if (d128.d128_isFIN(x))
        {
            int pow10DeltaCapped = Math.Max(Math.Min(pow10Delta, 100_000), -100_000);
            int qNew = d128.d128_qExp(x) + pow10DeltaCapped;
            Round rounding = Round.ROUND_TIES_TO_EVEN;
            if (ctxnull != null)
            {
                rounding = ctxnull.round;
            }
            return finalize_128_ctxnull(d128.d128_signFlag(x), qNew, d128.d128_u128(x), Residue.EXACT, rounding, ctxnull);
        }
        if (d128.d128_isINF(x))
        {
            return x;
        }
        return ctxNanOperand1_ctxnull(ctxnull, x);
    }
}

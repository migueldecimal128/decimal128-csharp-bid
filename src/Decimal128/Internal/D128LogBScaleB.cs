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
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;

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
        _ = ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_QUANTUM_OF_NON_FINITE, x);
        return int.MinValue;
    }

    // _rnd_ctxnull is the canonical body; _tte/_rnd/_ctx forward into it — same
    // factoring as d128_divide_* (D128ArithDiv). quantize is the sole rounding op
    // with a _rnd form; non-rounding neighbours (scaleB/logB/…) keep bare _ctxnull.
    public static d128 d128_quantize_tte(d128 x, d128 y) => d128_quantize_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_quantize_rnd(d128 x, d128 y, Round rnd) => d128_quantize_rnd_ctxnull(x, y, rnd, null);

    public static d128 d128_quantize_ctx(d128 x, d128 y, context ctx) => d128_quantize_rnd_ctxnull(x, y, ctx.round, ctx);

    public static d128 d128_quantize_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Classify at entry (work order §2): the target quantum is y's encoded
        // exponent, and x's coefficient is read directly below.
        x = d128.d128_canonicalized(x);
        y = d128.d128_canonicalized(y);
        if (d128.d128_isNAN(x) || d128.d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        bool xInf = d128.d128_isINF(x);
        bool yInf = d128.d128_isINF(y);
        if (xInf || yInf)
        {
            if (xInf && yInf)
            {
                return d128.d128_infinity(d128.d128_signFlag(x));
            }
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_QUANTIZE_EXACTLY_ONE_OPERAND_IS_INFINITE, d128.D128_QNAN0);
        }

        // Both operands finite. The result takes its sign from x and its exponent
        // from y; only the coefficient is recomputed.
        bool sign = d128.d128_signFlag(x);
        int qTarget = d128.d128_qExp(y);
        U128 coeff = d128.d128_u128(x);

        // Zero has no significant digits: representable at any exponent, exactly.
        if (isZero_bool_128(coeff.dw0, coeff.dw1))
        {
            return d128.d128_zero(sign, qTarget);
        }

        int delta = d128.d128_qExp(x) - qTarget;
        if (delta == 0)
        {
            return x;
        }
        if (delta > 0)
        {
            // Finer quantum: append delta zeros. Exact, unless the coefficient
            // would exceed 34 digits — which GDAS / IEEE 754 make invalid.
            if (digitLen_int_128(coeff.dw0, coeff.dw1) + delta > 34)
            {
                return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_QUANTIZE_RESULT_WOULD_EXCEED_PRECISION, d128.D128_QNAN0);
            }
            U128 scaled = mulPow10_128_128(coeff.dw0, coeff.dw1, delta);
            return finalize_128_ctxnull(sign, qTarget, scaled, Residue.EXACT, rounding, ctxnull);
        }
        // Coarser quantum: drop -delta low digits, rounding via finalize (which
        // raises inexact when the discarded digits are non-zero).
        quot128Residue qr = div_128_pow10_checked_q128res(coeff, -delta);
        U128 reduced = U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        return finalize_128_ctxnull(sign, qTarget, reduced, qr.residue, rounding, ctxnull);
    }
}

// IEEE 754-2019 Section 5.3.3 logB and scaleB, Section 5.7.3 sameQuantum, the
// quantum-exponent query, and Section 5.3.2 quantize. logB(x) returns the adjusted
// (scientific) exponent of x as a D128 and signals divisionByZero on a zero; scaleB(x,
// n) returns x * 10^n. quantize is the one operation here with the _tte / _rnd / _ctx
// / _rnd_ctxnull ladder.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128LogBScaleB
{
    // Returns `logB(x)` -- the adjusted (scientific) exponent as a `D128`,
    // following IEEE 754-2019 Section 5.3.3.
    //
    // | Input           | Result                                    |
    // |-----------------|-------------------------------------------|
    // | finite non-zero | `D128.from(sciExp)`                 |
    // | +/-0              | -inf, signals `divisionByZero`              |
    // | +/-inf              | +inf                                        |
    // | qNaN            | NaN (propagates, no flag)                 |
    // | sNaN            | NaN, signals `invalidOperation`           |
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

    // Returns `n * 10^qExp`: n is the signed coefficient and qExp the quantum
    // exponent, as a Parquet or SQL DECIMAL(p, s) value gives them with qExp = -s.
    // Every int64 fits in the 34-digit coefficient, so a qExp in -6176..6111 packs
    // the two fields exactly, keeping qExp as the quantum, and signals nothing. A
    // qExp outside that range gives `scaleB(n, qExp)`: the value rounded in ctx's
    // rounding direction (ties to even when ctxnull is null), with overflow,
    // underflow and inexact signaled as scaleB signals them. A zero n gives +0,
    // never -0. The BID packing puts the sign at bit 127 and the biased exponent
    // qExp + 6176 at bits 126..113, as d128_fromInt64 does at exponent 0.
    public static d128 d128_fromInt64QExp_ctxnull(long n, int qExp, context? ctxnull)
    {
        // Unsigned arithmetic, so long.MinValue gives the magnitude 2^63.
        ulong mask = unchecked((ulong)(n >> 63));
        ulong magnitude = unchecked(((ulong)n ^ mask) - mask);
        ulong signBit = mask & (1UL << 63);
        if (qExp >= -6176 && qExp <= 6111)
        {
            return new d128(unchecked((long)magnitude), unchecked((long)(signBit | ((ulong)(qExp + 6176) << 49))));
        }
        return d128_scaleB_ctxnull(new d128(unchecked((long)magnitude), unchecked((long)(signBit | (6176UL << 49)))), qExp, ctxnull);
    }

    // Returns `x * 10^pow10Delta`, rounded as needed within `ctx`.
    //
    // Equivalent to IEEE 754-2019 Section 5.3.3 `scaleB`.
    //
    // Infinities pass through unchanged; sNaNs signal `invalid_operation`.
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
            if (rounding == Round.ROUND_05_UP)
            {
                // Cold route: toward zero, then fix the last digit (Round05Up.cs).
                context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
                d128 t = finalize_128_ctxnull(d128.d128_signFlag(x), qNew, d128.d128_u128(x), Residue.EXACT, Round.ROUND_TOWARD_ZERO, tz);
                return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
            }
            return finalize_128_ctxnull(d128.d128_signFlag(x), qNew, d128.d128_u128(x), Residue.EXACT, rounding, ctxnull);
        }
        if (d128.d128_isINF(x))
        {
            return x;
        }
        return ctxNanOperand1_ctxnull(ctxnull, x);
    }

    // Returns `true` if `x` and `other` share the same *quantum* (same
    // encoded exponent `qExp`), per IEEE 754-2019 Section 5.7.3.
    //
    // Two values have the same quantum when their exponents are identical
    // after encoding, regardless of whether their numerical values are
    // equal. For non-finite values: two infinities share a quantum; a NaN
    // shares a quantum only with another NaN.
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

    // The quantum (encoded exponent) of a finite x. A non-finite x signals
    // invalidOperation and returns the minimum integer as a sentinel.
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

    // Returns `x` rescaled to the quantum (encoded exponent) of `y`, per
    // IEEE 754-2019 Section 5.3.2 `quantize`.
    //
    // The numerical value of `x` is rounded -- under `ctx`'s rounding -- to the
    // exponent of `y`, keeping the sign of `x`. Moving to a *finer* quantum
    // (`qExp(y) < qExp(x)`) appends zeros and is always exact; moving to
    // a *coarser* quantum rounds and may signal `inexact`.
    //
    // | Inputs                          | Result                              |
    // |---------------------------------|-------------------------------------|
    // | both finite, fits in 34 digits  | value of `x` at `qExp(y)`           |
    // | both finite, needs > 34 digits  | NaN, signals `invalidOperation`     |
    // | both +/-inf                         | +/-inf with the sign of `x`             |
    // | exactly one +/-inf                  | NaN, signals `invalidOperation`     |
    // | any NaN                         | propagated NaN (sNaN => invalid)     |
    //
    // `quantize` never signals `overflow` or `underflow`: the target exponent
    // comes from a valid operand, and the coefficient either shrinks (coarser)
    // or is checked against precision up front (finer).
    //
    // `_rnd_ctxnull` is the canonical body (rounding as a value, sink optional);
    // the `_tte` / `_rnd` / `_ctx` rungs below forward into it -- the same factoring
    // as `d128_divide_*` (D128ArithDiv). `quantize` is the sole rounding op with a
    // `_rnd` form; the non-rounding neighbours (scaleB/logB/...) keep bare `_ctxnull`.
    public static d128 d128_quantize_tte(d128 x, d128 y)
    {
        return d128_quantize_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }

    public static d128 d128_quantize_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_quantize_rnd_ctxnull(x, y, rnd, null);
    }

    public static d128 d128_quantize_ctx(d128 x, d128 y, context ctx)
    {
        return d128_quantize_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // quantize(x, y): x rescaled to the quantum (encoded exponent) of y, keeping
    // x's sign (IEEE 754-2019 Section 5.3.2). The general body.
    public static d128 d128_quantize_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_quantize_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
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

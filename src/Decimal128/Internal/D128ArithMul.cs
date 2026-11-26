// IEEE 754 multiply and square. `d128_multiply_rnd_ctxnull` is the general body; the
// `_tte` (bare), `_rnd`, and `_ctx` forms are thin specializations of it (rounding/ctx
// folded in). Fast/slow split (as in add): the fast entry carries the cheap 64x64
// compact-product guard inline and tail-calls the slow entry
// `d128_multiply_slow_rnd_ctxnull` for every other case. The slow entry does the full
// 128x128->256 product (with its own fits-in-112 early-out before finalize), plus the
// FNZ and non-finite cases. Square's fast entry carries an x^2-specialized guard and
// tail-calls the same slow entry.
//
// In C#: the fast entry is AggressiveInlining, so it collapses into the caller; the
// slow entry is NoInlining. The fast entry gates on both exponents lying in the
// fast-path window, not on their sum (CSharpBidMigrationWorkOrder.md Section 3.2).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128ArithMul
{
    // The wide-product line below the proof gates. Precondition (every caller
    // establishes it): both operands finite and canonical.
    // No MethodImpl attribute — small enough that RyuJIT decides placement.
    private static d128 mulFiniteCanonical_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        U256 prod = mulProduct_256(d128_coeffLo64(x), xHi49, d128_coeffLo64(y), yHi49);
        bool prodSignFlag = d128_signFlag(x) != d128_signFlag(y);
        int prodQExp = d128_qExp(x) + d128_qExp(y);
        // Secondary fast return: coefficients too wide for the 64×64 guard, but
        // the full product still fits in 112 bits canonical -> skip finalize.
        // The slow path serves all quanta, so this keeps the full exponent-sum
        // range check (no window); the gates above carry the classification.
        if (ushr_64_64(xHi49 + yHi49, 48) == 0 &&
            prodQExp >= -6176 && prodQExp <= 6111 &&
            (prod.dw3 | prod.dw2) == 0 && ushr_64_64(prod.dw1, 48) == 0)
        {
            U128 lo = new U128(prod.lo);
            return d128Pack(prodSignFlag, prodQExp, lo.dw0, lo.dw1);
        }
        // Reuse the product already computed above (no recompute) and round.
        return finalize_256_ctxnull(prodSignFlag, prodQExp, prod, Residue.EXACT, rounding, ctxnull);
    }

    // Cold handler for the specials gate: every IEEE special and every Case B
    // pattern. The classifier lives here (this arm and mulLargeCoeff are
    // d128_canonicalized's homes on the multiply path). A Case B operand
    // canonicalizes to a finite zero, so a pair that is finite after
    // classification re-enters the finite line directly — never the public
    // entry, whose window gate would send an out-of-window quantum straight
    // back here.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 mulSpecials_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (bothFinite(x, y))
        {
            return mulFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isINF(x) || d128_isINF(y));
        if ((d128_isINF(x) && d128_isZER(y)) || (d128_isINF(y) && d128_isZER(x)))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
        }
        return d128_infinity(d128_signFlag(x) != d128_signFlag(y));
    }

    // Fold-fail arm, mirror of addLargeCoeff: finite Case A with a coefficient
    // ≥ 2^112 on either side. The exact compare disambiguates the fold's
    // conservative fail set — oversized (≥ 10^34) reads as zero at its encoded
    // quantum, the canonical top of the 34-digit range passes through — then
    // rejoins the finite line directly (re-entering would re-trip the fold).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 mulLargeCoeff_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            x = d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            y = d128_zero(d128_signFlag(y), d128_qExpFinite(y));
        }
        return mulFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    public static d128 d128_multiply_tte(d128 x, d128 y)
    {
        return d128_multiply_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }

    public static d128 d128_multiply_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_multiply_rnd_ctxnull(x, y, rnd, null);
    }

    public static d128 d128_multiply_ctx(d128 x, d128 y, context ctx)
    {
        return d128_multiply_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Fast entry: both coefficients fit in 64 bits, both exponents are inside the
    // fast-path window, and the 64*64 product fits in 112 bits (a canonical
    // coefficient): returns directly, no rounding, no flags. Every other case
    // tail-calls the out-of-line d128_multiply_slow_rnd_ctxnull.
    public static d128 d128_multiply_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // The window (work order Section 3.2) replaces the exponent-sum range check --
        // with both operands in-window the product exponent is always representable --
        // and excludes every special with no separate classification term. Out-of-window
        // quanta route slow by design.
        long windowOr = d128_qExpWindowOffset(d128_qExpAndSignBit(x)) |
            d128_qExpWindowOffset(d128_qExpAndSignBit(y));
        if (((d128_coeffHiBits(x) | d128_coeffHiBits(y)) | ushr_64_64(windowOr, 12)) == 0)
        {
            int prodQExp = d128_qExp(x) + d128_qExp(y);
            bool prodSignFlag = d128_signFlag(x) != d128_signFlag(y);
            U128 prod = mul_128_64x64(d128_coeffLo64(x), d128_coeffLo64(y));
            if (ushr_64_64(prod.dw1, 48) == 0)
            {
                return d128Pack(prodSignFlag, prodQExp, prod.dw0, prod.dw1);
            }
        }
        return d128_multiply_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Slow entry: the wide 128*128->256 product (with its own fits-in-112
    // early-out before finalize), plus the zero and non-finite cases. Kept out of
    // line so the fast entry stays small; square's fast entry also tail-calls
    // it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_multiply_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Proof-gated like add's (see d128_add_slow_rnd_ctxnull): the specials gate
        // (isSpecialTerm on either sae -- every IEEE special and every Case B pattern)
        // and the per-operand magnitude fold (hi49 < 2^48 => coefficient < 2^112 < 10^34
        // => canonical) route the non-canonical and non-finite traffic to cold handlers,
        // so the wide-product line runs on proven finite canonical operands: no
        // d128_canonicalized calls, no bothFinite test, and no 256-bit product computed
        // for operands that turn out to be specials. x == y (square) makes both gate
        // terms test one operand.
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_isSpecialTerm(xSae) | d128_isSpecialTerm(ySae)) != 0)
        {
            return mulSpecials_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if (ushr_64_64(xHi49 | yHi49, 48) != 0)
        {
            return mulLargeCoeff_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        return mulFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    public static d128 d128_square_tte(d128 x)
    {
        return d128_square_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }

    public static d128 d128_square_rnd(d128 x, Round rnd)
    {
        return d128_square_rnd_ctxnull(x, rnd, null);
    }

    public static d128 d128_square_ctx(d128 x, context ctx)
    {
        return d128_square_rnd_ctxnull(x, ctx.round, ctx);
    }

    // Square: x*x. The fast entry carries a square-specialized compact guard (one
    // operand to check; the sign is always non-negative) and tail-calls the
    // multiply slow entry for everything else.
    public static d128 d128_square_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        // See d128_multiply_rnd_ctxnull: single-operand window gate — in-window
        // x makes 2·qExp always representable and excludes specials.
        if ((d128_coeffHiBits(x) | ushr_64_64(d128_qExpWindowOffset(d128_qExpAndSignBit(x)), 12)) == 0)
        {
            int xQ = d128_qExp(x);
            int prodQExp = xQ + xQ;
            U128 prod = mul_128_64x64(d128_coeffLo64(x), d128_coeffLo64(x));
            if (ushr_64_64(prod.dw1, 48) == 0)
            {
                return d128Pack(false, prodQExp, prod.dw0, prod.dw1); // a square is always non-negative
            }
        }
        return d128_multiply_slow_rnd_ctxnull(x, x, rounding, ctxnull);
    }

    // Full 128×128->256 coefficient product, dispatching to the narrower 128×64
    // kernel when one operand fits in 64 bits (high half zero). On the multiply
    // bands at most one operand can exceed 64 bits (two >64-bit operands imply a
    // >38-digit product = XP, still handled here), so this halves the partial-
    // product count for the common wide×narrow case. The returned U256 is
    // bit-identical to mul_256_128x128 for every input — a pure dispatch, no
    // behavioral change.
    private static U256 mulProduct_256(long xLo, long xHi, long yLo, long yHi)
    {
        if (yHi == 0)
        {
            return mul_256_128x64(U128Arith.fromLoHi_128_64x64(xLo, xHi), (ulong)yLo);
        }
        if (xHi == 0)
        {
            return mul_256_128x64(U128Arith.fromLoHi_128_64x64(yLo, yHi), (ulong)xLo);
        }
        return mul_256_128x128(xLo, xHi, yLo, yHi);
    }
}

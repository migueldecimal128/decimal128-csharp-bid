// Multiply and square. The compact 64×64 hot path lives inline in
// every other case tail-calls the out-of-line cold body
// d128_multiply_slow_rnd_ctxnull (NoInlining). The bare _tte / _rnd / _ctx forms
// are thin inline specializations that all share the compact fast path. Square's
// fast entry carries an x²-specialized guard and tail-calls the same cold body.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.context;

namespace Decimal128.Internal;

internal static class D128ArithMul
{
    // Fast entry: both coefficients fit in 64 bits, both exponents inside the
    // fast-path window, and the 64×64 product fits in 112 bits (canonical
    // significand) -> return inline, no rounding, no flags. Otherwise tail-call
    // the cold body. The window (work order §3.2) replaces the exponent-sum
    // range check — with both operands in-window the product exponent is always
    // representable — and excludes every special with no separate
    // classification term. Out-of-window quanta route slow by design.
    public static d128 d128_multiply_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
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

    // Cold entry: wide 128×128->256 product (with its own fits-in-112 early-out
    // before finalize), plus the FNZ and non-finite cases. Also called by
    // square's fast entry.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_multiply_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Classify at entry (work order §2) — before the wide product, so a
        // treat-as-zero operand multiplies as the zero it represents.
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        U256 prod = mulProduct_256(d128_coeffLo64(x), xHi49, d128_coeffLo64(y), yHi49);
        long hi49Sum = xHi49 + yHi49;
        bool prodSignFlag = d128_signFlag(x) != d128_signFlag(y);
        if (bothFinite(x, y))
        {
            // qExp extraction sits behind the finiteness test — the naive
            // extract is garbage for specials (d128_qExp verifies isFIN).
            int prodQExp = d128_qExp(x) + d128_qExp(y);
            // Secondary fast return: coefficients too wide for the 64×64 guard,
            // but the full product still fits in 112 bits canonical -> skip
            // finalize. The slow path serves all quanta, so this keeps the full
            // exponent-sum range check (no window); bothFinite above carries
            // the classification.
            if (ushr_64_64(hi49Sum, 48) == 0 &&
                prodQExp >= -6176 && prodQExp <= 6111 &&
                (prod.dw3 | prod.dw2) == 0 && ushr_64_64(prod.dw1, 48) == 0)
            {
                U128 lo = new U128(prod.lo);
                return d128Pack(prodSignFlag, prodQExp, lo.dw0, lo.dw1);
            }
            // Reuse the product already computed above (no recompute) and round.
            return finalize_256_ctxnull(prodSignFlag, prodQExp, prod, Residue.EXACT, rounding, ctxnull);
        }
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isINF(x) || d128_isINF(y));
        if ((d128_isINF(x) && d128_isZER(y)) || (d128_isINF(y) && d128_isZER(x)))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_MUL_ZERO_BY_INFINITY);
        }
        return d128_infinity(prodSignFlag);
    }

    public static d128 d128_multiply_tte(d128 x, d128 y) => d128_multiply_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_multiply_rnd(d128 x, d128 y, Round rnd) => d128_multiply_rnd_ctxnull(x, y, rnd, null);

    public static d128 d128_multiply_ctx(d128 x, d128 y, context ctx) => d128_multiply_rnd_ctxnull(x, y, ctx.round, ctx);

    // Square: x*x. The fast entry carries an x²-specialized compact guard (single
    // operand check, sign always non-negative) and tail-calls the shared multiply
    // cold body for everything else.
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

    public static d128 d128_square_tte(d128 x) => d128_square_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_square_rnd(d128 x, Round rnd) => d128_square_rnd_ctxnull(x, rnd, null);

    public static d128 d128_square_ctx(d128 x, context ctx) => d128_square_rnd_ctxnull(x, ctx.round, ctx);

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
            return mul_256_128x64(U128.fromLoHi_128_64x64(xLo, xHi), (ulong)yLo);
        }
        if (xHi == 0)
        {
            return mul_256_128x64(U128.fromLoHi_128_64x64(yLo, yHi), (ulong)xLo);
        }
        return mul_256_128x128(xLo, xHi, yLo, yHi);
    }
}

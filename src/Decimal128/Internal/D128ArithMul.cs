// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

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
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Round05Up;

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
        return finalize_256_ctxnull(prodSignFlag, prodQExp, prod, Residue.RESIDUE_EXACT, rounding, ctxnull);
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
        if (d128_bothFinite(x, y))
        {
            return mulFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isInfinite(x) || d128_isInfinite(y));
        if ((d128_isInfinite(x) && d128_isZero(y)) || (d128_isInfinite(y) && d128_isZero(x)))
        {
            return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MUL_ZERO_BY_INFINITY, d128.D128_QNAN0);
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

    // The ties-to-even multiply without a context: the compact product of the general
    // fast entry (this port's exponent window), then d128_multiply_slow_tte.
    internal static d128 d128_multiply_tte(d128 x, d128 y)
    {
        // decimal128-c-bid's shape: the product first, then three tests folded into one
        // branch (both coefficients one word, the product below 2^112, both quanta in
        // the window), with the sign XORed in place. The window (work order Section
        // 3.2) replaces the exponent-sum range check -- with both operands in-window
        // the product exponent is always representable -- and excludes every special
        // with no separate classification term. Out-of-window quanta route slow by
        // design.
        long xh = x.bidHi64, yh = y.bidHi64;
        ulong prodHi = mul64((ulong)x.bidLo64, (ulong)y.bidLo64, out ulong prodLo);
        long windowOr = d128_qExpWindowOffset(ushr_64_64(xh, 49)) | d128_qExpWindowOffset(ushr_64_64(yh, 49));
        if ((((ulong)(xh | yh) << 15) | (prodHi >> 48) | ((ulong)windowOr >> 12)) == 0)
        {
            long bExp = ((xh >> 49) & 0x3FFF) + ((yh >> 49) & 0x3FFF) - 6176;
            return new d128((long)prodLo, (bExp << 49) | ((xh ^ yh) & (1L << 63)) | (long)prodHi);
        }
        return d128_multiply_slow_tte(x, y);
    }

    // d128_multiply_slow_tte is the ties-to-even multiply without a context past the
    // compact product (d128_multiply_tte), in one frame: the 128x128 product and its
    // rounding. The general rounding (finalize_256_ctxnull: a digit count, a reciprocal
    // division that classifies the discarded digits as a residue, then roundAndPack)
    // serves every rounding mode and the context flags; ties to even without a context
    // needs neither. Half of the divisor is added first, so the rounded quotient is the
    // truncated one, and a tie is exactly a zero remainder, whose quotient is made even.
    // Anything that is not a plain finite result in range (a special operand, an exponent
    // that overflows or reaches the subnormal range) goes to
    // d128_multiply_slow_rnd_ctxnull, which gives the same value there and handles those.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_multiply_slow_tte(d128 x, d128 y)
    {
        // Only plain canonical finite operands take the kernel.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y))
        {
            return d128_multiply_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        long xh = x.bidHi64, yh = y.bidHi64;
        long signBit = (xh ^ yh) & (1L << 63); // the product's sign, at bit 63
        // The product's biased exponent: negative below the format's range, until the
        // rounding raises it.
        int bExp = (int)((xh >> 49) & 0x3FFF) + (int)((yh >> 49) & 0x3FFF) - 6176;

        // The product, four words.
        ulong x0 = (ulong)x.bidLo64, x1 = (ulong)(xh & TTE_HI49);
        ulong y0 = (ulong)y.bidLo64, y1 = (ulong)(yh & TTE_HI49);
        ulong g00 = mul64(x0, y0, out ulong p0);
        ulong g01 = mul64(x0, y1, out ulong f01);
        ulong g10 = mul64(x1, y0, out ulong f10);
        ulong g11 = mul64(x1, y1, out ulong f11);
        ulong p1 = add64(g00, f01, 0, out ulong k1);
        p1 = add64(p1, f10, 0, out ulong k2);
        ulong p2 = add64(g01, g10, k1, out k1);
        p2 = add64(p2, f11, k2, out k2);
        ulong p3 = g11 + k1 + k2;

        // The digits of p, by the bit length and a borrow compare.
        int j = digitLen_u256(p0, p1, p2, p3) - 34;
        if (j <= 0)
        {
            // Fewer than 35 digits: exact.
            if (bExp < 0 || bExp > 12287)
            {
                return d128_multiply_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
            }
            return canonical_tte((long)p0, ((long)bExp << 49) | signBit | (long)p1);
        }
        if (bExp + j < 0)
        {
            // The subnormal range removes more digits than the precision does.
            return d128_multiply_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }

        // Biased by half of d = 10^j.
        ulong d0 = p10lo(j), d1 = p10hi(j);
        p0 = add64(p0, (d0 >> 1) | (d1 << 63), 0, out ulong c);
        p1 = add64(p1, d1 >> 1, c, out c);
        p2 = add64(p2, 0, c, out c);
        p3 += c;

        // a = floor(p / 2^s), below 2^127.
        int s = recip10_128_s(j & 63);
        ulong w0 = (s >= 64) ? p1 : p0;
        ulong w1 = (s >= 64) ? p2 : p1;
        ulong w2 = (s >= 64) ? p3 : p2;
        int sh = s & 63;
        ulong a0 = (w0 >> sh) | shl64(w1, 64 - sh);
        ulong a1 = (w1 >> sh) | shl64(w2, 64 - sh);

        // qe = floor(a * m / 2^128).
        ulong m0 = recip10_128_m((j << 1) & 127);
        ulong m1 = recip10_128_m(((j << 1) | 1) & 127);
        ulong h00 = mul64(a0, m0, out _);
        ulong h01 = mul64(a0, m1, out ulong l01);
        ulong h10 = mul64(a1, m0, out ulong l10);
        ulong h11 = mul64(a1, m1, out ulong l11);
        ulong mid = add64(h00, l01, 0, out ulong c1);
        add64(mid, l10, 0, out ulong c2);
        ulong q0 = add64(h01, h10, c1, out c1);
        q0 = add64(q0, l11, c2, out c2);
        ulong q1 = h11 + c1 + c2;

        // r = p - qe * d, exact in 128 bits; one correction when r >= d.
        ulong rh = mul64(q0, d0, out ulong rl);
        rh += q0 * d1 + q1 * d0;
        rl = sub64(p0, rl, 0, out c);
        rh = sub64(p1, rh, c, out _);
        sub64(rl, d0, 0, out ulong lt);
        sub64(rh, d1, lt, out lt);
        ulong ge = lt ^ 1; // 1 when r >= d
        q0 = add64(q0, ge, 0, out c);
        q1 += c;
        rl = sub64(rl, d0 & (0 - ge), 0, out c);
        rh = sub64(rh, d1 & (0 - ge), c, out _);
        if ((rl | rh) == 0)
        {
            q0 &= ~1UL; // a tie: the even neighbour
        }

        int exp = bExp + j;
        if (q0 == p10lo(34) && q1 == p10hi(34))
        {
            // Rounded up to 10^34: one digit too many.
            q0 = p10lo(33);
            q1 = p10hi(33);
            exp = exp + 1;
        }
        if (exp > 12287)
        {
            return d128_multiply_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        return canonical_tte((long)q0, ((long)exp << 49) | signBit | (long)q1);
    }

    internal static d128 d128_multiply_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_multiply_rnd_ctxnull(x, y, rnd, null);
    }

    internal static d128 d128_multiply_ctx(d128 x, d128 y, context ctx)
    {
        return d128_multiply_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Fast entry: both coefficients fit in 64 bits, both exponents are inside the
    // fast-path window, and the 64*64 product fits in 112 bits (a canonical
    // coefficient): returns directly, no rounding, no flags. Every other case
    // tail-calls the out-of-line d128_multiply_slow_rnd_ctxnull.
    internal static d128 d128_multiply_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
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
        if (rounding == Round.ROUND_TIES_TO_EVEN && ctxnull == null)
        {
            // A caller whose rounding direction is a variable: ties to even without a
            // context takes d128_multiply_tte's wide product. The test above is
            // d128_multiply_tte's own, so it need not be repeated.
            return d128_multiply_slow_tte(x, y);
        }
        if (rounding == Round.ROUND_05_UP)
        {
            // Checked here, not in the slow entry, so that entry stays as it was.
            return d128_multiply05Up_ctxnull(x, y, ctxnull);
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
        // d128_canonicalized calls, no d128_bothFinite test, and no 256-bit product computed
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

    internal static d128 d128_square_tte(d128 x)
    {
        return d128_square_rnd_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null);
    }

    internal static d128 d128_square_rnd(d128 x, Round rnd)
    {
        return d128_square_rnd_ctxnull(x, rnd, null);
    }

    internal static d128 d128_square_ctx(d128 x, context ctx)
    {
        return d128_square_rnd_ctxnull(x, ctx.round, ctx);
    }

    // Square: x*x. The fast entry carries a square-specialized compact guard (one
    // operand to check; the sign is always non-negative) and tail-calls the
    // multiply slow entry for everything else.
    internal static d128 d128_square_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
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
        if (rounding == Round.ROUND_05_UP)
        {
            // Checked here, not in the slow entry, so that entry stays as it was.
            return d128_multiply05Up_ctxnull(x, x, ctxnull);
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

    // The round-05up route for multiply (Round05Up.cs): toward zero, then fix the last
    // digit.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_multiply05Up_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
        d128 t = d128_multiply_slow_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
        return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
    }
}

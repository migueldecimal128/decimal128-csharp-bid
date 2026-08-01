// Subtract. The general body (d128_subtract_rnd_ctxnull) underlies the
// _tte/_rnd/_ctx forms. Aligned same-exponent subtracts take a flag-free fast
// path; otherwise subtract negates y and delegates to add's FNZ×FNZ helper
// (subtract(x,y) = add(x, negate(y)) for the aligned magnitude-add subcase).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.CompareMag;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D128ArithAdd;

namespace Decimal128.Internal;

internal static class D128ArithSub
{
    // Fast entry: same exponent with a magnitude add/subtract that fits in 112
    // bits (and is non-zero) returns inline; every other case tail-calls slow.
    public static d128 d128_subtract_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        long hi49Sum = xHi49 + yHi49;
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        // Sign-masked gate: unlike signs are welcome (they take the magnitude-add
        // arm). isSpecialTerm carries the finiteness guarantee representation-
        // independently; it covers y because the masked equality shares the
        // exponent bits, and it reads no sign bit, which the masked equality
        // does not constrain.
        if ((d128_saeExpOnly(xSae ^ ySae) | ushr_64_64(hi49Sum, 48) | d128_isSpecialTerm(xSae)) == 0)
        {
            if (xSae != ySae)
            {
                // Opposite sign at equal qExp is a magnitude add: add y's
                // coefficient straight onto x's full stored word (x's sae rides
                // along untouched).
                U128 coeffSum = add_128_128x128(d128_rawLo64(x), d128_rawHi64(x), d128_rawLo64(y), yHi49);
                return new d128(coeffSum.dw0, coeffSum.dw1);
            }
            diff128Swap ds = subAbs_d128swap_128x128(d128_rawLo64(x), xHi49, d128_rawLo64(y), yHi49);
            if (!isZero_bool_128(ds.diffDw0, ds.diffDw1))
            {
                long resultSae = d128_saeFlipSign(xSae, ds.swap);
                return d128FromQExpSignBit(resultSae, ds.diffDw0, ds.diffDw1);
            }
        }
        return d128_subtract_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Cold entry, proof-gated like add's (see d128_add_slow_rnd_ctxnull): the
    // specials and per-operand magnitude-fold gates route every non-canonical
    // and special pattern to the cold handlers, so the finite line runs on
    // proven-canonical operands with no classifier call — negate y and rejoin
    // add's finite ladder (subtraction(x,y) = addition(x, −y) exactly; NaN,
    // the one exception, never reaches the finite line). The aligned leftovers
    // the fast entry didn't consume (zero-diff, aligned magnitude-add
    // overflow) fall through the kernels' shift-0 arm correctly, so this rung
    // hoists no aligned arm of its own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 d128_subtract_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_isSpecialTerm(xSae) | d128_isSpecialTerm(ySae)) != 0)
        {
            return subSpecials_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if (ushr_64_64(xHi49 | yHi49, 48) != 0)
        {
            return subLargeCoeff_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        return addFiniteCanonical_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    // Cold handler for the specials gate — sub-specific because NaN
    // propagation must see y VERBATIM (sign and payload; negating first would
    // corrupt exactly the case this handler exists for). Everything else is
    // the negate-then-add identity: canonical specials and the finite zeros a
    // Case B pattern canonicalizes to re-enter through add's public entry,
    // whose own gates cannot re-trip on canonical non-NaN operands this way.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 subSpecials_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isNAN(x) || d128_isNAN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        return d128_add_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    // Fold-fail arm, mirror of addLargeCoeff: exact-compare disambiguation
    // (oversized reads as zero at its encoded quantum), then negate y and
    // rejoin the finite ladder DIRECTLY — never re-enter, a canonical-large
    // operand would re-trip the fold gate forever.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 subLargeCoeff_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            x = d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            y = d128_zero(d128_signFlag(y), d128_qExpFinite(y));
        }
        return addFiniteCanonical_rnd_ctxnull(x, d128_negate(y), rounding, ctxnull);
    }

    public static d128 d128_subtract_tte(d128 x, d128 y) => d128_subtract_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);

    public static d128 d128_subtract_rnd(d128 x, d128 y, Round rnd) => d128_subtract_rnd_ctxnull(x, y, rnd, null);

    public static d128 d128_subtract_ctx(d128 x, d128 y, context ctx) => d128_subtract_rnd_ctxnull(x, y, ctx.round, ctx);
}

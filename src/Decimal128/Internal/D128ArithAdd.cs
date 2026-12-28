// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754 add. `d128_add_rnd_ctxnull` is the general body; the `_tte` (bare), `_rnd`,
// and `_ctx` forms are thin specializations of it (rounding/ctx folded in). Its fast
// entry returns directly, with no rounding and no flags, for the same sign, the same
// exponent and coefficients that each fit in 64 bits; every other case tail-calls
// the out-of-line `d128_add_slow_rnd_ctxnull`. Subtract reaches the shared
// `addFnzFnz_rnd_ctxnull` for its aligned magnitude-add subcase.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.MulPow10;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.Round05Up;

namespace Decimal128.Internal;

internal static class D128ArithAdd
{
    // The finite ladder below the proof gates: zero rules, then the FNZ×FNZ
    // kernels. Precondition (every caller establishes it): finite, canonical.
    // internal — subtract's proof-gated ladder rejoins here with y negated
    // (subtraction(x,y) = addition(x, −y) exactly, once NaN is handled).
    // No MethodImpl attribute — small enough that RyuJIT decides placement.
    internal static d128 addFiniteCanonical_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (isZero_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            if (isZero_bool_128(d128_coeffLo64(y), d128_hi49(y)))
            {
                bool resultSign = (d128_signFlag(x) && d128_signFlag(y)) ||
                    (d128_signFlag(x) != d128_signFlag(y) && rounding == Round.ROUND_TOWARD_NEGATIVE);
                return d128_zero(resultSign, Math.Min(d128_qExp(x), d128_qExp(y)));
            }
            return preferMinimumQExp_exact(y, d128_qExp(x));
        }
        if (isZero_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            return preferMinimumQExp_exact(x, d128_qExp(y));
        }
        return addFnzFnz_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Cold handler for the specials gate: every IEEE special and every Case B
    // pattern. The classifier lives HERE now — this arm and addLargeCoeff are
    // d128_canonicalized's homes on the add path (work order §2 semantics
    // unchanged: treat-as-zero at the encoded quantum, canonical specials).
    // A Case B operand canonicalizes to a FINITE zero, so a (Case B, finite)
    // pair comes out fully finite and must run the real add — re-entering
    // through the public entry is safe: canonicalized operands cannot re-trip
    // this gate unless they are true specials, which addNonFinite consumed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 addSpecials_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        x = d128_canonicalized(x);
        y = d128_canonicalized(y);
        if (d128_isNotFinite(x) || d128_isNotFinite(y))
        {
            return addNonFinite_rnd_ctxnull(x, y, ctxnull);
        }
        return d128_add_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Fold-fail arm: finite Case A with a coefficient ≥ 2^112 on either side.
    // Disambiguates with the exact canonical test: oversized (≥ 10^34) reads
    // as zero at its encoded quantum (IEEE 754-2019 §3.5.2 treat-as-zero);
    // the canonical top of the 34-digit range passes through untouched. Must
    // NOT re-enter d128_add — a canonical-large operand would re-trip the fold
    // gate forever — so it rejoins the finite ladder directly. P-max traffic
    // lives here: the detour past the gates is two compares, then the same
    // kernels as always.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 addLargeCoeff_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(x), d128_hi49(x)))
        {
            x = d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (!isLt_pow10_34_bool_128(d128_coeffLo64(y), d128_hi49(y)))
        {
            y = d128_zero(d128_signFlag(y), d128_qExpFinite(y));
        }
        return addFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // The ties-to-even add without a context: the general fast entry's one-word sum, then
    // d128_add_slow_tte.
    internal static d128 d128_add_tte(d128 x, d128 y)
    {
        // One test: (xHi ^ yHi) | xHi << 15 == 0 holds exactly when the high words
        // are equal (same sign and exponent field) and hold no coefficient bits.
        // isSpecialTerm on x alone covers y, whose high word is x's. The term is
        // load-bearing: specials carry small coefficients (canonical Inf/NaN0
        // have coefficient bits 0), so the coefficient test cannot exclude them.
        long xHi = d128_rawHi64(x);
        if (((xHi ^ d128_rawHi64(y)) | (xHi << 15) | d128_isSpecialTerm(d128_qExpAndSignBit(x))) == 0)
        {
            // The sum is below 2^65, so canonical; its carry goes into x's high
            // word, whose sign and exponent carry through unchanged. One-word
            // arithmetic on longs: the low words carry exactly when the sum is
            // unsigned-below xLo.
            long xLo = d128_rawLo64(x);
            long lo = xLo + d128_rawLo64(y);
            long carry = ((ulong)lo < (ulong)xLo) ? 1L : 0L;
            return new d128(lo, xHi + carry);
        }
        return d128_add_slow_tte(x, y);
    }

    // The ties-to-even add past its first path: the word paths of the shared body
    // addSub_slow_tte, in a frameless leaf. Everything else goes on to d128_add_rest_tte.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_add_slow_tte(d128 x, d128 y)
    {
        return addSub_slow_tte(x, y, false);
    }

    // The ties-to-even add past its word paths, in one frame: the shared body
    // addSub_rest_tte.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_add_rest_tte(d128 x, d128 y)
    {
        return addSub_rest_tte(x, y, false);
    }

    // The ties-to-even add and subtract without a context past their inline first
    // path: the word paths, inlined into d128_add_slow_tte and d128_subtract_slow_tte
    // (decimal128-c e9803e7, csharp 346656a). Go writes the body twice (its inliner stops at cost 80); C#
    // shares it. isSub flips y's sign (x - y = x + (-y)) and picks the subtract slow entry;
    // both callers pass a constant.
    //
    // Every path here takes plain canonical finite operands (d128_isFiniteCanonical). The test is
    // load-bearing: canonical Inf and NaN0 hold no coefficient bits, so the coefficient
    // tests below do not exclude the specials.
    //
    // The word paths take two operands with one-word coefficients (their high words hold
    // no coefficient bits): one exponent (a sum, or a
    // difference chosen by a select), or exponents at most 19 apart. There the operand with
    // the larger exponent is scaled by 10^gap, one 64x64 multiply, and the other added or
    // subtracted: no magnitude comparison and no digit count. The result is at the smaller
    // exponent, the preferred one, so it is exact; one that needs 35 digits or more (it
    // would round) goes on. An exact cancellation is +0, as rounding ties to even gives.
    //
    // Everything else is one tail call to d128_add_rest_tte or d128_subtract_rest_tte, a
    // frame of its own: the word paths need no callee-saved registers, so the slow entries
    // stay frameless leaves and do not pay the general body's register saves. On
    // same-exponent data the word paths are most of the slow-path traffic.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 addSub_slow_tte(d128 x, d128 y, bool isSub)
    {
        // Only plain canonical finite operands take the kernel.
        if (!d128_isFiniteCanonical(x) || !d128_isFiniteCanonical(y))
        {
            return isSub ? D128ArithSub.d128_subtract_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null) : d128_add_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
        }
        const long SIGN = 1L << 63;
        const long EXP_MASK = 0x3FFFL << 49; // the biased exponent field of a high word
        long xh = x.bidHi64;
        long yh = isSub ? (y.bidHi64 ^ SIGN) : y.bidHi64;
        ulong xl = (ulong)x.bidLo64, yl = (ulong)y.bidLo64;
        // One exponent and one sign with one-word coefficients (the sum and its carry) is
        // taken by the inline entry (d128_add_tte, d128_subtract_tte) before this.
        if ((((ulong)(xh | yh)) << 15) == 0)
        {
            // Both coefficients one word.
            if (((xh ^ yh) & EXP_MASK) == 0)
            {
                // One exponent, opposite signs: the difference that did not borrow, chosen
                // by a select (either way about half the time). An exact zero is +0.
                ulong dv = sub64(xl, yl, 0, out ulong bw0);
                if (bw0 != 0)
                {
                    dv = yl - xl;
                }
                long sgn = (xh ^ ((long)bw0 << 63)) & SIGN;
                if (dv == 0)
                {
                    sgn = 0;
                }
                return canonical_tte((long)dv, (xh & ~SIGN) | sgn);
            }
            // a has the larger exponent (the high words less their signs order by it), b the
            // other, whose exponent is the result's. Which one it is goes with the kind of
            // data, so it is a branch.
            bool swap = (xh & ~SIGN) < (yh & ~SIGN);
            ulong al = swap ? yl : xl, bl = swap ? xl : yl;
            long ah = swap ? yh : xh, bh = swap ? xh : yh;
            // A zero a with b not zero: the exact sum is b as it is, whose exponent is the
            // smaller, the preferred one (a zero line plus an amount, as in the tax
            // application). Tested here, where only the gap path pays for it, and not on
            // entry, where every slow add and subtract would. Two zeros go on below: the
            // difference gives +0 for opposite signs, and the sum keeps a shared sign.
            if (al == 0 && bl != 0)
            {
                return canonical_tte((long)bl, bh);
            }
            ulong gap = (ulong)(((ah & EXP_MASK) >> 49) - ((bh & EXP_MASK) >> 49));
            if (gap <= 19)
            {
                ulong hi = mul64(al, p10lo((int)gap), out ulong lo);
                long sign = ah & SIGN;
                if (((ah ^ bh) & SIGN) == 0)
                {
                    lo = add64(lo, bl, 0, out ulong c);
                    hi += c;
                }
                else
                {
                    // a * 10^gap - b is negative only when a * 10^gap is below 2^64: then
                    // b's magnitude, the larger, less it, by a select.
                    ulong d = sub64(lo, bl, 0, out ulong b);
                    hi = sub64(hi, 0, b, out ulong bw);
                    lo = d;
                    if (bw != 0)
                    {
                        lo = 0 - d;
                        hi = 0;
                        sign ^= SIGN;
                    }
                    if ((hi | lo) == 0)
                    {
                        sign = 0; // an exact cancellation: +0
                    }
                }
                // Below 10^34: the borrow of the subtraction.
                sub64(lo, p10lo(34), 0, out ulong lt);
                sub64(hi, p10hi(34), lt, out lt);
                if (lt != 0)
                {
                    return canonical_tte((long)lo, (bh & EXP_MASK) | sign | (long)hi);
                }
            }
        }
        return isSub ? D128ArithSub.d128_subtract_rest_tte(x, y) : d128_add_rest_tte(x, y);
    }

    // The ties-to-even add and subtract past the word paths of addSub_slow_tte: one body,
    // inlined into d128_add_rest_tte and d128_subtract_rest_tte. The operands are plain
    // canonical finite (addSub_slow_tte admitted them); isSub flips y's sign, as there.
    // First coefficients of up to two words at one exponent: the two-word sum, or the
    // two-word difference chosen by selects, which cannot reach 10^34. Then those whose
    // exponents are close enough that the scaled operand still has at most 34 digits: the
    // same arithmetic in two words, also exact. Then the rounding case. Everything else goes
    // to the general slow entry, which gets y itself: a NaN y is not admitted to the paths
    // here, so subtract's flip never changes which NaN is returned.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 addSub_rest_tte(d128 x, d128 y, bool isSub)
    {
        const long SIGN = 1L << 63;
        const ulong HI49 = (1UL << 49) - 1;
        const long EXP_MASK = 0x3FFFL << 49; // the biased exponent field of a high word
        long xh = x.bidHi64;
        long yh = isSub ? (y.bidHi64 ^ SIGN) : y.bidHi64;
        ulong xl = (ulong)x.bidLo64, yl = (ulong)y.bidLo64;
        {
            // Coefficients of up to two words, exponents close enough that the one with the
            // larger exponent, scaled to the other's, still has at most 34 digits: the sum or
            // difference is exact at the smaller exponent, the preferred one, unless it
            // reaches 10^34.
            if ((((ulong)(xh ^ yh)) >> 49) == 0)
            {
                // One exponent and one sign: the two-word sum, exact below 10^34.
                ulong lo = add64(xl, yl, 0, out ulong c);
                ulong hi = ((ulong)xh & HI49) + ((ulong)yh & HI49) + c;
                sub64(lo, p10lo(34), 0, out ulong lt);
                sub64(hi, p10hi(34), lt, out lt);
                if (lt != 0)
                {
                    return canonical_tte((long)lo, (xh & ~(long)HI49) | (long)hi);
                }
            }
            else if (((xh ^ yh) & EXP_MASK) == 0)
            {
                // One exponent, opposite signs: the two-word difference that did not borrow,
                // chosen by selects. Its magnitude is at most the larger operand's, below
                // 10^34, so it is exact: no digit count and no 10^34 check. An exact zero is
                // +0.
                ulong lo = sub64(xl, yl, 0, out ulong b);
                ulong hi = sub64((ulong)xh & HI49, (ulong)yh & HI49, b, out ulong bw);
                ulong m = 0 - bw; // all ones when y's magnitude was the larger
                ulong nlo = sub64(0, lo, 0, out ulong nb);
                ulong nhi = sub64(0, hi, nb, out _);
                lo = (lo & ~m) | (nlo & m);
                hi = (hi & ~m) | (nhi & m);
                long sign = (xh ^ ((long)bw << 63)) & SIGN;
                if ((hi | lo) == 0)
                {
                    sign = 0; // an exact cancellation: +0
                }
                return canonical_tte((long)lo, (xh & EXP_MASK) | sign | (long)hi);
            }
            bool swap = (xh & ~SIGN) < (yh & ~SIGN);
            ulong al = swap ? yl : xl, bl = swap ? xl : yl;
            long ah = swap ? yh : xh, bh = swap ? xh : yh;
            ulong a1 = (ulong)ah & HI49, b1 = (ulong)bh & HI49;
            int gap = (int)(((ah & EXP_MASK) >> 49) - ((bh & EXP_MASK) >> 49));
            int da = 0; // a's digits; a gap of 0 always fits, so it is not counted then
            if (gap != 0)
            {
                da = digitLen_u128(al, a1);
            }
            if (gap <= 34 - da)
            {
                ulong t0 = p10lo(gap), t1 = p10hi(gap);
                ulong hi = mul64(al, t0, out ulong lo);
                hi += al * t1 + a1 * t0;
                long sign = ah & SIGN;
                if (((ah ^ bh) & SIGN) == 0)
                {
                    lo = add64(lo, bl, 0, out ulong c);
                    hi = add64(hi, b1, c, out _);
                }
                else
                {
                    ulong l0 = sub64(lo, bl, 0, out ulong b);
                    ulong h0 = sub64(hi, b1, b, out b);
                    // A borrow means b's magnitude was the larger: the negation and b's
                    // sign, by selects (the borrow goes either way on aligned data).
                    ulong nl = sub64(0, l0, 0, out ulong nb);
                    ulong nh = sub64(0, h0, nb, out _);
                    lo = (b != 0) ? nl : l0;
                    hi = (b != 0) ? nh : h0;
                    sign ^= (long)b << 63;
                    if ((hi | lo) == 0)
                    {
                        sign = 0; // an exact cancellation: +0
                    }
                }
                sub64(lo, p10lo(34), 0, out ulong lt);
                sub64(hi, p10hi(34), lt, out lt);
                if (lt != 0)
                {
                    return canonical_tte((long)lo, (bh & EXP_MASK) | sign | (long)hi);
                }
            }
            else if (da != 0)
            {
                // The result rounds. a is scaled to 34 digits, p = a * 10^m, and the result is p + or - b / 10^d at the exponent
                // exp = bExp + d. b / 10^d is rounded half up by adding half of 10^d first:
                // q, and the remainder rb of b + half, which is 0 exactly at a tie. Past
                // d = 34, b is below half a unit: q = 0 and it only says the result is
                // inexact.
                int m = 34 - da;
                int dd = gap - m;
                int exp = (int)((bh & EXP_MASK) >> 49) + dd; // biased
                ulong t0 = p10lo(m), t1 = p10hi(m);
                ulong sh = mul64(al, t0, out ulong sl);
                sh += al * t1 + a1 * t0;
                ulong q0 = 0, q1 = 0, rb0 = 1, rb1 = 0, h0 = 0, h1 = 0, c;
                if (dd <= 34)
                {
                    ulong d0 = p10lo(dd), d1 = p10hi(dd);
                    h0 = (d0 >> 1) | (d1 << 63);
                    h1 = d1 >> 1;
                    ulong tl = add64(bl, h0, 0, out c);
                    ulong th = add64(b1, h1, c, out _);
                    // (th:tl) / 10^d by the reciprocal (FinalizeTte.cs).
                    divRemPow10_recip128(tl, th, dd, out q0, out q1, out rb0, out rb1);
                }
                bool tie = (rb0 | rb1) == 0;
                long sign = ah & SIGN; // p is the larger magnitude
                bool slow = false;
                if (((ah ^ bh) & SIGN) == 0)
                {
                    sl = add64(sl, q0, 0, out c);
                    sh += q1 + c;
                    sub64(sl, p10lo(34), 0, out ulong bw);
                    sub64(sh, p10hi(34), bw, out bw);
                    if (bw == 0)
                    {
                        // 35 digits: round once more, at exp + 1, from the truncated sum
                        // (less the unit q's rounding added) and whether anything below it
                        // is nonzero.
                        sub64(rb0, h0, 0, out ulong lt);
                        sub64(rb1, h1, lt, out lt);
                        if (dd <= 34 && lt != 0)
                        {
                            sl = sub64(sl, 1, 0, out c);
                            sh -= c;
                        }
                        bool sticky = dd > 34 || rb0 != h0 || rb1 != h1;
                        divRemPow10_recip128(sl, sh, 1, out sl, out sh, out ulong u, out _);
                        if (u > 5 || (u == 5 && (sticky || (sl & 1) != 0)))
                        {
                            sl = add64(sl, 1, 0, out c);
                            sh += c;
                        }
                        exp = exp + 1;
                    }
                    else if (tie)
                    {
                        sl &= ~1UL; // a tie: the even neighbour
                    }
                }
                else
                {
                    sl = sub64(sl, q0, 0, out c);
                    sh -= q1 + c;
                    if (tie)
                    {
                        // p - b / 10^d lies halfway between s and s + 1: the even one.
                        sl = add64(sl, sl & 1, 0, out c);
                        sh += c;
                    }
                    sub64(p10lo(33), sl, 0, out ulong bw);
                    sub64(p10hi(33), sh, bw, out bw);
                    if (bw == 0)
                    {
                        // At most 10^33: a digit was lost to the scale. For d up to 4 the
                        // exact difference at bExp still fits two words; it is rounded to 34
                        // digits from there.
                        if (dd > 4)
                        {
                            slow = true;
                        }
                        else
                        {
                            ulong g0 = p10lo(gap), g1 = p10hi(gap);
                            sh = mul64(al, g0, out sl);
                            sh += al * g1 + a1 * g0;
                            sl = sub64(sl, bl, 0, out c);
                            sh = sub64(sh, b1, c, out _);
                            exp = (int)((bh & EXP_MASK) >> 49);
                            int j = digitLen_u128(sl, sh) - 34;
                            if (j > 0)
                            {
                                ulong j0 = p10lo(j), j1 = p10hi(j);
                                sl = add64(sl, (j0 >> 1) | (j1 << 63), 0, out c);
                                sh += (j1 >> 1) + c;
                                divRemPow10_recip128(sl, sh, j, out sl, out sh, out ulong r0, out ulong r1);
                                if ((r0 | r1) == 0)
                                {
                                    sl &= ~1UL; // a tie: the even neighbour
                                }
                                exp = exp + j;
                            }
                        }
                    }
                }
                if (!slow)
                {
                    sub64(sl, p10lo(34), 0, out ulong bw2);
                    sub64(sh, p10hi(34), bw2, out bw2);
                    if (bw2 != 0 && exp <= 12287)
                    {
                        return canonical_tte((long)sl, ((long)exp << 49) | sign | (long)sh);
                    }
                }
            }
        }
        return isSub ? D128ArithSub.d128_subtract_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null)
                     : d128_add_slow_rnd_ctxnull(x, y, Round.ROUND_TIES_TO_EVEN, null);
    }

    internal static d128 d128_add_rnd(d128 x, d128 y, Round rnd)
    {
        return d128_add_rnd_ctxnull(x, y, rnd, null);
    }

    internal static d128 d128_add_ctx(d128 x, d128 y, context ctx)
    {
        return d128_add_rnd_ctxnull(x, y, ctx.round, ctx);
    }

    // Fast entry: same sign and exponent, and both coefficients below 2^64,
    // returns directly (no rounding, no flags). Every other case tail-calls the
    // out-of-line d128_add_slow_rnd_ctxnull.
    internal static d128 d128_add_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // One test: (xHi ^ yHi) | xHi << 15 == 0 holds exactly when the high words
        // are equal (same sign and exponent field) and hold no coefficient bits.
        // isSpecialTerm on x alone covers y, whose high word is x's. The term is
        // load-bearing: specials carry small coefficients (canonical Inf/NaN0
        // have coefficient bits 0), so the coefficient test cannot exclude them.
        long xHi = d128_rawHi64(x);
        if (((xHi ^ d128_rawHi64(y)) | (xHi << 15) | d128_isSpecialTerm(d128_qExpAndSignBit(x))) == 0)
        {
            // The sum is below 2^65, so canonical; its carry goes into x's high
            // word, whose sign and exponent carry through unchanged. One-word
            // arithmetic on longs: the low words carry exactly when the sum is
            // unsigned-below xLo.
            long xLo = d128_rawLo64(x);
            long lo = xLo + d128_rawLo64(y);
            long carry = ((ulong)lo < (ulong)xLo) ? 1L : 0L;
            return new d128(lo, xHi + carry);
        }
        if (rounding == Round.ROUND_TIES_TO_EVEN && ctxnull == null)
        {
            // A caller whose rounding direction is a variable: ties to even without a
            // context takes d128_add_tte's word paths (its inline test is the one above).
            return d128_add_slow_tte(x, y);
        }
        if (rounding == Round.ROUND_05_UP)
        {
            // Checked here, not in the slow entry, so that entry stays as it was.
            return d128_add05Up_ctxnull(x, y, ctxnull);
        }
        return d128_add_slow_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Slow entry: the non-finite, zero, and general finite-nonzero cases. Kept out
    // of line so the fast entry stays small.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_add_slow_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        // Two proof gates up front, then a finite ladder that runs on PROVEN-canonical
        // operands with no classifier on the path: (1) specials gate -- isSpecialTerm on
        // either sae routes every IEEE special AND every Case B pattern to the cold
        // handler; what falls through is finite Case A. (2) per-operand magnitude fold
        // -- hi49 < 2^48 <=> coefficient < 2^112 < 10^34 => canonical. The fold is
        // conservative: its fail set mixes genuinely oversized patterns (>= 10^34,
        // treat-as-zero) with the canonical top of the 34-digit range ([2^112, 10^34));
        // the addLargeCoeff arm disambiguates with the exact compare. P-fin never fails
        // the fold; P-max fails it routinely, so that arm stays a compare-and-rejoin,
        // not a second ladder. Past both gates the finite machinery needs no
        // d128_canonicalized calls and no Case B handling -- that is this entry's entire
        // point.
        long xSae = d128_qExpAndSignBit(x);
        long ySae = d128_qExpAndSignBit(y);
        if ((d128_isSpecialTerm(xSae) | d128_isSpecialTerm(ySae)) != 0)
        {
            return addSpecials_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        long xHi49 = d128_hi49(x);
        long yHi49 = d128_hi49(y);
        if (ushr_64_64(xHi49 | yHi49, 48) != 0)
        {
            return addLargeCoeff_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        // Aligned arm, hoisted ahead of the kernels. Exponent-only equality
        // (saeExpOnly): with specials and large coefficients excluded above,
        // the gate needs no isSpecialTerm term. Like signs whose coefficient
        // sum fits in 112 bits add raw (x's sae carries through); a like-sign
        // sum that overflows 112 bits falls through to the kernel dispatch,
        // whose shift-0 arm finalizes it. Unlike signs → magnitude subtraction:
        // both coefficients < 2^112, so the difference packs raw; swapped means
        // |x| < |y| and the result takes the larger magnitude's sign.
        if (d128_saeExpOnly(xSae ^ ySae) == 0)
        {
            if ((xSae ^ ySae) == 0)
            {
                if (ushr_64_64(xHi49 + yHi49, 48) == 0)
                {
                    U128 coeffSum = add_128_128x128(d128_rawLo64(x), d128_rawHi64(x), d128_rawLo64(y), yHi49);
                    return new d128(coeffSum.dw0, coeffSum.dw1);
                }
            }
            else
            {
                verify("", d128_signFlag(x) != d128_signFlag(y));
                diff128Swap ds = subAbs_d128swap_128x128(d128_rawLo64(x), xHi49, d128_rawLo64(y), yHi49);
                if (isZero_bool_128(ds.diffDw0, ds.diffDw1))
                {
                    return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, d128_qExp(x));
                }
                long resultSae = d128_saeFlipSign(xSae, ds.swap);
                return d128FromQExpSignBit(resultSae, ds.diffDw0, ds.diffDw1);
            }
        }
        return addFiniteCanonical_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    // Finite-nonzero + finite-nonzero add core: nearly aligned operands are
    // aligned exactly, the rest go to the unaligned kernels. Subtract delegates
    // here through subtract(x, y) = add(x, negate(y)), so it is module-internal
    // rather than file-private.
    internal static d128 addFnzFnz_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        int qAligned = Math.Min(d128_qExp(x), d128_qExp(y));
        int absXShift = d128_qExp(x) - qAligned; // one of these is zero
        int absYShift = d128_qExp(y) - qAligned;
        if (absXShift + absYShift <= 4)
        {
            // Nearly aligned: align to qAligned without overflowing 128 bits.
            U128 xCoeffAligned;
            if (absXShift == 0)
            {
                xCoeffAligned = d128_u128(x);
            }
            else
            {
                xCoeffAligned = mulPow10_128_128(d128_coeffLo64(x), d128_hi49(x), absXShift);
            }
            U128 yCoeffAligned;
            if (absYShift == 0)
            {
                yCoeffAligned = d128_u128(y);
            }
            else
            {
                yCoeffAligned = mulPow10_128_128(d128_coeffLo64(y), d128_hi49(y), absYShift);
            }

            bool resultSign;
            U128 resultCoeff;
            if (d128_signFlag(x) == d128_signFlag(y))
            {
                resultSign = d128_signFlag(x);
                resultCoeff = add_128_128x128(xCoeffAligned.dw0, xCoeffAligned.dw1, yCoeffAligned.dw0, yCoeffAligned.dw1);
            }
            else
            {
                diff128Swap ds = subAbs_d128swap_128x128(xCoeffAligned.dw0, xCoeffAligned.dw1, yCoeffAligned.dw0, yCoeffAligned.dw1);
                if (isZero_bool_128(ds.diffDw0, ds.diffDw1))
                {
                    return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, qAligned);
                }
                resultSign = d128_signFlag(x) != ds.swap;
                resultCoeff = U128Arith.fromLoHi_128_64x64(ds.diffDw0, ds.diffDw1);
            }
            if (isLt_pow10_34_bool_128(resultCoeff.dw0, resultCoeff.dw1))
            {
                return d128Pack(resultSign, qAligned, resultCoeff.dw0, resultCoeff.dw1);
            }
            return finalize_128_ctxnull(resultSign, qAligned, resultCoeff, Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        if (d128_signFlag(x) == d128_signFlag(y))
        {
            return addFnzFnzUnalignedLikeSign_rnd_ctxnull(x, y, rounding, ctxnull);
        }
        return addFnzFnzUnalignedUnlikeSign_rnd_ctxnull(x, y, rounding, ctxnull);
    }

    private static d128 addFnzFnzUnalignedLikeSign_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        int xQ = d128_qExp(x);
        int yQ = d128_qExp(y);
        verify("", xQ != yQ);
        verify("", d128_signFlag(x) == d128_signFlag(y));

        d128 m, n;
        int mQ, nQ;
        if (xQ > yQ)
        {
            m = x; n = y;
            mQ = xQ; nQ = yQ;
        }
        else
        {
            m = y; n = x;
            mQ = yQ; nQ = xQ;
        }
        int mDigitLen = d128_digitLen(m);
        int qDelta = mQ - nQ;
        verify("", qDelta > 0);
        int headroom = 34 - mDigitLen;
        int shiftLeft = Math.Min(Math.Max(headroom, 0), qDelta);
        U128 zCoeff;
        if (shiftLeft == 0)
        {
            zCoeff = d128_u128(m);
        }
        else
        {
            zCoeff = mulPow10_128_128(d128_coeffLo64(m), d128_hi49(m), shiftLeft);
        }
        int qAlign = mQ - shiftLeft;
        int shiftRight = qAlign - nQ;
        // MQ fast tail: gap fully absorbed into m's headroom (shiftRight == 0) ⇒ n
        // already sits at the result scale, same sign, so the sum is EXACT. Mirrors
        // the NQ near-path tail; skips div-by-0 + residue-bearing finalize.
        if (shiftRight == 0)
        {
            U128 nCoeff = d128_u128(n);
            U128 sum = add_128_128x128(zCoeff.dw0, zCoeff.dw1, nCoeff.dw0, nCoeff.dw1);
            if (isLt_pow10_34_bool_128(sum.dw0, sum.dw1))
            {
                return d128Pack(d128_signFlag(m), qAlign, sum.dw0, sum.dw1);
            }
            return finalize_128_ctxnull(d128_signFlag(m), qAlign, sum, Residue.RESIDUE_EXACT, rounding, ctxnull);
        }
        // Swamped fast path: n lies strictly below the result's LSD (LT_HALF residue).
        if (shiftRight >= 35 || shiftRight > d128_digitLen(n))
        {
            return finalizeSwampedFnz_128_ctxnull(d128_signFlag(m), qAlign, zCoeff, Residue.RESIDUE_LT_HALF, rounding, ctxnull);
        }
        quot128Residue qr = div_128_pow10_checked_q128res(d128_u128(n), shiftRight);
        Residue res = qr.residue;
        zCoeff = add_128_128x128(zCoeff.dw0, zCoeff.dw1, qr.quotDw0, qr.quotDw1);
        return finalizeAddSubFnz_128_ctxnull(d128_signFlag(m), qAlign, zCoeff, res, rounding, ctxnull);
    }

    private static d128 addFnzFnzUnalignedUnlikeSign_rnd_ctxnull(d128 x, d128 y, Round rounding, context? ctxnull)
    {
        verify("", d128_qExp(x) != d128_qExp(y));
        verify("", d128_signFlag(x) != d128_signFlag(y));
        int cmp = cmpMagFnzFnz(x, y);
        if (cmp > 0)
        {
            return subMagUnalignedFnzFnz_rnd_ctxnull(d128_signFlag(x), x, y, rounding, ctxnull);
        }
        if (cmp < 0)
        {
            return subMagUnalignedFnzFnz_rnd_ctxnull(d128_signFlag(y), y, x, rounding, ctxnull);
        }
        return d128_zero(rounding == Round.ROUND_TOWARD_NEGATIVE, Math.Min(d128_qExp(x), d128_qExp(y)));
    }

    private static d128 addNonFinite_rnd_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        if (d128_isNaN(x) || d128_isNaN(y))
        {
            return ctxNanOperand2_ctxnull(ctxnull, x, y);
        }
        verify("", d128_isInfinite(x) || d128_isInfinite(y));
        if (d128_isFinite(x))
        {
            return y;
        }
        if (d128_isFinite(y))
        {
            return x;
        }
        if (d128_signFlag(x) == d128_signFlag(y))
        {
            return x;
        }
        return ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_MAGNITUDE_SUBTRACTION_OF_INFINITIES, d128.D128_QNAN0);
    }

    // Lowers x's exponent toward otherExp by scaling its coefficient up into the
    // free digits, exactly (the value is unchanged). Returns x unchanged when
    // there is no headroom or otherExp >= qExp(x). Shared with fma.
    internal static d128 preferMinimumQExp_exact(d128 x, int otherExp)
    {
        bool xSign = d128_signFlag(x);
        int xQ = d128_qExp(x);
        U128 xCoeff = d128_u128(x);
        int delta = xQ - otherExp;
        if (delta <= 0)
        {
            return x;
        }
        int headroom = Math.Max(0, 34 - d128_digitLen(x));
        if (headroom == 0)
        {
            return x;
        }
        int expRoom = xQ + 6176;
        int shiftLeft = Math.Min(Math.Min(headroom, delta), expRoom);
        U128 zCoeff;
        if (shiftLeft == 0)
        {
            zCoeff = xCoeff;
        }
        else
        {
            zCoeff = mulPow10_128_128(xCoeff.dw0, xCoeff.dw1, shiftLeft);
        }
        int zQ = xQ - shiftLeft;
        verify("", isCanonical34_128(zQ, zCoeff));
        return d128Pack(xSign, zQ, zCoeff.dw0, zCoeff.dw1);
    }

    // The round-05up route for add (Round05Up.cs): toward zero, then fix the last
    // digit.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static d128 d128_add05Up_ctxnull(d128 x, d128 y, context? ctxnull)
    {
        context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
        d128 t = d128_add_slow_rnd_ctxnull(x, y, Round.ROUND_TOWARD_ZERO, tz);
        return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
    }
}

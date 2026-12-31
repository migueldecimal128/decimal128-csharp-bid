// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 Section 5.3.1 roundToIntegral{*} and Section 5.4.1 convertToInteger{*}
// for long and ulong, plus the range predicates fitsInt64 / fitsUInt64.
// roundToIntegral comes in all five directions, each as a quiet form (no flags), a
// _ctx form, and a SignalInexact form that raises inexact when the result differs from
// the operand; in the shared body, suppressInexact tells them apart. The long
// out-of-range / non-finite sentinel is long.MinValue (the Intel bid128_to_int64_*
// convention).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.FinalizeTte;

namespace Decimal128.Internal;

internal static class D128ToIntegral
{
    private const long minInt64 = long.MinValue;

    // --- roundToIntegral{Rule} (value form; no inexact signal) ---

    // Returns the integral value with the same sign as `x`, rounded
    // using `tiesToEven`. Equivalent to `roundToIntegral_rnd(.ROUND_TIES_TO_EVEN)`.
    //
    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToEven`.
    internal static d128 d128_roundToIntegral(d128 x)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null, true);
    }

    // Returns the integral value with the same sign as `x`, rounded
    // in the given direction. No exception flags are raised.
    //
    // This is the "value" form of IEEE 754-2019 Section 5.3.1
    // `roundToIntegralTiesToEven` etc.; the "exact" form (which signals
    // `inexact`) is available on `Context`.
    internal static d128 d128_roundToIntegral_rnd(d128 x, Round rounding)
    {
        return roundToIntegral128_ctxnull(x, rounding, null, true);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToEven`.
    internal static d128 d128_roundToIntegralTiesToEven(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TIES_TO_EVEN);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToAway`.
    internal static d128 d128_roundToIntegralTiesToAway(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TIES_TO_AWAY);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardZero`.
    internal static d128 d128_roundToIntegralTowardZero(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_ZERO);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardPositive`.
    internal static d128 d128_roundToIntegralTowardPositive(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_POSITIVE);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardNegative`.
    internal static d128 d128_roundToIntegralTowardNegative(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_NEGATIVE);
    }

    internal static d128 d128_roundToIntegralTiesToEven_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctx, true);
    }

    internal static d128 d128_roundToIntegralTiesToAway_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctx, true);
    }

    internal static d128 d128_roundToIntegralTowardZero_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctx, true);
    }

    internal static d128 d128_roundToIntegralTowardPositive_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctx, true);
    }

    internal static d128 d128_roundToIntegralTowardNegative_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctx, true);
    }

    // --- roundToIntegralExact (SignalInexact form) ---

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `tiesToEven`,
    // exposed here as `roundToIntegralTiesToEvenSignalInexact`.
    internal static d128 d128_roundToIntegralTiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `tiesToAway`,
    // exposed here as `roundToIntegralTiesToAwaySignalInexact`.
    internal static d128 d128_roundToIntegralTiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardZero`,
    // exposed here as `roundToIntegralTowardZeroSignalInexact`.
    internal static d128 d128_roundToIntegralTowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardPositive`,
    // exposed here as `roundToIntegralTowardPositiveSignalInexact`.
    internal static d128 d128_roundToIntegralTowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardNegative`,
    // exposed here as `roundToIntegralTowardNegativeSignalInexact`.
    internal static d128 d128_roundToIntegralTowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact`, exposed here as
    // `roundToIntegralSignalInexact`. Rounds to integral using the
    // supplied context's ambient rounding direction and signals
    // `inexact` when the result differs from `x`.
    internal static d128 d128_roundToIntegralSignalInexact(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, ctx.round, ctx, false);
    }

    // Round `x` to an integral value in the given direction.
    //
    // - Parameters:
    //   - x: The operand. May be any `D128` (finite, zero, infinity, NaN).
    //   - rounding: The rounding direction to apply.
    //   - ctx: If non-nil, flags are signaled into `ctx.flags`.
    //     If nil, no flags are signaled (Quiet).
    //   - suppressInexact: If `true`, the `inexact` flag is not raised even
    //     when rounding discards non-zero fractional digits. Matches the
    //     IEEE 754-2019 Section 5.3.1 distinction between `roundToIntegral{Rule}`
    //     (no inexact signal) and the `Exact` variants (signals inexact).
    // - Returns: The rounded integral value, preserving the sign of `x`.
    //
    // NaN propagation honors signaling NaNs: when `ctx` is provided, an sNaN
    // operand raises `invalidOperation` and the quieted NaN is returned;
    // under Quiet, the same quieting happens but no flag is set.
    //
    // Non-finite inputs and inputs that are already integral (`qExp >= 0`)
    // are returned unchanged.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 roundToIntegral128_ctxnull(d128 x, Round rounding, context? ctxnull, bool suppressInexact)
    {
        // The direct path inline (each wrapper passes a constant direction, so its
        // rounding switch folds), the rest out of line (decimal128-c dc8b876).
        if (roundToIntegralDirect(out d128 z, x, rounding, ctxnull, suppressInexact))
        {
            return z;
        }
        return roundToIntegralGeneral(x, rounding, ctxnull, suppressInexact);
    }

    // floor(2^128 / 10^k) for k in [20, 34]: one word (Go's recip10tab128 there).
    private static readonly ulong[] RTI_RECIP10_WIDE = new ulong[16]
    {
        0x2f394219248446baUL, 0x04b8ed0283a6d3dfUL, 0x0078e480405d7b96UL, 0x000c16d9a0095928UL,
        0x0001357c299a88eaUL, 0x00001ef2d0f5da7dUL, 0x00000318481895d9UL, 0x0000004f3a68dbc8UL,
        0x00000007ec3daf94UL, 0x00000000cad2f7f5UL, 0x0000000014484bfeUL, 0x0000000002073accUL,
        0x000000000033ec47UL, 0x000000000005313aUL, 0x00000000000084ecUL, 0UL,
    };

    // The direct path: a finite x with k = -qExp fraction digits is divided by 10^k once,
    // and the quotient rounded by comparing the remainder with half of 10^k. No digit
    // count and no general finalize: the result is at exponent 0 and below 10^33 + 1, so
    // it never overflows or needs a second rounding. A one-word coefficient with k <= 19
    // divides by the reciprocal multiply of the inline quantize (recip5_64); a two-word
    // one with k <= 34 by one word of floor(2^128 / 10^k) (k >= 20) or by
    // divRemPow10_recip128. Past those, the coefficient (below 2^64 or 10^34) is under
    // half of 10^k, so the quotient is 0 and only the directed roundings can make it 1.
    // An integral finite x is returned unchanged. Round05Up and the specials are not
    // taken here: roundToIntegralGeneral takes them. In C#: a finite x that is not
    // canonical is not taken here either.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool roundToIntegralDirect(out d128 z, d128 x, Round rounding, context? ctxnull, bool suppressInexact)
    {
        z = x;
        if (!d128_isFiniteCanonical(x))
        {
            return false;
        }
        int qExp = d128_qExp(x);
        if (qExp >= 0)
        {
            return true;
        }
        int k = -qExp;
        bool sign = d128_signFlag(x);
        ulong c0 = (ulong)d128_coeffLo64(x), c1 = (ulong)d128_hi49(x);
        ulong q0 = 0, q1 = 0;
        bool above = false, half = false;   // the remainder against half of 10^k
        bool nz = (c0 | c1) != 0;           // the remainder is nonzero
        if (c1 == 0 && k <= 19)
        {
            ulong d = p10lo(k);
            U128 m = mul_128_64x64((long)(c0 >> k), (long)recip5_64_m(k));
            q0 = (ulong)m.dw1 >> recip5_64_s(k);
            ulong r = c0 - q0 * d;
            above = r > (d >> 1);
            half = r == (d >> 1);
            nz = r != 0;
        }
        else if (c1 != 0 && k <= 34)
        {
            ulong r0, r1;
            ulong d0 = p10lo(k), d1 = p10hi(k);
            if (k >= 20)
            {
                // Go's divPow10Recip128 for k >= 20: m = floor(2^128 / 10^k) is one word,
                // the quotient below 2^128 / 10^20 < 2^62, and the estimate floor(c * m /
                // 2^128) is the quotient or one less (c < 2^113, so c * (2^128 / 10^k - m)
                // < 2^128): one correction.
                ulong m = RTI_RECIP10_WIDE[(k - 20) & 15];
                ulong h00 = mul64(out ulong l00, c0, m);
                ulong h10 = mul64(out ulong l10, c1, m);
                add64(out ulong carry, l10, h00, 0);
                q0 = h10 + carry;
                ulong ph = mul64(out ulong pl, q0, d0) + q0 * d1;
                r0 = sub64(out ulong b, c0, pl, 0);
                r1 = sub64(out _, c1, ph, b);
                sub64(out ulong lt, r0, d0, 0);
                sub64(out lt, r1, d1, lt);
                ulong ge = lt ^ 1; // 1 when the remainder reaches 10^k
                q0 += ge;
                r0 = sub64(out b, r0, d0 & (0 - ge), 0);
                r1 = sub64(out _, r1, d1 & (0 - ge), b);
            }
            else
            {
                divRemPow10_recip128(out q0, out q1, out r0, out r1, c0, c1, k);
            }
            ulong h0 = (d0 >> 1) | (d1 << 63), h1 = d1 >> 1;
            above = (r1 > h1) || (r1 == h1 && r0 > h0);
            half = (r1 == h1) && (r0 == h0);
            nz = (r0 | r1) != 0;
        }
        bool up;
        switch (rounding)
        {
            case Round.ROUND_TIES_TO_EVEN: up = above || (half && (q0 & 1) != 0); break;
            case Round.ROUND_TIES_TO_AWAY: up = above || half; break;
            case Round.ROUND_TOWARD_ZERO: up = false; break;
            case Round.ROUND_TOWARD_POSITIVE: up = nz && !sign; break;
            case Round.ROUND_TOWARD_NEGATIVE: up = nz && sign; break;
            case Round.ROUND_AWAY_FROM_ZERO: up = nz; break;
            default: return false;
        }
        ulong inc = up ? 1UL : 0UL;
        q0 += inc;
        q1 += q0 < inc ? 1UL : 0UL;
        z = d128Pack(sign, 0, (long)q0, (long)q1);
        if (nz && !suppressInexact && ctxnull != null)
        {
            ctxnull.flags.set(Exception754.EXC754_INEXACT);
        }
        return true;
    }

    // The rest: Round05Up and the specials (the direct path takes every finite x in the
    // other directions). In C#: every x that is not canonical too.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static d128 roundToIntegralGeneral(d128 x, Round rounding, context? ctxnull, bool suppressInexact)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs). The
            // fix needs the inexact flag even when the caller suppresses it.
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz, false);
            d128 r = round05Up_fromTowardZero(t, tz.flags.isSet(Exception754.EXC754_INEXACT));
            if (suppressInexact)
            {
                tz.flags.clear(Exception754.EXC754_INEXACT);
            }
            round05Up_mergeFlags_ctxnull(tz.flags, ctxnull);
            return r;
        }
        // Classify at entry (work order §2): the qExp >= 0 arm below returns
        // the operand verbatim, so it must be the canonical encoding.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return roundToIntegral128_ctxnull(x, rounding, ctxnull, suppressInexact);
            }
        }
        if (d128_isNaN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        if (!d128_isFinite(x) || d128_qExp(x) >= 0)
        {
            return x;
        }
        bool xSign = d128_signFlag(x);
        if (d128_isZero(x))
        {
            return d128_zero(xSign, 0);
        }
        int xDigitLen = d128_digitLen(x);
        int fracDigitLen = -d128_qExp(x);

        // Case A: all digits fractional (|x| < 1) → 0 or ±1.
        if (fracDigitLen >= xDigitLen)
        {
            Residue res;
            if (fracDigitLen > xDigitLen)
            {
                res = Residue.RESIDUE_LT_HALF;
            }
            else
            {
                U128 xU128 = d128_u128(x);
                res = residueFromDecadeWithDigitLen_128(xU128.dw0, xU128.dw1, xDigitLen);
                verify("", res != Residue.RESIDUE_EXACT);
            }
            d128 z;
            if (needsRoundUp(rounding, xSign, false, res))
            {
                z = d128.decimalFNZ_64x64(xSign, 0, 1, 0);
            }
            else
            {
                z = d128_zero(xSign, 0);
            }
            if (!suppressInexact && ctxnull != null)
            {
                return ctxSignalInexact_ctxnull(ctxnull, z);
            }
            return z;
        }

        // Case B: mixed integral/fractional — scale to qExp 0, finalize rounds.
        quot128Residue qr = div_128_pow10_q128res(d128_u128(x), fracDigitLen);
        U128 coeff = U128Arith.fromLoHi_128_64x64(qr.quotDw0, qr.quotDw1);
        context? ctxForFinalize = suppressInexact ? null : ctxnull;
        return finalize_128_ctxnull(xSign, 0, coeff, qr.residue, rounding, ctxForFinalize);
    }

    // --- convertToInteger64 ---

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToEven`.
    internal static long d128_toInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToAway`.
    internal static long d128_toInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardZero`.
    internal static long d128_toInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardPositive`.
    internal static long d128_toInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardNegative`.
    internal static long d128_toInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToEven`.
    internal static long d128_toInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToAway`.
    internal static long d128_toInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardZero`.
    internal static long d128_toInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardPositive`.
    internal static long d128_toInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardNegative`.
    internal static long d128_toInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
    }

    // `convertToInteger` (signed) in any rounding direction, including the GDAS
    // extensions that have no IEEE 754 named operation (round-up, round-05up).
    internal static long d128_toInt64_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, rounding, true, ctxnull);
    }

    // `convertToIntegerExact` (signed) in any rounding direction.
    internal static long d128_toInt64SignalInexact_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, rounding, false, ctxnull);
    }

    // Core implementation for all decimal-to-long conversions.
    //
    // Implements the IEEE 754-2019 `convertToInteger` family for signed
    // 64-bit integers. The invalid sentinel `long.MinValue` matches Intel's
    // `bid128_to_int64_*` convention.
    //
    // - Parameters:
    //   - x: The operand.
    //   - rounding: Round mode applied when `x` has a fractional part.
    //   - suppressInexact: If `true`, the `inexact` flag is not raised even
    //     when rounding discards non-zero fractional digits (used by the
    //     non-`Exact` IEEE 754 variants). `invalidOperation` is always
    //     raised regardless of this flag.
    //   - ctx: If non-nil, flags are accumulated into `ctx.flags`. If nil,
    //     no flags are signaled (Quiet).
    // - Returns: The converted `long`, or `long.MinValue` if `x` is NaN,
    //   infinite, or out of range.
    internal static long d128ConvertToInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: round to an integral value in round-05up, then convert
            // that value, which is exact. A value that rounds out of range is
            // invalid only, so the rounding step's inexact is dropped then.
            context c05 = newContextRound(Round.ROUND_05_UP);
            d128 t = roundToIntegral128_ctxnull(x, Round.ROUND_05_UP, c05, false);
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            long r = d128ConvertToInt64_ctxnull(t, Round.ROUND_TOWARD_ZERO, true, tz);
            if (tz.flags.isSet(Exception754.EXC754_INVALID_OPERATION))
            {
                round05Up_mergeFlags_ctxnull(tz.flags, ctxnull);
                return r;
            }
            if (suppressInexact)
            {
                c05.flags.clear(Exception754.EXC754_INEXACT);
            }
            round05Up_mergeFlags_ctxnull(c05.flags, ctxnull);
            return r;
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return d128ConvertToInt64_ctxnull(x, rounding, suppressInexact, ctxnull);
            }
        }
        if (d128_isFinite(x))
        {
            long signMask = (long)d128_signMask(x);
            bool sign = d128_signFlag(x);
            int qExp = d128_qExp(x);
            long dw0 = d128_coeffLo64(x);

            if (d128_isZero(x))
            {
                return 0;
            }

            if (qExp == 0)
            {
                U128 coeff = d128_u128(x);
                if (cmp_int_128x128(coeff.dw0, coeff.dw1, 0, 1) < 0) // < 2^64
                {
                    long w0 = coeff.dw0;
                    if (w0 >= 0)
                    {
                        return (w0 ^ signMask) - signMask;
                    }
                    if (w0 == minInt64 && sign)
                    {
                        return minInt64;
                    }
                }
            }
            else if (qExp > 0)
            {
                int digitLen = d128_digitLen(x);
                if (digitLen + qExp <= 19)
                {
                    long scaled = dw0 * pow10_128_dw0(qExp);
                    if (scaled >= 0)
                    {
                        return (scaled ^ signMask) - signMask;
                    }
                }
            }
            else
            {
                int xDigitLen = d128_digitLen(x);
                int fracDigitLen = -qExp;
                if (fracDigitLen >= xDigitLen)
                {
                    Residue res;
                    if (fracDigitLen > xDigitLen)
                    {
                        res = Residue.RESIDUE_LT_HALF;
                    }
                    else
                    {
                        U128 xU128 = d128_u128(x);
                        res = residueFromDecadeWithDigitLen_128(xU128.dw0, xU128.dw1, xDigitLen);
                        verify("", res != Residue.RESIDUE_EXACT);
                    }
                    long ret = 0;
                    if (needsRoundUp(rounding, sign, false, res))
                    {
                        ret = (signMask << 1) | 1L; // +1 or -1
                    }
                    if (!suppressInexact && ctxnull != null)
                    {
                        ctxSignalInexact_ctxnull(ctxnull, x);
                    }
                    return ret;
                }
                int intDigitLen = xDigitLen - fracDigitLen;
                if (intDigitLen <= 19)
                {
                    quot128Residue qr = div_128_pow10_q128res(d128_u128(x), fracDigitLen);
                    Residue res = qr.residue;
                    verify("", qr.quotDw1 == 0);
                    long r0Initial = qr.quotDw0;
                    bool isOdd = (r0Initial & 1L) != 0;
                    long r0 = r0Initial;
                    if (needsRoundUp(rounding, sign, isOdd, res))
                    {
                        r0 = r0Initial + 1L;
                    }
                    if (r0 >= 0 || (r0 == minInt64 && sign))
                    {
                        long ret = (r0 ^ signMask) - signMask;
                        if (!suppressInexact && res != Residue.RESIDUE_EXACT && ctxnull != null)
                        {
                            ctxSignalInexact_ctxnull(ctxnull, x);
                        }
                        return ret;
                    }
                }
            }
        }
        ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_CONVERT_NON_FINITE_TO_INTEGER, d128.D128_QNAN0);
        return minInt64;
    }

    /// `true` iff `x` is finite and `long.MinValue <= x <= long.MaxValue`.
    internal static bool d128_fitsInt64(d128 x)
    {
        if (!d128_isFinite(x))
        {
            return false;
        }
        d128 lo = d128_fromInt64(long.MinValue);
        d128 hi = d128_fromInt64(long.MaxValue);
        return (D128ArithCompare.d128_isLessEqual(lo, x) && D128ArithCompare.d128_isLessEqual(x, hi));
    }

    /// `true` iff `x` is finite, non-negative in value, and `x <= ulong.MaxValue`.
    /// Non-negativity is `isZero || !isNegative` (cheap bit tests -- no compare
    /// against a constructed zero), so negative zero (`-0`) fits (it converts to
    /// `0`); only a negative *nonzero* value is rejected.
    internal static bool d128_fitsUInt64(d128 x)
    {
        if (!d128_isFinite(x))
        {
            return false;
        }
        bool nonNegative = (d128_isZero(x) || !d128_isSignMinus(x));
        d128 hi = d128_fromUInt64(ulong.MaxValue);
        return (nonNegative && D128ArithCompare.d128_isLessEqual(x, hi));
    }

    // IEEE 754-2019 Section 5.4.1 `convertToInteger` for unsigned 64-bit integers.
    //
    // Rounds `x` to an integral value in `rounding`'s direction, then requires the
    // result to lie in `[0, ulong.MaxValue]`. Rounding first makes the range test
    // exact and *direction-dependent*: e.g. a value in `(-1, 0]` rounds to `0`
    // (valid) while `-0.7` toward-negative rounds to `-1` (invalid), and
    // `2^64 - 0.5` fits toward-zero but overflows toward-positive.
    //
    // - Parameters:
    //   - x: The operand.
    //   - rounding: Round mode applied when `x` has a fractional part.
    //   - suppressInexact: If `true`, `inexact` is not raised even when rounding
    //     discards a non-zero fraction (the non-`Exact` IEEE 754 variants).
    //     `invalidOperation` is always raised on the out-of-range/non-finite path,
    //     and -- matching IEEE's mutual exclusion -- `inexact` is never raised there.
    //   - ctxnull: If non-nil, flags accumulate into `ctxnull.flags`; if nil, no
    //     flags are signaled (Quiet).
    // - Returns: The converted `ulong`, or `0` if `x` is NaN, infinite, or out of
    //   range.
    internal static ulong d128ConvertToUInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
    {
        // Round first, then fit on the result: round QUIETLY in the requested direction,
        // then range-check the rounded value with fitsUInt64. NaN/infinity survive rounding
        // as non-finite and are rejected by fitsUInt64, so the out-of-range branch is the
        // single INVALID signal (an sNaN is quieted by the round without a separate signal
        // -- the invalid it deserves is raised below).
        // Round-05up needs no route of its own here: d128_roundToIntegral_rnd routes
        // it, and every later step is exact.
        d128 t = d128_roundToIntegral_rnd(x, rounding);
        if (!d128_fitsUInt64(t))
        {
            ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.INVALID_CAUSE_CONVERT_NON_FINITE_TO_INTEGER, d128.D128_QNAN0);
            return 0;
        }
        // In range. For the SignalInexact variants, signal inexact iff a fraction
        // was discarded -- i.e. the integral result differs in value from the
        // operand. isEqual compares values (not cohorts), so 5.00 -> 5 is exact.
        if (!suppressInexact && ctxnull != null && !D128ArithCompare.d128_isEqual(t, x))
        {
            ctxSignalInexact_ctxnull(ctxnull, x);
        }
        // t integral in [0, UInt64.MaxValue]; magnitude coeff*10^qExp < 2^64 -> low 64 bits
        U128 cu = d128_u128(t);
        int qExp = d128_qExp(t);
        // A zero coefficient is zero at any exponent, and a zero can carry a large
        // qExp (e.g. 0E+100) that fitsUInt64 still accepts -> short-circuit before
        // scaling, since pow10_128_dw0 is only defined over the coefficient's digit
        // range. A NONZERO value that fitsUInt64 has qExp <= 19, always in range.
        if (cu.dw0 == 0 && cu.dw1 == 0)
        {
            return 0;
        }
        long mag = (qExp == 0) ? cu.dw0 : unchecked(cu.dw0 * pow10_128_dw0(qExp));
        return (ulong)mag;
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToEven` (unsigned).
    internal static ulong d128_toUInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToAway` (unsigned).
    internal static ulong d128_toUInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardZero` (unsigned).
    //
    // Truncate `x` toward zero to a `ulong`; `0` + `invalidOperation` when NaN,
    // infinite, negative (magnitude >= 1), or `>= 2^64`.
    internal static ulong d128_toUInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        // Truncate first (exact range test); fitsUInt64 guarantees the integral magnitude
        // coeff*10^qExp < 2^64.
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardPositive` (unsigned).
    internal static ulong d128_toUInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardNegative` (unsigned).
    internal static ulong d128_toUInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToEven` (unsigned).
    internal static ulong d128_toUInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToAway` (unsigned).
    internal static ulong d128_toUInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardZero` (unsigned).
    internal static ulong d128_toUInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardPositive` (unsigned).
    internal static ulong d128_toUInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardNegative` (unsigned).
    internal static ulong d128_toUInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
    }

    // `convertToInteger` (unsigned) in any rounding direction, including the GDAS
    // extensions that have no IEEE 754 named operation (round-up, round-05up).
    internal static ulong d128_toUInt64_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, rounding, true, ctxnull);
    }

    // `convertToIntegerExact` (unsigned) in any rounding direction.
    internal static ulong d128_toUInt64SignalInexact_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, rounding, false, ctxnull);
    }

    // --- Range predicates ---

    // d128_fitsInt64 / d128_fitsUInt64 report whether x is finite and lies within
    // the target integer type's range, so a convertToInt64 / UInt64 cannot overflow.
    // The comparison is on the real value against the closed interval [MIN, MAX].
    // Because MIN and MAX are integers, MIN <= x <= MAX implies both floor(x) and
    // ceil(x) are in range, so the converted result stays in range under EVERY
    // rounding direction -- no rounding parameter is needed. A value strictly
    // between MAX and MAX+1 therefore reports false even though truncation alone
    // would fit: the conservative, rounding-independent guarantee. NaN / infinity
    // report false; d128_fitsUInt64 also rejects negatives.
}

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

namespace Decimal128.Internal;

internal static class D128ToIntegral
{
    private const long minInt64 = long.MinValue;

    // --- roundToIntegral{Rule} (value form; no inexact signal) ---

    // Returns the integral value with the same sign as `x`, rounded
    // using `tiesToEven`. Equivalent to `roundToIntegral_rnd(.ROUND_TIES_TO_EVEN)`.
    //
    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToEven`.
    public static d128 d128_roundToIntegral(d128 x)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null, true);
    }

    // Returns the integral value with the same sign as `x`, rounded
    // in the given direction. No exception flags are raised.
    //
    // This is the "value" form of IEEE 754-2019 Section 5.3.1
    // `roundToIntegralTiesToEven` etc.; the "exact" form (which signals
    // `inexact`) is available on `Context`.
    public static d128 d128_roundToIntegral_rnd(d128 x, Round rounding)
    {
        return roundToIntegral128_ctxnull(x, rounding, null, true);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToEven`.
    public static d128 d128_roundToIntegralTiesToEven(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TIES_TO_EVEN);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTiesToAway`.
    public static d128 d128_roundToIntegralTiesToAway(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TIES_TO_AWAY);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardZero`.
    public static d128 d128_roundToIntegralTowardZero(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_ZERO);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardPositive`.
    public static d128 d128_roundToIntegralTowardPositive(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_POSITIVE);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralTowardNegative`.
    public static d128 d128_roundToIntegralTowardNegative(d128 x)
    {
        return d128_roundToIntegral_rnd(x, Round.ROUND_TOWARD_NEGATIVE);
    }

    public static d128 d128_roundToIntegralTiesToEven_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctx, true);
    }

    public static d128 d128_roundToIntegralTiesToAway_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctx, true);
    }

    public static d128 d128_roundToIntegralTowardZero_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctx, true);
    }

    public static d128 d128_roundToIntegralTowardPositive_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctx, true);
    }

    public static d128 d128_roundToIntegralTowardNegative_ctx(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctx, true);
    }

    // --- roundToIntegralExact (SignalInexact form) ---

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `tiesToEven`,
    // exposed here as `roundToIntegralTiesToEvenSignalInexact`.
    public static d128 d128_roundToIntegralTiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `tiesToAway`,
    // exposed here as `roundToIntegralTiesToAwaySignalInexact`.
    public static d128 d128_roundToIntegralTiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardZero`,
    // exposed here as `roundToIntegralTowardZeroSignalInexact`.
    public static d128 d128_roundToIntegralTowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardPositive`,
    // exposed here as `roundToIntegralTowardPositiveSignalInexact`.
    public static d128 d128_roundToIntegralTowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact` under `towardNegative`,
    // exposed here as `roundToIntegralTowardNegativeSignalInexact`.
    public static d128 d128_roundToIntegralTowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctxnull, false);
    }

    // IEEE 754-2019 Section 5.3.1 `roundToIntegralExact`, exposed here as
    // `roundToIntegralSignalInexact`. Rounds to integral using the
    // supplied context's ambient rounding direction and signals
    // `inexact` when the result differs from `x`.
    public static d128 d128_roundToIntegralSignalInexact(d128 x, context ctx)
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
    public static d128 roundToIntegral128_ctxnull(d128 x, Round rounding, context? ctxnull, bool suppressInexact)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs). The
            // fix needs the inexact flag even when the caller suppresses it.
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, tz, false);
            d128 r = round05Up_fromTowardZero(t, tz.flags.isSet(Exception754.INEXACT));
            if (suppressInexact)
            {
                tz.flags.clear(Exception754.INEXACT);
            }
            round05Up_mergeFlags_ctxnull(tz.flags, ctxnull);
            return r;
        }
        // Classify at entry (work order §2): the qExp >= 0 arm below returns
        // the operand verbatim, so it must be the canonical encoding.
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isCanonicalFinite(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return roundToIntegral128_ctxnull(x, rounding, ctxnull, suppressInexact);
            }
        }
        if (d128_isNAN(x))
        {
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        if (!d128_isFIN(x) || d128_qExp(x) >= 0)
        {
            return x;
        }
        bool xSign = d128_signFlag(x);
        if (d128_isZER(x))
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
                res = Residue.LT_HALF;
            }
            else
            {
                U128 xU128 = d128_u128(x);
                res = residueFromDecadeWithDigitLen_128(xU128.dw0, xU128.dw1, xDigitLen);
                verify("", res != Residue.EXACT);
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
    public static long d128_toInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToAway`.
    public static long d128_toInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardZero`.
    public static long d128_toInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardPositive`.
    public static long d128_toInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardNegative`.
    public static long d128_toInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToEven`.
    public static long d128_toInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToAway`.
    public static long d128_toInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardZero`.
    public static long d128_toInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardPositive`.
    public static long d128_toInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardNegative`.
    public static long d128_toInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
    }

    // `convertToInteger` (signed) in any rounding direction, including the GDAS
    // extensions that have no IEEE 754 named operation (round-up, round-05up).
    public static long d128_toInt64_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, rounding, true, ctxnull);
    }

    // `convertToIntegerExact` (signed) in any rounding direction.
    public static long d128_toInt64SignalInexact_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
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
    public static long d128ConvertToInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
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
            if (tz.flags.isSet(Exception754.INVALID_OPERATION))
            {
                round05Up_mergeFlags_ctxnull(tz.flags, ctxnull);
                return r;
            }
            if (suppressInexact)
            {
                c05.flags.clear(Exception754.INEXACT);
            }
            round05Up_mergeFlags_ctxnull(c05.flags, ctxnull);
            return r;
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isCanonicalFinite(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return d128ConvertToInt64_ctxnull(x, rounding, suppressInexact, ctxnull);
            }
        }
        if (d128_isFIN(x))
        {
            long signMask = (long)d128_signMask(x);
            bool sign = d128_signFlag(x);
            int qExp = d128_qExp(x);
            long dw0 = d128_coeffLo64(x);

            if (d128_isZER(x))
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
                        res = Residue.LT_HALF;
                    }
                    else
                    {
                        U128 xU128 = d128_u128(x);
                        res = residueFromDecadeWithDigitLen_128(xU128.dw0, xU128.dw1, xDigitLen);
                        verify("", res != Residue.EXACT);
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
                        if (!suppressInexact && res != Residue.EXACT && ctxnull != null)
                        {
                            ctxSignalInexact_ctxnull(ctxnull, x);
                        }
                        return ret;
                    }
                }
            }
        }
        ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_CONVERT_NON_FINITE_TO_INTEGER, d128.D128_QNAN0);
        return minInt64;
    }

    /// `true` iff `x` is finite and `long.MinValue <= x <= long.MaxValue`.
    public static bool d128_fitsInt64(d128 x)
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
    public static bool d128_fitsUInt64(d128 x)
    {
        if (!d128_isFinite(x))
        {
            return false;
        }
        bool nonNegative = (d128_isZER(x) || !d128_isNegative(x));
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
    public static ulong d128ConvertToUInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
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
            ctxSignalInvalidOperation_ctxnull(ctxnull, InvalidCause.CAUSE_CONVERT_NON_FINITE_TO_INTEGER, d128.D128_QNAN0);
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
    public static ulong d128_toUInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTiesToAway` (unsigned).
    public static ulong d128_toUInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardZero` (unsigned).
    //
    // Truncate `x` toward zero to a `ulong`; `0` + `invalidOperation` when NaN,
    // infinite, negative (magnitude >= 1), or `>= 2^64`.
    public static ulong d128_toUInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        // Truncate first (exact range test); fitsUInt64 guarantees the integral magnitude
        // coeff*10^qExp < 2^64.
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardPositive` (unsigned).
    public static ulong d128_toUInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerTowardNegative` (unsigned).
    public static ulong d128_toUInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToEven` (unsigned).
    public static ulong d128_toUInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTiesToAway` (unsigned).
    public static ulong d128_toUInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardZero` (unsigned).
    public static ulong d128_toUInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardPositive` (unsigned).
    public static ulong d128_toUInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    // IEEE 754-2019 Section 5.4.1 `convertToIntegerExactTowardNegative` (unsigned).
    public static ulong d128_toUInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
    }

    // `convertToInteger` (unsigned) in any rounding direction, including the GDAS
    // extensions that have no IEEE 754 named operation (round-up, round-05up).
    public static ulong d128_toUInt64_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, rounding, true, ctxnull);
    }

    // `convertToIntegerExact` (unsigned) in any rounding direction.
    public static ulong d128_toUInt64SignalInexact_rnd_ctxnull(d128 x, Round rounding, context? ctxnull)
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

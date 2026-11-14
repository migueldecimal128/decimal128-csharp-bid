// IEEE 754-2019 §5.3.1 roundToIntegral{*} and §5.4.1 convertToInteger{*} (Int64).
// suppressInexact distinguishes the roundToIntegral{Rule} forms (no inexact
// signal) from the Exact/SignalInexact forms. The Int64 out-of-range / non-finite
// sentinel is Int64.MinValue (Intel bid128_to_int64_* convention).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.D128NonComputational;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.RoundOps;
using static Decimal128.Internal.D128NextUpDown;
using static Decimal128.Internal.ResidueCore;
using static Decimal128.Internal.DivPow10;
using static Decimal128.Internal.context;
using static Decimal128.Internal.PrimitiveTables;

namespace Decimal128.Internal;

internal static class D128ToIntegral
{
    private const long minInt64 = long.MinValue;

    // --- roundToIntegral{Rule} (value form; no inexact signal) ---

    public static d128 d128_roundToIntegral(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null, true);

    public static d128 d128_roundToIntegral_rnd(d128 x, Round rounding) => roundToIntegral128_ctxnull(x, rounding, null, true);

    public static d128 d128_roundToIntegralTiesToEven(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, null, true);

    public static d128 d128_roundToIntegralTiesToAway(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, null, true);

    public static d128 d128_roundToIntegralTowardZero(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, null, true);

    public static d128 d128_roundToIntegralTowardPositive(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, null, true);

    public static d128 d128_roundToIntegralTowardNegative(d128 x) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, null, true);

    public static d128 d128_roundToIntegralTiesToEven_ctx(d128 x, context ctx) => roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctx, true);

    public static d128 d128_roundToIntegralTiesToAway_ctx(d128 x, context ctx) => roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctx, true);

    public static d128 d128_roundToIntegralTowardZero_ctx(d128 x, context ctx) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctx, true);

    public static d128 d128_roundToIntegralTowardPositive_ctx(d128 x, context ctx) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctx, true);

    public static d128 d128_roundToIntegralTowardNegative_ctx(d128 x, context ctx) => roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctx, true);

    // --- roundToIntegralExact (SignalInexact form) ---

    public static d128 d128_roundToIntegralTiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_EVEN, ctxnull, false);
    }

    public static d128 d128_roundToIntegralTiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TIES_TO_AWAY, ctxnull, false);
    }

    public static d128 d128_roundToIntegralTowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_ZERO, ctxnull, false);
    }

    public static d128 d128_roundToIntegralTowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, ctxnull, false);
    }

    public static d128 d128_roundToIntegralTowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return roundToIntegral128_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, ctxnull, false);
    }

    public static d128 d128_roundToIntegralSignalInexact(d128 x, context ctx)
    {
        return roundToIntegral128_ctxnull(x, ctx.round, ctx, false);
    }

    public static d128 roundToIntegral128_ctxnull(d128 x, Round rounding, context? ctxnull, bool suppressInexact)
    {
        // Classify at entry (work order §2): the qExp >= 0 arm below returns
        // the operand verbatim, so it must be the canonical encoding.
        x = d128_canonicalized(x);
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

    public static long d128_toInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    public static long d128_toInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    public static long d128_toInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    public static long d128_toInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    public static long d128_toInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    public static long d128_toInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    public static long d128_toInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    public static long d128_toInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    public static long d128_toInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    public static long d128_toInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
    }

    public static long d128ConvertToInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
    {
        x = d128_canonicalized(x); // classify at entry (work order §2)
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

    /// <summary>True iff x is finite and Int64.MinValue &lt;= x &lt;= Int64.MaxValue.</summary>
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

    /// <summary>True iff x is finite, non-negative (accepting -0), and x &lt;= UInt64.MaxValue.</summary>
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

    // convertToUInt64 core. Unlike the signed kernel's inline range logic, the
    // unsigned kernel is round-first-then-fits-on-result: round QUIETLY in the
    // requested direction, then range-check the rounded value with fitsUInt64.
    // NaN/infinity survive rounding as non-finite and are rejected by fitsUInt64,
    // so the out-of-range branch is the single INVALID signal (an sNaN is quieted
    // by the round without a separate signal -- the invalid it deserves is raised
    // below). Rounding first makes the range test exact AND direction-dependent:
    // a value in (-1, 0] rounds to 0 (valid) while -0.7 toward-negative rounds to
    // -1 (invalid), and 2^64-0.5 fits toward-zero but overflows toward-positive.
    // Invalid and inexact are mutually exclusive (IEEE): inexact is never raised
    // on the out-of-range/non-finite path.
    public static ulong d128ConvertToUInt64_ctxnull(d128 x, Round rounding, bool suppressInexact, context? ctxnull)
    {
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

    public static ulong d128_toUInt64TiesToEven_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, true, ctxnull);
    }

    public static ulong d128_toUInt64TiesToAway_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, true, ctxnull);
    }

    // convertToUInt64 (toward zero): truncate first (exact range test); fitsUInt64
    // guarantees the integral magnitude coeff*10^qExp < 2^64. NaN/inf/negative/
    // overflow -> 0 + invalidOperation; quiet on a discarded fraction.
    public static ulong d128_toUInt64TowardZero_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, true, ctxnull);
    }

    public static ulong d128_toUInt64TowardPositive_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, true, ctxnull);
    }

    public static ulong d128_toUInt64TowardNegative_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, true, ctxnull);
    }

    public static ulong d128_toUInt64TiesToEvenSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_EVEN, false, ctxnull);
    }

    public static ulong d128_toUInt64TiesToAwaySignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TIES_TO_AWAY, false, ctxnull);
    }

    public static ulong d128_toUInt64TowardZeroSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_ZERO, false, ctxnull);
    }

    public static ulong d128_toUInt64TowardPositiveSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_POSITIVE, false, ctxnull);
    }

    public static ulong d128_toUInt64TowardNegativeSignalInexact_ctxnull(d128 x, context? ctxnull)
    {
        return d128ConvertToUInt64_ctxnull(x, Round.ROUND_TOWARD_NEGATIVE, false, ctxnull);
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

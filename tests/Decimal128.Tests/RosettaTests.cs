using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;

namespace Decimal128.Tests;


public partial class RosettaTests
{
    private readonly ITestOutputHelper output;


    public RosettaTests(ITestOutputHelper output)
    {
        this.output = output;
    }


    private static (Outcome, string) dispatch(RosettaCase c)
    {
        // R-7: an operand count that doesn't fit the op is a failure naming the line,
        // never a silent drop. Skip-list the line (with a reason) to accept it.
        if (!fitOperands(c))
        {
            if (!rosettaArity.TryGetValue(c.Operation, out int arity))
            {
                return (Outcome.Fail, "no dispatch arm for " + c.Operation);
            }
            return (Outcome.Fail, $"operand count {c.Operands.Count} does not fit op \"{c.Operation}\" (arity {arity})");
        }
        switch (c.Operation)
        {
            case "d128_toString":
                return checkFormat(c, D128Print.FORMAT_AUTO);
            case "d128_toExpString":
                return checkFormat(c, D128Print.FORMAT_EXPONENTIAL);
            case "d128_toEngString":
                return checkFormat(c, D128Print.FORMAT_ENGINEERING);
            case "d128_toRawString":
                return checkFormat(c, D128Print.FORMAT_COEFFICIENT_QEXP);
            case "d128_isSigned":
                return checkPredicate(c, d128.d128_signFlag);
            case "d128_isInf":
                return checkPredicate(c, d128.d128_isINF);
            case "d128_isFinite":
                return checkPredicate(c, d128.d128_isFIN);
            case "d128_isNaN":
                return checkPredicate(c, d128.d128_isNAN);
            case "d128_isSignaling":
                return checkPredicate(c, d128.d128_isSNAN);
            case "d128_isQNaN":
                return checkPredicate(c, d128.d128_isQNAN);
            case "d128_isNormal":
                return checkPredicate(c, d128.d128_isNormal);
            case "d128_isSubnormal":
                return checkPredicate(c, d128.d128_isSubnormal);
            case "d128_isZero":
                return checkPredicate(c, d128.d128_isZER);
            case "d128_fitsInt64":
                return checkPredicate(c, D128ToIntegral.d128_fitsInt64);
            case "d128_fitsUInt64":
                return checkPredicate(c, D128ToIntegral.d128_fitsUInt64);
            case "d128_add_ctx":
            case "add":
                return checkBinaryCtx(c, d128.d128_add_ctx);
            case "d128_subtract_ctx":
            case "subtract":
                return checkBinaryCtx(c, d128.d128_subtract_ctx);
            case "d128_multiply_ctx":
            case "multiply":
                return checkBinaryCtx(c, d128.d128_multiply_ctx);
            case "d128_divide_ctx":
            case "divide":
                return checkBinaryCtx(c, d128.d128_divide_ctx);
            case "d128_compare_ctx":
            case "compare":
                return checkCompareCtx(c, false);
            case "d128_compareSignaling_ctx":
            case "comparesig":
                return checkCompareCtx(c, true);
            case "d128_isEqual_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isEqual_ctx);
            case "d128_isLess_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLess_ctx);
            case "d128_isGreater_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreater_ctx);
            case "d128_isGreaterEqual_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreaterEqual_ctx);
            case "d128_isGreaterUnordered_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreaterUnordered_ctx);
            case "d128_isLessEqual_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLessEqual_ctx);
            case "d128_isLessUnordered_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLessUnordered_ctx);
            case "d128_isNotEqual_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotEqual_ctx);
            case "d128_isNotGreater_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotGreater_ctx);
            case "d128_isNotLess_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotLess_ctx);
            case "d128_isOrdered_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isOrdered_ctx);
            case "d128_isUnordered_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isUnordered_ctx);
            case "d128_isGreaterSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreaterSignaling_ctx);
            case "d128_isGreaterEqualSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreaterEqualSignaling_ctx);
            case "d128_isGreaterUnorderedSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isGreaterUnorderedSignaling_ctx);
            case "d128_isLessSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLessSignaling_ctx);
            case "d128_isLessEqualSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLessEqualSignaling_ctx);
            case "d128_isLessUnorderedSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isLessUnorderedSignaling_ctx);
            case "d128_isNotGreaterSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotGreaterSignaling_ctx);
            case "d128_isNotLessSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotLessSignaling_ctx);
            case "d128_isEqualSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isEqualSignaling_ctx);
            case "d128_isNotEqualSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isNotEqualSignaling_ctx);
            case "d128_isOrderedSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isOrderedSignaling_ctx);
            case "d128_isUnorderedSignaling_ctx":
                return checkBinaryBoolCtx(c, D128ArithCompare.d128_isUnorderedSignaling_ctx);
            case "d128_divideInteger_ctx":
            case "divideint":
                return checkBinaryCtx(c, D128ArithDiv.d128_divideInteger_ctx);
            case "d128_fma_ctx":
            case "fma":
                return checkTernaryCtx(c, D128ArithFma.d128_fma_ctx);
            case "d128_remainderTrunc_ctx":
            case "remainder":
                return checkBinaryCtx(c, D128ArithDiv.d128_remainderTrunc_ctx);
            case "d128_remainderNear_ctx":
            case "remaindernear":
                return checkBinaryCtx(c, D128ArithDiv.d128_remainderNear_ctx);
            case "d128_roundToIntegralSignalInexact":
            case "tointegralx":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralSignalInexact);
            case "d128_round_integral_nearest_even":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTiesToEven_ctx);
            case "d128_round_integral_nearest_away":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTiesToAway_ctx);
            case "d128_round_integral_zero":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardZero_ctx);
            case "d128_round_integral_positive":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardPositive_ctx);
            case "d128_round_integral_negative":
                return checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardNegative_ctx);
            case "d128_sqrt_ctx":
            case "squareroot":
                return checkUnaryCtx(c, D128Sqrt.d128_sqrt_ctx);
            case "d128_square_ctx":
                return checkUnaryCtx(c, D128ArithMul.d128_square_ctx);
            case "d128_pow_ctx":
                return checkBinaryCtx(c, D128Pow.d128_pow_ctx);
            case "d128_pown_ctx":
                return checkIntExpCtx(c, D128Pown.d128_pown_ctx);
            case "d128_rootn_ctx":
                return checkIntExpCtx(c, D128Rootn.d128_rootn_ctx);
            case "d128_compound_ctx":
                return checkIntExpCtx(c, D128Compound.d128_compound_ctx);
            case "d128_exp_ctx":
                return checkUnaryCtx(c, D128Exp.d128_exp_ctx);
            case "d128_exp10_ctx":
                return checkUnaryCtx(c, D128Exp.d128_exp10_ctx);
            case "d128_ln_ctx":
                return checkUnaryCtx(c, D128Log.d128_ln_ctx);
            case "d128_log10_ctx":
                return checkUnaryCtx(c, D128Log.d128_log10_ctx);
            case "d128_lnp1_ctx":
                return checkUnaryCtx(c, D128LogP1ExpM1.d128_lnp1_ctx);
            case "d128_log2p1_ctx":
                return checkUnaryCtx(c, D128LogP1ExpM1.d128_log2p1_ctx);
            case "d128_log10p1_ctx":
                return checkUnaryCtx(c, D128LogP1ExpM1.d128_log10p1_ctx);
            case "d128_expm1_ctx":
                return checkUnaryCtx(c, D128LogP1ExpM1.d128_expm1_ctx);
            case "d128_exp10m1_ctx":
                return checkUnaryCtx(c, D128LogP1ExpM1.d128_exp10m1_ctx);
            case "d128_stripTrailingZeros":
            case "reduce":
                return checkUnaryCtx(c, (x, ctx) => D128StripTrailingZeros.d128_stripTrailingZeros_ctx(x, 6176, ctx));
            case "d128_quantize_ctxnull":
            case "quantize":
                return checkBinaryCtx(c, D128Quantize.d128_quantize_ctx);
            case "d128_logB_ctxnull":
            case "logb":
                return checkUnaryCtx(c, D128LogBScaleB.d128_logB_ctxnull);
            case "d128_scaleB_ctxnull":
            case "scaleb":
                return checkScaleB(c);
            case "d128_isSameQuantum":
            case "samequantum":
                return checkBinaryBoolCtx(c, (x, y, _) => D128LogBScaleB.d128_isSameQuantum(x, y));
            case "d128_minimum_ctx":
                return checkBinaryCtx(c, D128MinMax.d128_minimum_ctx);
            case "d128_maximum_ctx":
                return checkBinaryCtx(c, D128MinMax.d128_maximum_ctx);
            case "d128_minimumMagnitude_ctx":
                return checkBinaryCtx(c, D128MinMax.d128_minimumMagnitude_ctx);
            case "d128_maximumMagnitude_ctx":
                return checkBinaryCtx(c, D128MinMax.d128_maximumMagnitude_ctx);
            case "d128_minimumNumber_ctx":
            case "min":
                return checkMinMaxNumber(c, D128MinMax.d128_minimumNumber_ctx);
            case "d128_maximumNumber_ctx":
            case "max":
                return checkMinMaxNumber(c, D128MinMax.d128_maximumNumber_ctx);
            case "d128_minimumMagnitudeNumber_ctx":
            case "minmag":
                return checkMinMaxNumber(c, D128MinMax.d128_minimumMagnitudeNumber_ctx);
            case "d128_maximumMagnitudeNumber_ctx":
            case "maxmag":
                return checkMinMaxNumber(c, D128MinMax.d128_maximumMagnitudeNumber_ctx);
            case "d128_totalOrder":
                return checkBinaryBoolCtx(c, (x, y, _) => D128TotalOrder.d128_isTotallyOrdered(x, y));
            case "d128_totalOrderMag":
                return checkBinaryBoolCtx(c, (x, y, _) => D128TotalOrder.d128_isTotallyOrderedMag(x, y));
            case "comparetotal":
                return checkCompareInt(c, D128TotalOrder.d128_compareTotal);
            case "comparetotmag":
                return checkCompareInt(c, D128TotalOrder.d128_compareTotalMag);
            case "d128_nextUp_ctxnull":
            case "nextplus":
                return checkUnaryCtx(c, D128NextUpDown.d128_nextUp_ctxnull);
            case "d128_nextDown_ctxnull":
            case "nextminus":
                return checkUnaryCtx(c, D128NextUpDown.d128_nextDown_ctxnull);
            case "d128_copy":
            case "copy":
                return checkUnaryQuiet(c, d128.d128_copy);
            case "d128_abs":
            case "copyabs":
                return checkUnaryQuiet(c, d128.d128_abs);
            case "d128_negate":
            case "copynegate":
                return checkUnaryQuiet(c, d128.d128_negate);
            case "d128_copySign":
            case "copysign":
                return checkBinaryQuiet(c, d128.d128_copySign);
            case "d128_ieeeClass":
            case "class":
                return checkClass(c);
            case "d128_canonical":
            case "canonical":
                return checkUnaryQuiet(c, d128.d128_copy);
            case "apply":
                return dispatchApply(c);
            case "d128_quantexp":
                return checkQuantExp(c);
            case "d128_to_int64_rnint":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TiesToEven_ctxnull);
            case "d128_to_int64_rninta":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TiesToAway_ctxnull);
            case "d128_to_int64_ceil":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardPositive_ctxnull);
            case "d128_to_int64_floor":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardNegative_ctxnull);
            case "d128_to_int64_int":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardZero_ctxnull);
            case "d128_to_int64_xrnint":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TiesToEvenSignalInexact_ctxnull);
            case "d128_to_int64_xrninta":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TiesToAwaySignalInexact_ctxnull);
            case "d128_to_int64_xceil":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardPositiveSignalInexact_ctxnull);
            case "d128_to_int64_xfloor":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardNegativeSignalInexact_ctxnull);
            case "d128_to_int64_xint":
                return checkToInt64(c, D128ToIntegral.d128_toInt64TowardZeroSignalInexact_ctxnull);
            case "d128_to_uint64_rnint":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TiesToEven_ctxnull);
            case "d128_to_uint64_rninta":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TiesToAway_ctxnull);
            case "d128_to_uint64_ceil":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardPositive_ctxnull);
            case "d128_to_uint64_floor":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardNegative_ctxnull);
            case "d128_to_uint64_int":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardZero_ctxnull);
            case "d128_to_uint64_xrnint":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TiesToEvenSignalInexact_ctxnull);
            case "d128_to_uint64_xrninta":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TiesToAwaySignalInexact_ctxnull);
            case "d128_to_uint64_xceil":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardPositiveSignalInexact_ctxnull);
            case "d128_to_uint64_xfloor":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardNegativeSignalInexact_ctxnull);
            case "d128_to_uint64_xint":
                return checkToUInt64(c, D128ToIntegral.d128_toUInt64TowardZeroSignalInexact_ctxnull);
            // decimal64 -> decimal128 widening decode (exact). The operand is a
            // 16-hex bid64/dpd64 word in brackets, parsed op-specifically (not the
            // generic decodeOperand, which expects 32-hex bid128 / #dpd128 /
            // decimal); the exact widening subset never rounds or signals.
            case "d128_from_bid64":
                return checkFromDecimal64(c, BidSerde.d128_from_bid64);
            case "d128_from_dpd64":
                return checkFromDecimal64(c, DpdSerde.d128_from_dpd64);
            // decimal character sequence -> decimal128 (strict parse). Native-only.
            // The operand is the RAW string, taken verbatim (NOT the generic
            // decodeOperand, whose failure case is deliberately un-parseable). A
            // FAIL result asserts the strict parser rejects it; otherwise the parsed
            // value is compared bitwise against the decoded expected.
            case "d128_parse":
                return checkParse(c);

            // dectest computational abs / minus (value-only, as in Swift: dectest's
            // abs/minus quiet a NaN and signal on sNaN; those lines are skip-listed).
            case "abs":
                return checkUnaryValueOnly(c, d128.d128_abs);
            case "minus":
                return checkUnaryValueOnly(c, d128.d128_negate);
            // dectest to-string conversions: the operand is parsed in the case's
            // context (rounding to 34 digits and raising flags), then rendered.
            case "tosci":
                return checkDectestFormat(c, D128Print.FORMAT_AUTO);
            case "toeng":
                return checkDectestFormat(c, D128Print.FORMAT_ENGINEERING);

            // Intel-only conversions (RosettaCoveragePartitionWorkOrder.md Phase 1).
            case "from_int64":
                if (!long.TryParse(c.Operands[0], out long i64)) return (Outcome.Fail, "non-integer from_int64 operand");
                return checkValueFlags(c, d128.d128_fromInt64(i64), "");
            case "from_uint64":
                if (!ulong.TryParse(c.Operands[0], out ulong u64)) return (Outcome.Fail, "non-integer from_uint64 operand");
                return checkValueFlags(c, d128.d128_fromUInt64(u64), "");
            case "parse_ctx":
            {
                // Rounding parse: rounds to 34 digits in the case's mode, raises flags.
                // A rejected string yields NaN (+ invalid).
                var ctx = context.newContextRound(roundingFromToken(c.Rounding));
                var (z, ok) = D128Parse.d128_parse_ctx(c.Operands[0], ctx);
                return checkValueFlags(c, ok ? z : d128.D128_QNAN0, ctx.exceptionLetters());
            }
            case "round_integral_mode":
                // Quiet round-to-integral in the case's rounding direction.
                return c.Rounding switch
                {
                    "TOWARD_NEGATIVE" => checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardNegative_ctx),
                    "TOWARD_POSITIVE" => checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardPositive_ctx),
                    "TOWARD_ZERO" => checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTowardZero_ctx),
                    "TIES_TO_AWAY" => checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTiesToAway_ctx),
                    _ => checkUnaryCtx(c, D128ToIntegral.d128_roundToIntegralTiesToEven_ctx),
                };
            case "to_int64_xmode":
                // Convert to Int64, signaling inexact, in the case's rounding direction.
                return c.Rounding switch
                {
                    "TOWARD_NEGATIVE" => checkToInt64(c, D128ToIntegral.d128_toInt64TowardNegativeSignalInexact_ctxnull),
                    "TOWARD_POSITIVE" => checkToInt64(c, D128ToIntegral.d128_toInt64TowardPositiveSignalInexact_ctxnull),
                    "TOWARD_ZERO" => checkToInt64(c, D128ToIntegral.d128_toInt64TowardZeroSignalInexact_ctxnull),
                    "TIES_TO_AWAY" => checkToInt64(c, D128ToIntegral.d128_toInt64TiesToAwaySignalInexact_ctxnull),
                    _ => checkToInt64(c, D128ToIntegral.d128_toInt64TiesToEvenSignalInexact_ctxnull),
                };
            default:
                // An included op with no dispatch arm is a failure, not a gap (R-7).
                return (Outcome.Fail, "no dispatch arm for " + c.Operation);
        }
    }

    // Compare an already-computed result (bitwise) and the raised flags.
    private static (Outcome, string) checkValueFlags(RosettaCase c, d128 z, string flags)
    {
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && flags == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={flags} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    // A unary op compared on the value only (bitwise).
    private static (Outcome, string) checkUnaryValueOnly(RosettaCase c, Func<d128, d128> op)
    {
        d128 z = op(decodeOperand(c.Operands[0]));
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected))
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)}");
    }

    // Parse the operand in the case's context (round + flags), render it, and compare
    // the string and the parse flags.
    private static (Outcome, string) checkDectestFormat(RosettaCase c, int style)
    {
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        var (x, ok) = D128Parse.d128_parse_ctx(c.Operands[0], ctx);
        string got = D128Print.d128_format(ok ? x : d128.D128_QNAN0, style);
        if (got == c.Result && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {c.Result} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkFormat(RosettaCase c, int style)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        string got = D128Print.d128_format(decodeOperand(c.Operands[0]), style);
        if (got == c.Result && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkPredicate(RosettaCase c, Func<d128, bool> pred)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        string got = pred(decodeOperand(c.Operands[0])) ? "1" : "0";
        if (got == c.Result)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkBinaryCtx(RosettaCase c, Func<d128, d128, context, d128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 z = op(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]), ctx);

        if (c.Src == Source.Fptest)
        {
            if (c.Result == "#")
            {
                return verifyFptestFlags(ctx.exceptionLetters(), c.ExpectedFlags);
            }
            d128 expected = decodeOperand(c.Result);
            if (d128.d128_bitwiseEQ(z, expected))
            {
                return verifyFptestFlags(ctx.exceptionLetters(), c.ExpectedFlags);
            }
            int? delta = trapWrapDelta(c, z, ctx.isOverflow());
            if (delta.HasValue)
            {
                d128 unwrapped = D128LogBScaleB.d128_scaleB_ctxnull(expected, delta.Value, ctx);
                if (d128.d128_bitwiseEQ(unwrapped, z))
                {
                    return (Outcome.Pass, "");
                }
                return (Outcome.Fail, $"trap-unwrap mismatch: unwrapped {D128Print.d128_format(unwrapped, D128Print.FORMAT_COEFFICIENT_QEXP)} vs obs {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)}");
            }
            return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)}");
        }
        else
        {
            d128 expected = decodeOperand(c.Result);
            if (c.Src == Source.Intel)
            {
                expected = intelNanBinary(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]), expected);
            }
            if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
        }
    }

    private static (Outcome, string) verifyFptestFlags(string obsFlags, string expFlags)
    {
        string obsSinU = removingChar(obsFlags, 'u');
        string expSinU = removingChar(expFlags, 'u');
        if (obsFlags.Contains('u') && !expFlags.Contains('u'))
        {
            return (Outcome.Fail, $"reported underflow but fptest did not: obs '{obsFlags}' exp '{expFlags}'");
        }
        if (obsSinU != expSinU)
        {
            return (Outcome.Fail, $"flags obs: '{obsFlags}' exp: '{expFlags}' (u-stripped)");
        }
        return (Outcome.Pass, "");
    }

    private static string removingChar(string s, char c)
    {
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (ch != c) sb.Append(ch);
        }
        return sb.ToString();
    }

    private const int trapWrapBias = 9216;

    /// The fptest trap un-wrap for the public-API (wrapper) runner
    /// (WrapperSkipParityWorkOrder.md WS-2): the same delta and scaleB as the core
    /// path above, with values crossing as public BID128 patterns. Returns the
    /// un-wrapped expected value, or null if the line is not a trapped
    /// overflow/underflow (then the value compares as written). On non-null the
    /// caller asserts the value only — trapped flags follow 1985 conventions.
    internal static UInt128? fptestTrapUnwrapPublic(RosettaCase tc, UInt128 observed, UInt128 expected, bool overflowed)
    {
        int? delta = trapWrapDelta(tc, BidSerde.d128_from_bid128(new U128(observed)), overflowed);
        if (!delta.HasValue)
        {
            return null;
        }
        var ctx = context.newContextRound(roundingFromToken(tc.Rounding));
        d128 unwrapped = D128LogBScaleB.d128_scaleB_ctxnull(BidSerde.d128_from_bid128(new U128(expected)), delta.Value, ctx);
        return BidSerde.d128_to_bid128(unwrapped).Value;
    }

    private static int? trapWrapDelta(RosettaCase tc, d128 observed, bool overflowed)
    {
        string traps = tc.Traps;
        if (traps.Contains('o') && tc.ExpectedFlags.Contains('o') && overflowed)
        {
            return trapWrapBias;
        }
        if (traps.Contains('u') && tc.ExpectedFlags.Contains('u')
            && d128.d128_isFinite(observed) && !d128.d128_isNormal(observed))
        {
            return -trapWrapBias;
        }
        return null;
    }

    private static (Outcome, string) checkBinaryQuiet(RosettaCase c, Func<d128, d128, d128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        d128 z = op(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]));
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags=\"\" want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    private static readonly string[] classStrings = new string[]
    {
        "sNaN", "NaN", "-Infinity", "-Normal", "-Subnormal", "-Zero", "+Zero", "+Subnormal", "+Normal", "+Infinity"
    };

    private static (Outcome, string) checkClass(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        int cls = d128.d128_ieeeClass(decodeOperand(c.Operands[0]));
        string got;
        bool match;
        if (c.Src == Source.Intel)
        {
            got = cls.ToString();
            match = got == c.Result;
        }
        else
        {
            got = classStrings[cls];
            match = got == c.Result;
        }
        if (match && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {c.Result}");
    }

    private static (Outcome, string) checkTernaryCtx(RosettaCase c, Func<d128, d128, d128, context, d128> op)
    {
        if (c.Operands.Count != 3) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 z = op(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]), decodeOperand(c.Operands[2]), ctx);
        d128 expected = decodeOperand(c.Result);
        if (c.Src == Source.Intel)
        {
            expected = intelNanTernary(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]), decodeOperand(c.Operands[2]), expected);
        }
        if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkUnaryCtx(RosettaCase c, Func<d128, context, d128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 z = op(decodeOperand(c.Operands[0]), ctx);
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    // Shared driver for the (base, int exponent) ctx ops: pown, rootn, compound.
    private static (Outcome, string) checkIntExpCtx(RosettaCase c, System.Func<d128, int, context, d128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        if (!int.TryParse(c.Operands[1], out int n)) return (Outcome.Unsupported, "non-integer exponent");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 z = op(decodeOperand(c.Operands[0]), n, ctx);
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkCompareCtx(RosettaCase c, bool signaling)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 x = decodeOperand(c.Operands[0]);
        d128 y = decodeOperand(c.Operands[1]);
        int code = signaling ? D128ArithCompare.d128_comparePartialSignaling_ctx(x, y, ctx) : D128ArithCompare.d128_comparePartial_ctx(x, y, ctx);
        bool match;
        string got;
        if (code == D128ArithCompare.CMP754_UNORDERED)
        {
            d128 gotNaN = context.ctxNanOperand2_ctxnull(null, x, y);
            match = d128.d128_bitwiseEQ(gotNaN, decodeOperand(c.Result));
            got = D128Print.d128_format(gotNaN, D128Print.FORMAT_AUTO);
        }
        else
        {
            int n = code - 1;
            if (c.Result.Length > 0 && (c.Result[0] == '#' || c.Result[0] == '['))
            {
                got = D128Print.d128_format(d128.d128_fromInt64(n), D128Print.FORMAT_COEFFICIENT_QEXP);
                match = d128.d128_bitwiseEQ(d128.d128_fromInt64(n), decodeOperand(c.Result));
            }
            else
            {
                got = n.ToString();
                match = got == c.Result;
            }
        }
        if (match && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {c.Result} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkBinaryBoolCtx(RosettaCase c, Func<d128, d128, context, bool> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        string got = op(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]), ctx) ? "1" : "0";
        if (got == c.Result && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {c.Result} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) dispatchApply(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        d128 val = decodeOperand(c.Operands[0]);
        if (c.Result.StartsWith("#"))
        {
            U128 dpd = DpdSerde.d128_to_dpd128(val);
            string got = $"#{dpd.dw1:X16}{dpd.dw0:X16}";
            if (string.Equals(got, c.Result, StringComparison.OrdinalIgnoreCase))
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"encode got {got} want {c.Result}");
        }
        else
        {
            string got = D128Print.d128_format(val, D128Print.FORMAT_AUTO);
            if (got == c.Result)
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"decode got {got} want {c.Result}");
        }
    }

    private static (Outcome, string) checkQuantExp(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        int got = D128LogBScaleB.d128_quantumInt_ctxnull(decodeOperand(c.Operands[0]), ctx);
        long expected = long.Parse(c.Result);
        if (got == expected && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {expected} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkToInt64(RosettaCase c, Func<d128, context, long> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        long got = op(decodeOperand(c.Operands[0]), ctx);
        long expected;
        if (!long.TryParse(c.Result, out expected))
        {
            expected = long.MinValue;
        }
        if (got == expected && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {expected} flags={c.ExpectedFlags}");
    }

    // Convert-to-UInt64 (directed, 5 directions x {quiet, signal-inexact}). The
    // expected result can exceed Int64.MaxValue (e.g. Intel's 2^63 invalid
    // sentinel), so parse it as ulong. On an invalid conversion the value is an
    // implementation-defined sentinel -- our core returns 0, Intel returns 2^63 --
    // so once the 'i' flag is raised only the flag is checked.
    private static (Outcome, string) checkToUInt64(RosettaCase c, Func<d128, context, ulong> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        ulong got = op(decodeOperand(c.Operands[0]), ctx);
        ulong expected;
        if (!ulong.TryParse(c.Result, out expected))
        {
            expected = 0;
        }
        bool invalid = ctx.exceptionLetters().Contains('i');
        bool valueOK = (got == expected) || (invalid && got == 0);
        if (valueOK && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} flags={ctx.exceptionLetters()} want {expected} flags={c.ExpectedFlags}");
    }


    private static (Outcome, string) checkFromDecimal64(RosettaCase c, Func<ulong, d128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        d128 z = op(decode64Hex(c.Operands[0]));
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)}");
    }

    // Strict decimal-string -> decimal128 parse. The operand is the RAW input,
    // passed verbatim to the strict (failable) core entry d128_parse, which returns
    // (value, ok). A FAIL result asserts the parser rejects the input (ok==false);
    // otherwise the parsed value is compared bitwise to the decoded expected.
    private static (Outcome, string) checkParse(RosettaCase c)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        var (v, ok) = D128Parse.d128_parse(c.Operands[0]);
        if (c.Result == "FAIL")
        {
            // Reject expected: observed did-parse-succeed must be false.
            if (!ok)
            {
                return (Outcome.Pass, "");
            }
            return (Outcome.Fail, $"expected FAIL but parsed {D128Print.d128_format(v, D128Print.FORMAT_COEFFICIENT_QEXP)}");
        }
        // Success expected: poison sNaN0 on an impossible failure so it mismatches.
        d128 got = ok ? v : d128.D128_SNAN0;
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(got, expected) && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(got, D128Print.FORMAT_COEFFICIENT_QEXP)} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)}");
    }

    private static (Outcome, string) checkScaleB(RosettaCase c)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 val = decodeOperand(c.Operands[0]);
        if (!long.TryParse(c.Operands[1], out long n64))
        {
            return (Outcome.Unsupported, "non-integer exponent");
        }
        // Intel's scalbln carries exponents beyond int; any |n| that large saturates.
        int n = (int)Math.Clamp(n64, int.MinValue, int.MaxValue);
        d128 z = D128LogBScaleB.d128_scaleB_ctxnull(val, n, ctx);
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkCompareInt(RosettaCase c, Func<d128, d128, int> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Operands[0] == "#" || c.Operands[1] == "#")
        {
            return (Outcome.Unsupported, "conversion-syntax operand outside totalOrder domain");
        }
        int got = op(decodeOperand(c.Operands[0]), decodeOperand(c.Operands[1]));
        int expected;
        if (c.Result == "-1" || c.Result == "0" || c.Result == "1")
        {
            expected = int.Parse(c.Result);
        }
        else
        {
            d128 expVal = decodeOperand(c.Result);
            if (d128.d128_isNegative(expVal)) expected = -1;
            else if (d128.d128_isZER(expVal)) expected = 0;
            else expected = 1;
        }
        if (got == expected)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {got} want {expected}");
    }

    private static (Outcome, string) checkUnaryQuiet(RosettaCase c, Func<d128, d128> op)
    {
        if (c.Operands.Count != 1) return (Outcome.Unsupported, "bad operand count");
        d128 z = op(decodeOperand(c.Operands[0]));
        d128 expected = decodeOperand(c.Result);
        if (d128.d128_bitwiseEQ(z, expected) && c.ExpectedFlags == "")
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags=\"\" want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    private static (Outcome, string) checkMinMaxNumber(RosettaCase c, Func<d128, d128, context, d128> op)
    {
        if (c.Operands.Count != 2) return (Outcome.Unsupported, "bad operand count");
        if (c.Rounding == "UNSUPPORTED_ROUNDING") return (Outcome.Unsupported, "unsupported rounding");
        d128 x = decodeOperand(c.Operands[0]);
        d128 y = decodeOperand(c.Operands[1]);
        if ((d128.d128_isSNAN(x) && !d128.d128_isNAN(y)) || (d128.d128_isSNAN(y) && !d128.d128_isNAN(x)))
        {
            return (Outcome.Unsupported, "sNaN handling diverges: 754-2019 minimumNumber vs decNumber minNum");
        }
        var ctx = context.newContextRound(roundingFromToken(c.Rounding));
        d128 z = op(x, y, ctx);
        d128 expected = decodeOperand(c.Result);
        if (c.Src == Source.Intel)
        {
            bool isMax = c.Operation.Contains("max");
            expected = intelNanBinary(x, y, expected);
            expected = intelNumber(x, y, expected, isMax);
        }
        if (d128.d128_bitwiseEQ(z, expected) && ctx.exceptionLetters() == c.ExpectedFlags)
        {
            return (Outcome.Pass, "");
        }
        return (Outcome.Fail, $"got {D128Print.d128_format(z, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={ctx.exceptionLetters()} want {D128Print.d128_format(expected, D128Print.FORMAT_COEFFICIENT_QEXP)} flags={c.ExpectedFlags}");
    }

    /// The same Intel rewrites for the public-API (wrapper) runner
    /// (WrapperIntelNormalizeWorkOrder.md WN-2). Values cross the boundary as
    /// public BID128 patterns; only the *expected* value changes. Chosen by arity
    /// and op exactly as this runner's dispatch does: binary → NaN payload (then
    /// intelNumber for the min/max Number forms), ternary (fma) → ternary NaN
    /// payload.
    internal static UInt128 intelPublicExpected(string op, List<UInt128> operands, UInt128 expected)
    {
        d128 exp = BidSerde.d128_from_bid128(new U128(expected));
        d128 r = exp;
        if (operands.Count == 2)
        {
            d128 x = BidSerde.d128_from_bid128(new U128(operands[0]));
            d128 y = BidSerde.d128_from_bid128(new U128(operands[1]));
            r = intelNanBinary(x, y, exp);
            if (op == "d128_maximumNumber_ctx" || op == "d128_maximumMagnitudeNumber_ctx")
            {
                r = intelNumber(x, y, r, true);
            }
            else if (op == "d128_minimumNumber_ctx" || op == "d128_minimumMagnitudeNumber_ctx")
            {
                r = intelNumber(x, y, r, false);
            }
        }
        else if (operands.Count == 3)
        {
            d128 x = BidSerde.d128_from_bid128(new U128(operands[0]));
            d128 y = BidSerde.d128_from_bid128(new U128(operands[1]));
            d128 z = BidSerde.d128_from_bid128(new U128(operands[2]));
            r = intelNanTernary(x, y, z, exp);
        }
        return BidSerde.d128_to_bid128(r).Value;
    }

    private static d128 intelNanBinary(d128 op1, d128 op2, d128 expected)
    {
        // The shims model propagation CHOICES (Intel's x-first vs the port's
        // sNaN-first) over the data the operands represent; under identity
        // ingress the raw patterns must be classified here exactly as the
        // operator under test classifies them.
        op1 = d128.d128_canonicalized(op1);
        op2 = d128.d128_canonicalized(op2);
        if (!(d128.d128_isNAN(expected) && d128.d128_isNAN(op1) && d128.d128_isNAN(op2))) return expected;

        d128 intelChoice = d128.d128_quieted(op1);
        if (d128.d128_bitwiseEQ(expected, intelChoice))
        {
            if (d128.d128_isSNAN(op1)) return d128.d128_quieted(op1);
            if (d128.d128_isSNAN(op2)) return d128.d128_quieted(op2);
            return d128.d128_quieted(op1);
        }
        return expected;
    }

    private static d128 intelNanTernary(d128 op1, d128 op2, d128 op3, d128 expected)
    {
        op1 = d128.d128_canonicalized(op1); // classify raw operands — see intelNanBinary
        op2 = d128.d128_canonicalized(op2);
        op3 = d128.d128_canonicalized(op3);
        if (!d128.d128_isNAN(expected)) return expected;
        bool anyNaN = d128.d128_isNAN(op1) || d128.d128_isNAN(op2) || d128.d128_isNAN(op3);
        if (!anyNaN) return expected;

        d128 src = op3;
        if (d128.d128_isNAN(op2)) src = op2;
        if (d128.d128_isNAN(op1)) src = op1;
        d128 intelChoice = d128.d128_quieted(src);
        if (!d128.d128_bitwiseEQ(expected, intelChoice)) return expected;

        if (d128.d128_isSNAN(op1)) return d128.d128_quieted(op1);
        if (d128.d128_isSNAN(op2)) return d128.d128_quieted(op2);
        if (d128.d128_isSNAN(op3)) return d128.d128_quieted(op3);
        if (d128.d128_isNAN(op1)) return d128.d128_quieted(op1);
        if (d128.d128_isNAN(op2)) return d128.d128_quieted(op2);
        return d128.d128_quieted(op3);
    }

    private static readonly d128 zero = d128.d128_fromInt64(0);

    private static d128 intelNumber(d128 op1, d128 op2, d128 expected, bool isMax)
    {
        op1 = d128.d128_canonicalized(op1); // classify raw operands — see intelNanBinary
        op2 = d128.d128_canonicalized(op2);
        bool xNaN = d128.d128_isNAN(op1);
        bool yNaN = d128.d128_isNAN(op2);

        if (xNaN != yNaN && d128.d128_isNAN(expected))
        {
            if (xNaN && d128.d128_isSNAN(op1)) return op2;
            if (yNaN && d128.d128_isSNAN(op2)) return op1;
        }

        if (!xNaN && !yNaN &&
            D128ArithCompare.comparePartialQuiet754(op1, op2) == D128ArithCompare.CMP754_EQ &&
            D128ArithCompare.comparePartialQuiet754(op1, zero) != D128ArithCompare.CMP754_EQ &&
            !d128.d128_bitwiseEQ(op1, op2))
        {
            bool negative = D128ArithCompare.comparePartialQuiet754(op1, zero) == D128ArithCompare.CMP754_LT;
            bool wantLargerExponent = isMax ? !negative : negative;
            int e1 = D128LogBScaleB.d128_quantumInt_ctxnull(op1, null);
            int e2 = D128LogBScaleB.d128_quantumInt_ctxnull(op2, null);
            bool keepFirst = wantLargerExponent ? (e1 >= e2) : (e1 <= e2);
            return keepFirst ? op1 : op2;
        }

        return expected;
    }


    private static RosettaResult runRosetta(List<RosettaCase> cases)
    {
        var res = new RosettaResult { Total = cases.Count };
        foreach (var c in cases)
        {
            if (shouldSkip(c))
            {
                res.Total--;
                res.Skipped++;
                res.SkippedCases.Add(c.Text);
                continue;
            }
            var (outc, diag) = dispatch(c);
            switch (outc)
            {
                case Outcome.Pass:
                    res.Passed++;
                    break;
                case Outcome.Fail:
                    res.Failed++;
                    RosettaResult.tally(res.FailedByOp, c.Operation);
                    if (res.Failures.Count < 50)
                    {
                        res.Failures.Add(c.Text + " :: " + diag);
                    }
                    break;
                case Outcome.Unsupported:
                    res.Unsupported++;
                    RosettaResult.tally(res.UnsupportedByOp, c.Operation);
                    break;
            }
        }
        return res;
    }

    // native.index minus this port's exclusions (NativeCorpus.cs), one test per file.
    public static IEnumerable<object[]> NativeFiles => NativeRun.Files("core");

    [Theory]
    [MemberData(nameof(NativeFiles))]
    public void TestRosettaNative(string file)
    {
        NativeRun.Check("core", file, runRosetta, NativeRun.CoreNotExposed, output.WriteLine);
    }

    [Fact]
    public void TestRosettaNativeSelection()
    {
        NativeRun.CheckSelection("core", output.WriteLine);
    }

    [Fact]
    public void TestRosettaDectestEncode()
    {
        string path = Path.Combine(ResourcesPath, "dectest", "dqEncode.decTest");
        var cases = loadDectestFile(path);
        var r = runRosetta(cases);
        output.WriteLine($"dqEncode: {r.Total} cases - {r.Passed} passed, {r.Unsupported} unsupported, {r.Failed} failed");
        if (r.Failed != 0)
        {
            foreach (var fail in r.Failures)
            {
                output.WriteLine("FAIL: " + fail);
            }
        }
        Assert.Equal(0, r.Failed);
        Assert.True(r.Passed >= 368, $"dqEncode: {r.Passed} passed, floor 368"); // exact at D48 Phase 0b
    }

    [Fact]
    public void TestRosettaDectestAll()
    {
        // The full dectest file list (R-6), shared with the coverage fact.
        string dectestDir = Path.Combine(ResourcesPath, "dectest");
        var files = DectestFiles.Select(name => Path.Combine(dectestDir, name)).ToList();
        var total = new RosettaResult();
        foreach (var f in files)
        {
            if (Path.GetFileName(f) == "dqEncode.decTest") continue;

            var cases = loadDectestFile(f);
            var r = runRosetta(cases);
            total.Total += r.Total;
            total.Passed += r.Passed;
            total.Failed += r.Failed;
            total.Unsupported += r.Unsupported;
            total.Failures.AddRange(r.Failures);
            output.WriteLine($"dectest {Path.GetFileName(f)}: {r.Total} cases - {r.Passed} passed, {r.Unsupported} unsupported, {r.Failed} failed");
        }
        if (total.Failed != 0)
        {
            foreach (var fail in total.Failures)
            {
                output.WriteLine("FAIL: " + fail);
            }
        }
        Assert.Equal(0, total.Failed);
        Assert.True(total.Passed >= 12105, $"dectest: {total.Passed} passed, floor 12105"); // exact at RemainderExactWorkOrder Phase 3
    }

    [Fact]
    public void TestRosettaFptest()
    {
        string fptestDir = Path.Combine(ResourcesPath, "fptest");
        var files = FptestFiles.Select(name => Path.Combine(fptestDir, name)).ToList();
        var total = new RosettaResult();
        foreach (var f in files)
        {
            var cases = new List<RosettaCase>();
            foreach (var line in File.ReadLines(f))
            {
                var c = parseFptestLine(line);
                if (c != null) cases.Add(c);
            }
            var r = runRosetta(cases);
            total.Total += r.Total;
            total.Passed += r.Passed;
            total.Failed += r.Failed;
            total.Unsupported += r.Unsupported;
            total.Failures.AddRange(r.Failures);
            output.WriteLine($"fptest {Path.GetFileName(f)}: {r.Total} cases - {r.Passed} passed, {r.Unsupported} unsupported, {r.Failed} failed");
        }
        if (total.Failed != 0)
        {
            foreach (var fail in total.Failures)
            {
                output.WriteLine("FAIL: " + fail);
            }
        }
        Assert.Equal(0, total.Failed);
        Assert.True(total.Passed >= 24602, $"fptest: {total.Passed} passed, floor 24602"); // exact at D48 Phase 0b
    }

    [Fact]
    public void TestRosettaIntel()
    {
        string path = Path.Combine(ResourcesPath, "intel", "readtest.in");
        var cases = new List<RosettaCase>();
        foreach (var line in File.ReadLines(path))
        {
            var c = parseIntelLine(line);
            if (c != null) cases.Add(c);
        }
        var r = runRosetta(cases);
        output.WriteLine($"intel readtest.in: {r.Total} cases - {r.Passed} passed, {r.Unsupported} unsupported, {r.Failed} failed");
        if (r.Failed != 0)
        {
            foreach (var fail in r.Failures)
            {
                output.WriteLine("FAIL: " + fail);
            }
        }
        Assert.Equal(0, r.Failed);
        Assert.True(r.Passed >= 24690, $"intel: {r.Passed} passed, floor 24690"); // exact at RemainderExactWorkOrder Phase 5
    }

    // MARK: - Rosetta.md §9 coverage facts

    private void assertPartition(List<string> errs)
    {
        foreach (var e in errs) output.WriteLine(e);
        Assert.True(errs.Count == 0, string.Join("\n", errs));
    }

    [Fact]
    public void TestRosettaIntelOperatorCoverage() =>
        assertPartition(partitionErrors("intel", intelCorpusTokens(), intelInclude, intelExclude));

    [Fact]
    public void TestRosettaDectestOperatorCoverage() =>
        assertPartition(partitionErrors("dectest", dectestCorpusTokens(), dectestInclude, dectestExclude));

    [Fact]
    public void TestRosettaFptestOperatorCoverage() =>
        assertPartition(partitionErrors("fptest", fptestCorpusTokens(), fptestInclude, fptestExclude));

    // Every token an include map points at has an arity (and so a dispatch arm), so an
    // included operator can't reach the runner unrunnable. Dispatch is on strings, so
    // this stands in for Swift's compile-time exhaustiveness check.
    [Fact]
    public void TestRosettaIncludeTargetsHaveArity()
    {
        var missing = new List<string>();
        foreach (var (src, m) in new[] { ("intel", intelInclude), ("dectest", dectestInclude), ("fptest", fptestInclude) })
        {
            foreach (var kv in m)
            {
                if (!rosettaArity.ContainsKey(kv.Value)) missing.Add($"{src}: {kv.Key} -> {kv.Value}");
            }
        }
        Assert.True(missing.Count == 0, "include target(s) with no arity:\n  " + string.Join("\n  ", missing));
    }
}

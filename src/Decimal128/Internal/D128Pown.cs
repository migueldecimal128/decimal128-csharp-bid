// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// IEEE 754-2019 §9.2 pown(x, n) = x^n, Go's math/decimal Pown: the special cases and the
// exact powers decided from the coefficients, and the rest computed in multiple precision
// (MultiPrecisionElementary.cs) and rounded once, so that the results are Go's bit for bit
// under ties to even. Go rounds only to nearest with ties to even; the other rounding
// directions round the same 37 digits and sticky bit, which serve any direction. The
// flags are the port's: zero to a negative power is a division by zero, and the rounding
// signals inexact, overflow and underflow. Ported from decimal128-c (core/src/D128Pown.c).
//
// In C#: n stays int, as in C; |n| is taken as a ulong, so int.MinValue needs no
// special case. The exact path's word strings live in one stack buffer of 114 words
// (912 bytes), allocated only after the early returns, so that its zeroing (the library
// does not skip locals initialization) is paid only when the path runs. Its word loops
// read and write through references from MemoryMarshal (spans of known length), without
// bounds checks.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Decimal128.Internal.d128;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.context;
using static Decimal128.Internal.D128ArithMul;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.MultiPrecisionElementary;
using static Decimal128.Internal.Round05Up;
using static Decimal128.Internal.DivPow10U64Reciprocal;

namespace Decimal128.Internal;

internal static class D128Pown
{
    // --- small n: the exact power, rounded once ---

    /// <summary>The exact path keeps c^|n| whole when it fits in this many bits (16
    /// words).</summary>
    private const int EXACT_POWER_MAX_BITS = 1024;
    private const int EXACT_POWER_MAX_U64_COUNT = EXACT_POWER_MAX_BITS / 64;

    /// <summary>The digits the exact path hands to the rounding: the format's 34 and 3 more,
    /// as the multiple-precision path does, so a nonzero remainder below them only needs to
    /// be marked (RESIDUE_LT_HALF), never compared with a half.</summary>
    private const int EXACT_POWER_KEPT_DIGITS = 37;

    // The stack buffer's parts: the two power buffers (a product of two 16-word strings
    // takes 32), the quotient (dividend words - divisor words + 2) and the power of ten.
    private const int POWER_BUFFER_U64_COUNT = 2 * EXACT_POWER_MAX_U64_COUNT;
    private const int KEPT_U64_COUNT = U64_STRING_MAX_COUNT + 2;
    private const int EXACT_PATH_U64_COUNT = 2 * POWER_BUFFER_U64_COUNT + KEPT_U64_COUNT + U64_STRING_MAX_COUNT;

    private static int trimmedU64Count(ReadOnlySpan<ulong> words)
    {
        int count = words.Length;
        while (count > 0 && words[count - 1] == 0)
        {
            count--;
        }
        return count;
    }

    private static int u64StringBitLength(ReadOnlySpan<ulong> words)
    {
        return (words.Length == 0) ? 0 : 64 * (words.Length - 1) + bitLen_u64(words[words.Length - 1]);
    }

    /// <summary>multiplyU64Strings sets product[..a.Length + b.Length] to a * b, for a
    /// nonempty a, and returns its word count without leading zero words. The first row is
    /// stored, not added, so product needs no clearing. A word times a word plus two words
    /// fits in 128 bits.</summary>
    private static int multiplyU64Strings(Span<ulong> product, ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b)
    {
        Span<ulong> whole = product.Slice(0, a.Length + b.Length);
        ref ulong p = ref MemoryMarshal.GetReference(whole);
        ref ulong bRef = ref MemoryMarshal.GetReference(b);
        int nb = b.Length;
        for (int i = 0; i < a.Length; i++)
        {
            ulong ai = a[i];
            ref ulong row = ref Unsafe.Add(ref p, i);
            ulong carry = 0;
            if (i == 0)
            {
                for (int j = 0; j < nb; j++)
                {
                    ulong hi = Math.BigMul(ai, Unsafe.Add(ref bRef, j), out ulong lo);
                    lo += carry;
                    hi += (lo < carry) ? 1UL : 0UL;
                    Unsafe.Add(ref row, j) = lo;
                    carry = hi;
                }
            }
            else
            {
                for (int j = 0; j < nb; j++)
                {
                    ref ulong pj = ref Unsafe.Add(ref row, j);
                    ulong hi = Math.BigMul(ai, Unsafe.Add(ref bRef, j), out ulong lo);
                    lo += pj;
                    hi += (lo < pj) ? 1UL : 0UL;
                    lo += carry;
                    hi += (lo < carry) ? 1UL : 0UL;
                    pj = lo;
                    carry = hi;
                }
            }
            Unsafe.Add(ref row, nb) = carry;
        }
        return trimmedU64Count(whole);
    }

    /// <summary>multiplyU64StringBySmall multiplies words[..count] (room for one more word)
    /// by factor in place and returns the new count.</summary>
    private static int multiplyU64StringBySmall(Span<ulong> words, int count, ulong factor)
    {
        Span<ulong> span = words.Slice(0, count + 1);
        ref ulong w = ref MemoryMarshal.GetReference(span);
        ulong carry = 0;
        for (int i = 0; i < count; i++)
        {
            ref ulong wi = ref Unsafe.Add(ref w, i);
            ulong hi = Math.BigMul(wi, factor, out ulong lo);
            lo += carry;
            hi += (lo < carry) ? 1UL : 0UL;
            wi = lo;
            carry = hi;
        }
        Unsafe.Add(ref w, count) = carry;
        return (carry != 0) ? count + 1 : trimmedU64Count(span.Slice(0, count));
    }

    /// <summary>powerOfTenU64String sets words (room for U64_STRING_MAX_COUNT) to 10^digits and
    /// returns its word count.</summary>
    private static int powerOfTenU64String(Span<ulong> words, int digits)
    {
        words[0] = 1;
        int count = 1;
        for (; digits >= 19; digits -= 19)
        {
            count = multiplyU64StringBySmall(words, count, p10lo(19));
        }
        if (digits > 0)
        {
            count = multiplyU64StringBySmall(words, count, p10lo(digits));
        }
        return count;
    }

    /// <summary>exactCoefficientPower sets one of the two buffers to coefficient^count, by
    /// squaring and multiplying, and returns its word count; inSecond tells which buffer.
    /// The caller has checked that the power fits in EXACT_POWER_MAX_BITS; the two buffers
    /// take turns as the product.</summary>
    private static int exactCoefficientPower(out bool inSecond, Span<ulong> first, Span<ulong> second,
                                             ReadOnlySpan<ulong> coefficient, ulong count)
    {
        Span<ulong> current = first, next = second;
        coefficient.CopyTo(current);
        int currentU64Count = coefficient.Length;
        inSecond = false;
        for (int bit = bitLen_u64(count) - 2; bit >= 0; bit--)
        {
            ReadOnlySpan<ulong> square = current.Slice(0, currentU64Count);
            currentU64Count = multiplyU64Strings(next, square, square);
            Span<ulong> swap = current;
            current = next;
            next = swap;
            inSecond = !inSecond;
            if (((count >> bit) & 1) != 0)
            {
                currentU64Count = multiplyU64Strings(next, current.Slice(0, currentU64Count), coefficient);
                swap = current;
                current = next;
                next = swap;
                inSecond = !inSecond;
            }
        }
        return currentU64Count;
    }

    /// <summary>decimalDigitsAtMost returns a lower bound on the number of decimal digits of
    /// a positive integer of bitLength bits: the true count or one less.</summary>
    private static int decimalDigitsAtMost(int bitLength)
    {
        return (int)(((long)(bitLength - 1) * 1233) >> 12) + 1;
    }

    /// <summary>pownByExactPower computes x^n, for a finite nonzero x and |n| >= 2, from the
    /// exact integer power of x's coefficient, rounded once: correctly rounded, so the
    /// result is the one Go gives. It returns false, and leaves the work to the
    /// multiple-precision path, when the power would not fit in EXACT_POWER_MAX_BITS or when
    /// the result is exact (whose exponent then follows the preferred one).</summary>
    private static bool pownByExactPower(out d128 result, d128 x, int n, Round rounding, context? ctxnull)
    {
        result = default;
        UInt128 c = d128_u128(x).Value;
        int exponent = d128_qExp(x);
        // Without trailing zeros, the power has none either, so a power longer than the kept
        // digits is never exact.
        for (;;)
        {
            udiv128by64_pow10(out ulong high, out ulong low, out ulong remainder, (ulong)(c >> 64), (ulong)c, 1);
            if (remainder != 0)
            {
                break;
            }
            c = new UInt128(high, low);
            exponent++;
        }
        ulong count = (n < 0) ? 0UL - (ulong)(long)n : (ulong)n;
        int coefficientU64Count = ((c >> 64) != 0) ? 2 : 1;
        ulong coefficientBits = (ulong)(128 - (int)UInt128.LeadingZeroCount(c));
        if (count > EXACT_POWER_MAX_BITS || coefficientBits * count > EXACT_POWER_MAX_BITS)
        {
            return false;
        }
        if (n > 0 && coefficientBits * count <= 126)
        {
            // The power has at most coefficientBits * count bits: the check below, made
            // before the power is computed.
            return false;
        }
        bool negative = d128_signFlag(x) && (n & 1) != 0;
        Span<ulong> exactPathU64Count = stackalloc ulong[EXACT_PATH_U64_COUNT];
        Span<ulong> first = exactPathU64Count.Slice(0, POWER_BUFFER_U64_COUNT);
        Span<ulong> second = exactPathU64Count.Slice(POWER_BUFFER_U64_COUNT, POWER_BUFFER_U64_COUNT);
        Span<ulong> kept = exactPathU64Count.Slice(2 * POWER_BUFFER_U64_COUNT, KEPT_U64_COUNT);
        Span<ulong> ten = exactPathU64Count.Slice(2 * POWER_BUFFER_U64_COUNT + KEPT_U64_COUNT, U64_STRING_MAX_COUNT);
        Span<ulong> coefficient = stackalloc ulong[2] { (ulong)c, (ulong)(c >> 64) };
        int powerU64Count = exactCoefficientPower(out bool inSecond, first, second, coefficient.Slice(0, coefficientU64Count),
                                               count);
        ReadOnlySpan<ulong> power = (inSecond ? second : first).Slice(0, powerU64Count);
        int powerBits = u64StringBitLength(power);
        long powerExponent = (long)exponent * (long)count;
        bool remainderNonzero;
        long keptExponent;
        if (n > 0)
        {
            if (powerBits <= 126)
            {
                return false; // at most 38 digits: exact, or the multiple-precision path is as quick
            }
            // Drop all but the first 37 or 38 digits: power / 10^dropped.
            int dropped = decimalDigitsAtMost(powerBits) - EXACT_POWER_KEPT_DIGITS;
            int tenU64Count = powerOfTenU64String(ten, dropped);
            remainderNonzero = divideU64Strings(kept, power, powerU64Count, ten, tenU64Count);
            keptExponent = powerExponent + dropped;
        }
        else
        {
            // 1 / (power * 10^powerExponent) = (10^scale / power) * 10^(-scale -
            // powerExponent), with scale such that the quotient has 36 or 37 digits.
            int scale = decimalDigitsAtMost(powerBits) + EXACT_POWER_KEPT_DIGITS - 1;
            int tenU64Count = powerOfTenU64String(ten, scale);
            remainderNonzero = divideU64Strings(kept, ten, tenU64Count, power, powerU64Count);
            keptExponent = -(long)scale - powerExponent;
        }
        if (!remainderNonzero)
        {
            return false; // exact: the multiple-precision path gives the preferred exponent
        }
        // keptExponent is within a few million of zero: |exponent| <= 6177 + 33 and count <=
        // EXACT_POWER_MAX_BITS; finalize overflows or underflows it as needed.
        result = finalize_128_ctxnull(negative, (int)keptExponent, U128.u128FromU64(kept[0], kept[1]),
                                               Residue.RESIDUE_LT_HALF, rounding, ctxnull);
        return true;
    }

    // --- ladder ---

    internal static d128 d128_pown_tte(d128 x, int n)
    {
        return d128_pown_rnd_ctxnull(x, n, Round.ROUND_TIES_TO_EVEN, null);
    }
    internal static d128 d128_pown_rnd(d128 x, int n, Round rnd)
    {
        return d128_pown_rnd_ctxnull(x, n, rnd, null);
    }
    internal static d128 d128_pown_ctx(d128 x, int n, context ctx)
    {
        return d128_pown_rnd_ctxnull(x, n, ctx.round, ctx);
    }

    // IEEE 754-2019 Section 9.2 pown(x, n): x raised to a signed integer power, correctly
    // rounded in every rounding direction.
    internal static d128 d128_pown_rnd_ctxnull(d128 x, int n, Round rounding, context? ctxnull)
    {
        if (rounding == Round.ROUND_05_UP)
        {
            // Cold route: toward zero, then fix the last digit (Round05Up.cs).
            context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
            d128 t = d128_pown_rnd_ctxnull(x, n, Round.ROUND_TOWARD_ZERO, tz);
            return round05Up_finish_ctxnull(t, tz.flags, ctxnull);
        }
        // D8 (decimal128-c-bid): canonical finite operands fall through; any other
        // operand is canonicalized, and a now-finite set calls this entry again.
        if (!d128_isFiniteCanonical(x))
        {
            x = d128_canonicalized(x);
            if (d128_isFinite(x))
            {
                return d128_pown_rnd_ctxnull(x, n, rounding, ctxnull);
            }
        }
        if (d128_isNaN(x))
        {
            // pown(x, 0) is 1 unless x is a signaling NaN (IEEE 754-2019 §9.2).
            if (n == 0 && d128_isQuietNaN(x))
            {
                return d128_fromInt64(1);
            }
            return ctxNanOperand1_ctxnull(ctxnull, x);
        }
        if (d128_isFinite(x) && !d128_isZero(x))
        {
            // One correctly rounded operation, whose preferred exponent is pown's n * Q(x):
            // the same result as the evaluation below, without it.
            switch (n)
            {
                case 1:
                    return x;
                case 2:
                    return d128_square_rnd_ctxnull(x, rounding, ctxnull);
                case -1:
                    return d128_divide_rnd_ctxnull(d128_fromInt64(1), x, rounding, ctxnull);
                case 0:
                    return d128_fromInt64(1);
                default:
                    if (pownByExactPower(out d128 result, x, n, rounding, ctxnull))
                    {
                        return result;
                    }
                    break;
            }
        }
        UnpackedDecimal dx = unpackedFromD128(x);
        UnroundedResult r = multiPrecisionPown128(dx, n);
        if (r.value.kind == UnpackedKind.UNPACKED_INFINITY)
        {
            if (dx.kind == UnpackedKind.UNPACKED_FINITE)
            {
                return ctxSignalDivByZero_ctxnull(ctxnull, r.value.negative); // 0^(n<0)
            }
            return d128_infinity(r.value.negative); // inf^(n>0)
        }
        // The coefficient has 37 digits when sticky is set, so the rounding drops at least
        // three and the fraction below its last digit only breaks a tie among them.
        return roundUnroundedResult_ctxnull(r, rounding, ctxnull);
    }

    // --- exact builders ---

    /// +/-1 carrying quantum exponent `qExp` (in [-33, 0]); coefficient is 10^(-qExp).
    internal static d128 d128_oneWithQExp(bool sign, int qExp)
    {
        int p = -qExp;
        U128 coeff = U128Arith.fromLoHi_128_64x64(pow10_128_dw0(p), pow10_128_dw1(p));
        return d128.d128Pack(sign, qExp, coeff.dw0, coeff.dw1);
    }
}

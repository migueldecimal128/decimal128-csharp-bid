// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The cold route for GDAS round-05up. The rounding engine (Round.cs, Finalize.cs)
// never sees ROUND_05_UP. Instead, each operation's rounding entry recognizes it and
// re-enters itself with ROUND_TOWARD_ZERO and a local flag sink, then finishes here:
// when the truncated result is inexact and its last digit is 0 or 5, add one unit in
// the last place.
//
// That gives the round-05up result because the two directions agree on everything
// but that one digit:
// - Round-05up truncates, then moves away from zero only when the discarded digits
//   are nonzero and the kept last digit is 0 or 5.
// - Adding one to a last digit of 0 or 5 never carries, so the exponent and the
//   digit count are those of the truncated result.
// - On overflow, toward-zero gives the largest finite value, whose last digit is 9,
//   so it is unchanged; round-05up also gives the largest finite value.
// - A result that toward-zero collapses to zero is inexact with last digit 0, so it
//   becomes one unit at the result's exponent (for underflow, the smallest
//   subnormal), the round-05up result.
// - The flags are the same: the increment never crosses into or out of the
//   subnormal range, and never reaches the overflow threshold.
//
// In C#: no closures in the core (CrossPlatformArchitecture.md Section 4), so each
// entry spells the re-entry itself:
//
//     if (rounding == Round.ROUND_05_UP)
//     {
//         context tz = newContextRound(Round.ROUND_TOWARD_ZERO);
//         return round05Up_finish_ctxnull(op_rnd_ctxnull(..., Round.ROUND_TOWARD_ZERO, tz),
//                                         tz.flags, ctxnull);
//     }

using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class Round05Up
{
    // Round-05up from the toward-zero result: adds one unit in the last place when
    // inexact is set and the finite result's last digit is 0 or 5; otherwise returns
    // truncated unchanged.
    internal static d128 round05Up_fromTowardZero(d128 truncated, bool inexact)
    {
        if (!inexact || !d128.d128_isFinite(truncated))
        {
            return truncated;
        }
        // A last digit of 0 or 5 is a coefficient that is a multiple of 5.
        if (!isMultipleOf5_128(truncated.bidLo64, d128.d128_hi49(truncated)))
        {
            return truncated;
        }
        // The coefficient ends in 0 or 5, so it is at most 10^34 - 5: one more stays
        // canonical, and the carry out of the low word lands in the coefficient bits
        // of the high word, leaving the sign and exponent alone.
        long lo = truncated.bidLo64 + 1;
        long hi = truncated.bidHi64 + ((lo == 0) ? 1L : 0L);
        d128 r = new d128(lo, hi);
        verify("", d128.d128_qExp(r) == d128.d128_qExp(truncated));
        return r;
    }

    // Adds every flag in local to ctxnull's sink (no-op for a null context).
    internal static void round05Up_mergeFlags_ctxnull(flags local, context? ctxnull)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.merge(local);
        }
    }

    // Finishes the route: merges the local flags into ctxnull and applies
    // round05Up_fromTowardZero with the local inexact flag.
    internal static d128 round05Up_finish_ctxnull(d128 truncated, flags local, context? ctxnull)
    {
        round05Up_mergeFlags_ctxnull(local, ctxnull);
        return round05Up_fromTowardZero(truncated, local.isSet(Exception754.EXC754_INEXACT));
    }

    // Whether the 128-bit unsigned value (dw1:dw0) is a multiple of 5. Because
    // 2^32 = 1 (mod 5), the value is congruent to the sum of its four 32-bit
    // pieces; that sum is below 2^34, so one signed remainder finishes it.
    private static bool isMultipleOf5_128(long dw0, long dw1)
    {
        const long mask = 0xFFFF_FFFFL;
        long sum = (dw0 & mask) + ((long)((ulong)dw0 >> 32) & mask) + (dw1 & mask) + ((long)((ulong)dw1 >> 32) & mask);
        return (sum % 5) == 0;
    }
}

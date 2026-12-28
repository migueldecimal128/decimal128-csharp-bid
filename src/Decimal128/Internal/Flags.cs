// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Accumulating set of IEEE 754 exception flags: a packed long bit word, bit positions
// per Exception754. Contexts derived from a common parent share a single flag sink, so
// mutations through any of them are visible through all, which is the intended
// behavior for chained calculations under varying rounding modes. Flags performs no
// internal synchronization: a Context (and therefore its Flags) is for use within a
// single task, so with concurrency, construct one context per task.

#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// Accumulating set of IEEE 754 exception flags: a reference type, so contexts
// derived from a common parent share one flag sink. Not thread-safe; one context
// (and its flags) per task.

using System.Text;

namespace Decimal128.Internal;

internal class flags
{
    private long bits;

    internal flags()
    {
        bits = 0;
    }

    internal void set(Exception754 exception)
    {
        bits |= exception.mask();
    }

    internal void clear(Exception754 exception)
    {
        bits &= ~exception.mask();
    }

    internal void clearAll()
    {
        bits = 0;
    }

    // Adds every flag in other to this sink.
    internal void merge(flags other)
    {
        bits |= other.bits;
    }

    internal bool isSet(Exception754 exception)
    {
        return (bits & exception.mask()) != 0;
    }

    // Raw flag word. Provided for fast "any flags set?" checks
    // (`flags.raw() == 0`) and for serialization in test harnesses.
    internal long raw()
    {
        return bits;
    }

    // Canonical letter rendering of the signaled exceptions.
    //
    // This is *the* standard flag representation across all three test
    // suites (fptest, Intel, dectest) -- fptest's letter string, promoted to
    // the lingua franca. Maps each flag to its single letter:
    //
    //   `x` = inexact, `u` = underflow, `o` = overflow,
    //   `z` = divisionByZero, `i` = invalidOperation
    //
    // Returned in `xuozi` order regardless of which combination is set.
    internal string exceptionLetters()
    {
        var sb = new StringBuilder();
        if (isSet(Exception754.EXC754_INEXACT)) { sb.Append('x'); }
        if (isSet(Exception754.EXC754_UNDERFLOW)) { sb.Append('u'); }
        if (isSet(Exception754.EXC754_OVERFLOW)) { sb.Append('o'); }
        if (isSet(Exception754.EXC754_DIVISION_BY_ZERO)) { sb.Append('z'); }
        if (isSet(Exception754.EXC754_INVALID_OPERATION)) { sb.Append('i'); }
        return sb.ToString();
    }
}

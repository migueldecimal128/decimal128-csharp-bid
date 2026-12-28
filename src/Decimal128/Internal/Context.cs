// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Configuration and flag-accumulation context for decimal128 arithmetic. A Context
// carries a rounding direction that governs how inexact results are rounded, and a
// shared Flags sink that accumulates the IEEE 754 exception flags raised by operations
// performed through it. Operations without a context round ties-to-even and track no
// flags.
//
// Reference semantics: passing a context hands over a shared reference; a change to
// its rounding or its flags sink is visible to every holder. withRounding returns a new
// context that shares the same Flags sink, so a sequence of operations under different
// rounding modes accumulates every raised flag into one sink; withRoundingAndNewFlags
// starts a fresh sink.
//
// Concurrency: a context and its Flags are for use within a single task. To use
// contexts from several tasks, construct one per task and aggregate the flags at the
// end.

#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// The internal arithmetic context: rounding direction and mutable exception flags.
// This matches the context and flags reference types in Go/Swift.

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal class context
{
    internal readonly Round round;
    internal readonly flags flags;

    internal context(Round round, flags flags)
    {
        this.round = round;
        this.flags = flags;
    }

    internal static context newContext()
    {
        return new context(Round.ROUND_TIES_TO_EVEN, new flags());
    }

    internal static context newContextRound(Round r)
    {
        return new context(r, new flags());
    }

    // IEEE 754 default context. Equivalent to `Context()`.
    internal static context ieee754()
    {
        return new context(Round.ROUND_TIES_TO_EVEN, new flags());
    }

    // Returns a new context with the given rounding direction.
    // The returned context shares the same `flags` reference as `self`.
    internal context withRounding(Round newRounding)
    {
        return new context(newRounding, this.flags);
    }

    // Returns a new context with the given rounding direction and a
    // fresh, empty `Flags` sink.
    internal context withRoundingAndNewFlags(Round newRounding)
    {
        return new context(newRounding, new flags());
    }

    // Whether the given exception flag is currently set.
    internal bool isSet(Exception754 exception)
    {
        return flags.isSet(exception);
    }

    // Convenience predicate for the `overflow` flag.
    internal bool isOverflow()
    {
        return isSet(Exception754.EXC754_OVERFLOW);
    }

    // Convenience predicate for the `underflow` flag.
    internal bool isUnderflow()
    {
        return isSet(Exception754.EXC754_UNDERFLOW);
    }

    // Canonical letter rendering of the signaled exceptions (see `Flags`).
    internal string exceptionLetters()
    {
        return flags.exceptionLetters();
    }

    // The raised exception flags as the raw `Int` bit word, bit positions per
    // `Exception754` (`INVALID_OPERATION=0 ... INEXACT=4`). This is the Int-typed
    // boundary the wrapper reads to build its public `DecimalFlags` OptionSet
    // (CrossPlatformArchitecture.md Section 6.4); only the low 5 bits are ever set.
    internal int exceptionFlagsInt()
    {
        return (int)flags.raw();
    }

    // Whether this context's rounding direction is `towardNegative`.
    internal static bool isRoundTowardNegative(context? ctx)
    {
        return ctx != null && ctx.round == Round.ROUND_TOWARD_NEGATIVE;
    }

    // The context-free counterpart of isRoundTowardNegative, used where no context
    // is threaded: always false (the default rounding is ties-to-even).
    internal static bool isRoundTowardNegative_quiet()
    {
        return false;
    }

    // --- Signals & NaN propagation ---

    // Signals inexact and returns d.
    internal static d128 ctxSignalInexact_ctxnull(context ctx, d128 d)
    {
        ctx.flags.set(Exception754.EXC754_INEXACT);
        return d;
    }

    // Signals overflow and inexact, and returns d.
    internal static d128 ctxSignalInexactOverflow_ctxnull(context ctx, d128 d)
    {
        ctx.flags.set(Exception754.EXC754_OVERFLOW);
        ctx.flags.set(Exception754.EXC754_INEXACT);
        return d;
    }

    internal static d128 ctxSignalInexactUnderflow_ctxnull(context ctx, d128 d)
    {
        ctx.flags.set(Exception754.EXC754_UNDERFLOW);
        ctx.flags.set(Exception754.EXC754_INEXACT);
        return d;
    }

    // Signals divisionByZero (when ctxnull is non-nil) and returns the infinity of
    // the given sign.
    internal static d128 ctxSignalDivByZero_ctxnull(context? ctxnull, bool sign)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.EXC754_DIVISION_BY_ZERO);
        }
        return sign ? d128.D128_NEG_INFINITY : d128.D128_POS_INFINITY;
    }

    // Signals invalidOperation (when ctxnull is non-nil) and returns result.
    internal static d128 ctxSignalInvalidOperation_ctxnull(context? ctxnull, InvalidCause cause, d128 result)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return result;
    }

    // Returns nan quieted and signals invalidOperation (when ctxnull is non-nil).
    // The operand must be a NaN; callers pass one only when an operand was
    // signaling.
    internal static d128 ctxSignalSNanOperandFound_ctxnull(context? ctxnull, d128 nan)
    {
        verify("", d128.d128_isNaN(nan));
        d128 quietedNaN = nan;
        if (d128.d128_isSignaling(nan))
        {
            quietedNaN = d128.d128_quieted(nan);
        }
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.EXC754_INVALID_OPERATION);
        }
        return quietedNaN;
    }

    // Selects and propagates the NaN of a two-operand operation: x's, unless only
    // y is a NaN or only y is signaling. If either operand is signaling, the
    // result is quieted and invalidOperation is signaled.
    internal static d128 ctxNanOperand2_ctxnull(context? ctxnull, d128 x, d128 y)
    {
        verify("", d128.d128_isNaN(x) || d128.d128_isNaN(y));
        bool takeY = !d128.d128_isNaN(x) || (d128.d128_isSignaling(y) && !d128.d128_isSignaling(x));
        d128 theNaN = takeY ? y : x;
        verify("", d128.d128_isNaN(theNaN));
        bool isSignaling = d128.d128_isSignaling(x) || d128.d128_isSignaling(y);
        if (!isSignaling)
        {
            return theNaN;
        }
        return ctxSignalSNanOperandFound_ctxnull(ctxnull, theNaN);
    }

    // Propagates a single NaN operand: a quiet NaN unchanged; a signaling NaN
    // quieted, with invalidOperation signaled.
    internal static d128 ctxNanOperand1_ctxnull(context? ctxnull, d128 x)
    {
        verify("", d128.d128_isNaN(x));
        if (d128.d128_isQuietNaN(x))
        {
            return x;
        }
        return ctxSignalSNanOperandFound_ctxnull(ctxnull, x);
    }

    internal static d128 signalDivByZero_quiet(bool resultSign)
    {
        return resultSign ? d128.D128_NEG_INFINITY : d128.D128_POS_INFINITY;
    }

    internal static d128 signalInexactOverflow_quiet(d128 dec)
    {
        return dec;
    }

    internal static d128 signalInexactUnderflow_quiet(d128 dec)
    {
        return dec;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void signalInvalidCmp754_quiet()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static d128 signalSNanOperandFound_quiet(d128 theNaN)
    {
        verify("", d128.d128_isNaN(theNaN));
        d128 quieted = d128.d128_quieted(theNaN);
        return quieted;
    }
}

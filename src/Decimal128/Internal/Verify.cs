// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The three internal assertion contracts (CrossPlatformArchitecture.md Section 9),
// identical in behavior across every port and spelled in each language's idiom:
//   - verify -- compile-gated state assertion (Section 9.1): checked only in a verify
//     build, compiled to nothing otherwise.
//   - demand -- production runtime guard (Section 9.2): always evaluated; routes
//     through impossible on failure.
//   - impossible -- unconditional abort for unreachable code (Section 9.3); it does
//     not return.
// The empty string "" is the legal way to omit a message (the regime prohibits
// defaulting it).
//
// In C#: defined in the Decimal128.Internal namespace, so the whole assembly can use
// them.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class Verify
{
    // Compile-gated state assertion (CrossPlatformArchitecture.md Section 9.1):
    // the condition is evaluated and checked only in a verify build; otherwise
    // this is a no-op and the condition is never evaluated. An empty msg renders
    // as "verify failed".
    [Conditional("VERIFY_ENABLED")]
    internal static void verify(string msg, bool cond)
    {
        // The [Conditional("VERIFY_ENABLED")] attribute ensures that calls to this
        // method, including the evaluation of condition arguments, are completely omitted
        // by the compiler in release builds unless VERIFY_ENABLED is defined.
        if (!cond)
        {
            impossible(msg == "" ? "verify failed" : msg);
        }
    }

    // Production runtime guard (CrossPlatformArchitecture.md Section 9.2): always
    // evaluated; aborts through impossible when cond is false. Message first,
    // condition second. An empty msg renders as "demand failed".
    internal static void demand(string msg, bool cond)
    {
        if (!cond)
        {
            impossible(msg == "" ? "demand failed" : msg);
        }
    }

    // Unconditional abort marking unreachable code (CrossPlatformArchitecture.md
    // Section 9.3); never returns.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void impossible(string msg)
    {
        // In C# production this maps to Environment.FailFast, which terminates the
        // process immediately with a crash dump and does not run finalizers/finally
        // blocks.
        string finalMsg = msg == "" ? "impossible" : msg;
        Environment.FailFast(finalMsg);
    }
}

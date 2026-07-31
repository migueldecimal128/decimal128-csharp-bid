// The three internal assertion contracts (CrossPlatformArchitecture.md §9),
// identical in behavior across every port. In C# they are defined in
// the Decimal128.Internal namespace, making them available to the entire assembly.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class Verify
{
    // verify is a compile-gated state assertion (§9.1).
    // The [Conditional("VERIFY_ENABLED")] attribute ensures that calls to this method,
    // including the evaluation of condition arguments, are completely omitted by the
    // compiler in release builds unless VERIFY_ENABLED is defined.
    [Conditional("VERIFY_ENABLED")]
    public static void verify(string msg, bool cond)
    {
        if (!cond)
        {
            impossible(msg == "" ? "verify failed" : msg);
        }
    }

    // demand is a production runtime guard (§9.2): always evaluated, routing through
    // impossible on failure. The contract is exactly:
    // demand(msg, cond) = if (!cond) { impossible(msg) }
    public static void demand(string msg, bool cond)
    {
        if (!cond)
        {
            impossible(msg == "" ? "demand failed" : msg);
        }
    }

    // impossible aborts unconditionally, marking unreachable code (§9.3).
    // In C# production, this maps to Environment.FailFast, which terminates the
    // process immediately with a crash dump and does not run finalizers/finally blocks.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void impossible(string msg)
    {
        string finalMsg = msg == "" ? "impossible" : msg;
        Environment.FailFast(finalMsg);
    }
}

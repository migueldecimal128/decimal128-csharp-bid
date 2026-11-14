// Comparison754: the core's compare currency. The tri-state codes are the wrapper/core
// boundary values; C# keeps them as int constants (CrossPlatformArchitecture.md §6).

using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class Comparison754
{
    // Comparison754 tri-state codes (the wrapper/core boundary value).
    public const int CMP754_LT = 0;
    public const int CMP754_EQ = 1;
    public const int CMP754_GT = 2;
    public const int CMP754_UNORDERED = 3;

    internal static int comparison754FromSignum(int signum)
    {
        verify("", signum >= -1 && signum <= 1);
        return signum + 1;
    }
}

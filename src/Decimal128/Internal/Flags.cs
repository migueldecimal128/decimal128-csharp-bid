#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// Accumulating set of IEEE 754 exception flags: a reference type, so contexts
// derived from a common parent share one flag sink. Not thread-safe; one context
// (and its flags) per task.

using System.Text;

namespace Decimal128.Internal;

internal class flags
{
    private int bits;

    public flags()
    {
        bits = 0;
    }

    public void set(Exception754 exception)
    {
        bits |= (1 << (int)exception);
    }

    public void clear(Exception754 exception)
    {
        bits &= ~(1 << (int)exception);
    }

    public void clearAll()
    {
        bits = 0;
    }

    public bool isSet(Exception754 exception)
    {
        return (bits & (1 << (int)exception)) != 0;
    }

    // Raw flag word. Provided for fast "any flags set?" checks
    // (`flags.raw() == 0`) and for serialization in test harnesses.
    public int raw()
    {
        return bits;
    }

    // exceptionLetters renders the signaled exceptions in canonical xuozi order.
    public string exceptionLetters()
    {
        var sb = new StringBuilder();
        if (isSet(Exception754.INEXACT)) { sb.Append('x'); }
        if (isSet(Exception754.UNDERFLOW)) { sb.Append('u'); }
        if (isSet(Exception754.OVERFLOW)) { sb.Append('o'); }
        if (isSet(Exception754.DIVISION_BY_ZERO)) { sb.Append('z'); }
        if (isSet(Exception754.INVALID_OPERATION)) { sb.Append('i'); }
        return sb.ToString();
    }
}

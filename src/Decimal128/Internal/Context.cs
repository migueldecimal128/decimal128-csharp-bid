#pragma warning disable CS8981 // Suppress warning for lowercase type names to maintain exact parity with Go/Swift/Rust internal types

// The internal arithmetic context: rounding direction and mutable exception flags.
// This matches the context and flags reference types in Go/Swift.

using System.Text;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;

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

internal class context
{
    public readonly Round round;
    public readonly flags flags;

    public context(Round round, flags flags)
    {
        this.round = round;
        this.flags = flags;
    }

    public static context newContext()
    {
        return new context(Round.ROUND_TIES_TO_EVEN, new flags());
    }

    public static context newContextRound(Round r)
    {
        return new context(r, new flags());
    }

    public context withRounding(Round newRounding)
    {
        return new context(newRounding, this.flags);
    }

    public context withRoundingAndNewFlags(Round newRounding)
    {
        return new context(newRounding, new flags());
    }

    public bool isSet(Exception754 e) => flags.isSet(e);

    public bool isOverflow() => isSet(Exception754.OVERFLOW);

    public bool isUnderflow() => isSet(Exception754.UNDERFLOW);

    public string exceptionLetters() => flags.exceptionLetters();

    public int exceptionFlagsInt() => flags.raw();

    public static bool isRoundTowardNegative(context? ctx) => ctx != null && ctx.round == Round.ROUND_TOWARD_NEGATIVE;

    public static bool isRoundTowardNegative_quiet() => false;

    // --- Signals & NaN propagation ---

    public static d128 ctxSignalInexact_ctxnull(context? ctx, d128 d)
    {
        if (ctx != null)
        {
            ctx.flags.set(Exception754.INEXACT);
        }
        return d;
    }

    public static d128 ctxSignalInexactOverflow_ctxnull(context? ctx, d128 d)
    {
        if (ctx != null)
        {
            ctx.flags.set(Exception754.OVERFLOW);
            ctx.flags.set(Exception754.INEXACT);
        }
        return d;
    }

    public static d128 ctxSignalInexactUnderflow_ctxnull(context? ctx, d128 d)
    {
        if (ctx != null)
        {
            ctx.flags.set(Exception754.UNDERFLOW);
            ctx.flags.set(Exception754.INEXACT);
        }
        return d;
    }

    public static d128 ctxSignalDivByZero_ctxnull(context? ctxnull, bool sign)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.DIVISION_BY_ZERO);
        }
        return sign ? d128.D128_NEG_INFINITY : d128.D128_POS_INFINITY;
    }

    public static d128 signalDivByZero_quiet(bool resultSign)
    {
        return resultSign ? d128.D128_NEG_INFINITY : d128.D128_POS_INFINITY;
    }

    public static d128 signalInexactOverflow_quiet(d128 dec) => dec;

    public static d128 signalInexactUnderflow_quiet(d128 dec) => dec;

    public static d128 ctxSignalInvalidOperation_ctxnull(context? ctxnull, InvalidCause cause)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.INVALID_OPERATION);
        }
        return d128.D128_QNAN0;
    }

    public static d128 ctxSignalInvalidOperationResult(context? ctxnull, InvalidCause cause, d128 result)
    {
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.INVALID_OPERATION);
        }
        return result;
    }

    public static d128 ctxSignalSNanOperandFound_ctxnull(context? ctxnull, d128 nan)
    {
        verify("", d128.d128_isNAN(nan));
        d128 quietedNaN = nan;
        if (d128.d128_isSNAN(nan))
        {
            quietedNaN = d128.d128_quieted(nan);
        }
        if (ctxnull != null)
        {
            ctxnull.flags.set(Exception754.INVALID_OPERATION);
        }
        return quietedNaN;
    }

    public static d128 ctxNanOperand2_ctxnull(context? ctxnull, d128 x, d128 y)
    {
        verify("", d128.d128_isNAN(x) || d128.d128_isNAN(y));
        bool takeY = !d128.d128_isNAN(x) || (d128.d128_isSNAN(y) && !d128.d128_isSNAN(x));
        d128 theNaN = takeY ? y : x;
        verify("", d128.d128_isNAN(theNaN));
        bool isSignaling = d128.d128_isSNAN(x) || d128.d128_isSNAN(y);
        if (!isSignaling)
        {
            return theNaN;
        }
        return ctxSignalSNanOperandFound_ctxnull(ctxnull, theNaN);
    }

    public static d128 ctxNanOperand1_ctxnull(context? ctxnull, d128 x)
    {
        verify("", d128.d128_isNAN(x));
        if (d128.d128_isQNAN(x))
        {
            return x;
        }
        return ctxSignalSNanOperandFound_ctxnull(ctxnull, x);
    }
}

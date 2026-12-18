// Integer-to-ASCII rendering for the print routines: 64- and 128-bit magnitudes via
// reciprocal-multiply digit extraction, 8 digits at a time, then the tail. Print-only,
// despite the name. The magic constants divide by powers of 10; dwords are signed
// long, and sign-bit-set constants are written from the unsigned value they
// represent. Every digit comes from the four-digit table (QuadTab), four at a time, as
// in decimal128-c (9923b04).

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.D128Constants;
using static Decimal128.Internal.QuadTab;

namespace Decimal128.Internal;

internal static class IntegerParsePrint
{
    // Reciprocal-multiply magic constants for division by powers of 10.
    private const long mU64Div1e4 = 0x346DC5D63886594BL;
    private const int sU64Div1e4Hi = 11;
    private const long mU64Div1e8 = -0x543388EE7B9E3103L;
    private const int sU64Div1e8Hi = 26;
    private const long divisor1e8 = 100_000_000L;

    public static void uIntToASCII(int digitPrintCount, int u, Span<byte> ascii, int off)
    {
        verify("", u >= 0);
        u64ToASCII(digitPrintCount, (long)u, ascii, off);
    }

    // Render the low `digitPrintCount` decimal digits of `value` into `ascii`
    // starting at `off`.
    public static void u64ToASCII(int digitPrintCount, long value, Span<byte> ascii, int off)
    {
        int digitsRemaining = digitPrintCount;
        int ich = off + digitsRemaining;
        long t = value;
        while (digitsRemaining >= 8)
        {
            long q = ushr_64_64(umulHi_64_64x64(t, mU64Div1e8), sU64Div1e8Hi);
            long r = t - (q * divisor1e8);
            t = q;
            render8DigitsBeforeIndex(r, ascii, ich);
            ich -= 8;
            digitsRemaining -= 8;
        }
        if (digitsRemaining > 0)
        {
            renderTailDigitsBeforeIndex(digitsRemaining, t, ascii, ich);
        }
    }

    // Render the low `digitPrintCount` decimal digits of `value` into `ascii`
    // starting at `off`.
    public static void u128ToASCII(int digitPrintCount, U128 value, Span<byte> ascii, int off)
    {
        long hi = value.dw1;
        long lo = value.dw0;
        int ich = off + digitPrintCount;
        int remainingDigitCount = digitPrintCount;

        const long mask32 = 0xFFFF_FFFFL;

        while (hi != 0)
        {
            // Schoolbook division of (hi, lo) by 1e8, eight digits at a time.
            long q2 = ushr_64_64(umulHi_64_64x64(hi, mU64Div1e8), sU64Div1e8Hi);
            long r2 = hi - (q2 * divisor1e8);
            long s2 = (r2 << 32) | hi32_64(lo);
            long q1 = ushr_64_64(umulHi_64_64x64(s2, mU64Div1e8), sU64Div1e8Hi);
            long r1 = s2 - (q1 * divisor1e8);
            long s1 = (r1 << 32) | (lo & mask32);
            long q0 = ushr_64_64(umulHi_64_64x64(s1, mU64Div1e8), sU64Div1e8Hi);
            long r0 = s1 - (q0 * divisor1e8);

            lo = (q1 << 32) + q0;
            hi = q2;
            render8DigitsBeforeIndex(r0, ascii, ich);
            ich -= 8;
            remainingDigitCount -= 8;
        }
        while (remainingDigitCount >= 8)
        {
            long q = ushr_64_64(umulHi_64_64x64(lo, mU64Div1e8), sU64Div1e8Hi);
            long r = lo - (q * divisor1e8);
            lo = q;
            render8DigitsBeforeIndex(r, ascii, ich);
            ich -= 8;
            remainingDigitCount -= 8;
        }
        if (remainingDigitCount > 0)
        {
            renderTailDigitsBeforeIndex(remainingDigitCount, lo, ascii, ich);
        }
    }

    // Writes the 8 digits of dw < 1e8 to ascii[offMaxx - 8 .. offMaxx - 1]: two QUAD_TAB
    // stores.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void render8DigitsBeforeIndex(long dw, Span<byte> ascii, int offMaxx)
    {
        long abcd = ushr_64_64(umulHi_64_64x64(dw, mU64Div1e4), sU64Div1e4Hi);
        long efgh = dw - (abcd * 10000);
        storeQuad(ascii, offMaxx - 8, (ulong)abcd);
        storeQuad(ascii, offMaxx - 4, (ulong)efgh);
    }

    public static void renderTailDigitsBeforeIndex(int renderDigitCount, long value, Span<byte> ascii, int offMaxx)
    {
        long t = value;
        int remainingDigitCount = renderDigitCount;
        int ib = offMaxx;
        const byte zero = ascii_0;

        while (remainingDigitCount >= 4)
        {
            long t0 = ushr_64_64(umulHi_64_64x64(t, mU64Div1e4), sU64Div1e4Hi);
            long abcd = t - (t0 * 10000L);
            t = t0;
            storeQuad(ascii, ib - 4, (ulong)abcd);
            ib -= 4;
            remainingDigitCount -= 4;
        }
        while (remainingDigitCount > 0)
        {
            long divTen = ushr_64_64(t * 0xCCCCCCCDL, 35);
            byte digit = (byte)(t - (divTen * 10L));
            ib -= 1;
            ascii[ib] = (byte)(zero + digit);
            t = divTen;
            remainingDigitCount -= 1;
        }
    }
}

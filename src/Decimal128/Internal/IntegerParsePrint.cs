// Integer-to-ASCII rendering for the print routines: 64- and 128-bit magnitudes via
// reciprocal-multiply digit extraction, 8 digits at a time, then the tail. Print-only,
// despite the name. The magic constants divide by powers of 10; dwords are signed
// long, and sign-bit-set constants are written from the unsigned value they
// represent.
//
// In C#: the renderers fill digits through a raw byte pointer without bounds checking.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.D128Constants;

namespace Decimal128.Internal;

internal static class IntegerParsePrint
{
    // Reciprocal-multiply magic constants for division by powers of 10.
    private const long mU32Div1e1 = 0xCCCCCCCDL;
    private const int sU32Div1e1 = 35;
    private const long mU32Div1e2 = 0x51EB851FL;
    private const int sU32Div1e2 = 37;
    private const long mU64Div1e4 = 0x346DC5D63886594BL;
    private const int sU64Div1e4Hi = 11;
    private const long mU64Div1e8 = -0x543388EE7B9E3103L;
    private const int sU64Div1e8Hi = 26;
    private const long divisor1e8 = 100_000_000L;

    public static void writeByte(Span<char> p, int off, byte b)
    {
        p[off] = (char)b;
    }

    public static byte readByte(ReadOnlySpan<char> p, int off)
    {
        return (byte)p[off];
    }

    public static void uIntToASCII(int digitPrintCount, int u, Span<char> ascii, int off)
    {
        verify("", u >= 0);
        u64ToASCII(digitPrintCount, (long)u, ascii, off);
    }

    // Render the low `digitPrintCount` decimal digits of `value` into `ascii`
    // starting at `off`. Returns `digitPrintCount`.
    public static void u64ToASCII(int digitPrintCount, long value, Span<char> ascii, int off)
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
    // starting at `off`. Returns `digitPrintCount`.
    public static void u128ToASCII(int digitPrintCount, U128 value, Span<char> ascii, int off)
    {
        long hi = value.dw1;
        long lo = value.dw0;
        int ich = off + digitPrintCount;
        int remainingDigitCount = digitPrintCount;

        const long mask32 = 0xFFFF_FFFFL;

        while (hi != 0)
        {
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

    private static void render8DigitsBeforeIndex(long dw, Span<char> ascii, int offMaxx)
    {
        long abcd = ushr_64_64(umulHi_64_64x64(dw, mU64Div1e4), sU64Div1e4Hi);
        long efgh = dw - (abcd * 10000);

        long ab = ushr_64_64(abcd * mU32Div1e2, sU32Div1e2);
        long cd = abcd - (ab * 100);
        long ef = ushr_64_64(efgh * mU32Div1e2, sU32Div1e2);
        long gh = efgh - (ef * 100);

        long a = ushr_64_64(ab * mU32Div1e1, sU32Div1e1);
        long b = ab - (a * 10);
        long c = ushr_64_64(cd * mU32Div1e1, sU32Div1e1);
        long d = cd - (c * 10);
        long e = ushr_64_64(ef * mU32Div1e1, sU32Div1e1);
        long f = ef - (e * 10);
        long g = ushr_64_64(gh * mU32Div1e1, sU32Div1e1);
        long h = gh - (g * 10);

        writeByte(ascii, offMaxx - 8, (byte)(a + ascii_0));
        writeByte(ascii, offMaxx - 7, (byte)(b + ascii_0));
        writeByte(ascii, offMaxx - 6, (byte)(c + ascii_0));
        writeByte(ascii, offMaxx - 5, (byte)(d + ascii_0));
        writeByte(ascii, offMaxx - 4, (byte)(e + ascii_0));
        writeByte(ascii, offMaxx - 3, (byte)(f + ascii_0));
        writeByte(ascii, offMaxx - 2, (byte)(g + ascii_0));
        writeByte(ascii, offMaxx - 1, (byte)(h + ascii_0));
    }

    public static void renderTailDigitsBeforeIndex(int renderDigitCount, long value, Span<char> ascii, int offMaxx)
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
            long ab = ushr_64_64(abcd * mU32Div1e2, sU32Div1e2);
            long cd = abcd - (ab * 100L);
            long a = ushr_64_64(ab * mU32Div1e1, sU32Div1e1);
            long b = ab - (a * 10L);
            long c = ushr_64_64(cd * mU32Div1e1, sU32Div1e1);
            long d = cd - (c * 10L);
            writeByte(ascii, ib - 4, (byte)(a + zero));
            writeByte(ascii, ib - 3, (byte)(b + zero));
            writeByte(ascii, ib - 2, (byte)(c + zero));
            writeByte(ascii, ib - 1, (byte)(d + zero));
            ib -= 4;
            remainingDigitCount -= 4;
        }
        while (remainingDigitCount > 0)
        {
            long divTen = ushr_64_64(t * 0xCCCCCCCDL, 35);
            byte digit = (byte)(t - (divTen * 10L));
            ib -= 1;
            writeByte(ascii, ib, (byte)(zero + digit));
            t = divTen;
            remainingDigitCount -= 1;
        }
    }
}

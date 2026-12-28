// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Test-corpus operand hex parsers. These decode the *dialects* the test
// corpora are written in — Intel BID readtest hex ("[hi,lo]") and IBM dectest
// DPD hex ("#" + 32 or 16 nibbles) — not a core codec concern, so they live in the
// test harness rather than in the package-internal codec. They assemble a raw
// U128 bit pattern which the tests then feed to the real decoders. The
// (value, ok) tuple contract matches the former core methods exactly.

using Decimal128.Internal;

namespace Decimal128.Tests;

internal static class CodecHexParse
{
    // bid128ParseIntelHex parses an Intel BID-128 readtest value: a bracketed
    // pair of 16-hex-digit words "[hi,lo]" (35 chars) or the comma-less
    // "[hilo]" run of 32 hex digits (34 chars).
    public static (U128, bool) bid128ParseIntelHex(string s)
    {
        int n = s.Length;
        if (n != 34 && n != 35)
        {
            return (default, false);
        }
        if (s[0] != '[' || s[n - 1] != ']')
        {
            return (default, false);
        }
        int hiStart, loStart;
        if (n == 35)
        {
            if (s[17] != ',')
            {
                return (default, false);
            }
            hiStart = 1;
            loStart = 18;
        }
        else
        {
            hiStart = 1;
            loStart = 17;
        }
        if (!parseHex16(s, hiStart, out long hi))
        {
            return (default, false);
        }
        if (!parseHex16(s, loStart, out long lo))
        {
            return (default, false);
        }
        return (U128Arith.fromLoHi_128_64x64(lo, hi), true);
    }

    // dpd128ParseDecTestHex parses an IBM dectest "#" + 32-hex-digit DPD pattern.
    public static (U128, bool) dpd128ParseDecTestHex(string s)
    {
        if (s.Length != 33)
        {
            return (default, false);
        }
        if (s[0] != '#')
        {
            return (default, false);
        }
        if (!parseHex16(s, 1, out long hi))
        {
            return (default, false);
        }
        if (!parseHex16(s, 17, out long lo))
        {
            return (default, false);
        }
        return (U128Arith.fromLoHi_128_64x64(lo, hi), true);
    }

    // dpd64ParseDecTestHex parses an IBM dectest "#" + 16-hex-digit decimal64 DPD pattern.
    public static (long, bool) dpd64ParseDecTestHex(string s)
    {
        if (s.Length != 17)
        {
            return (0, false);
        }
        if (s[0] != '#')
        {
            return (0, false);
        }
        if (!parseHex16(s, 1, out long dw))
        {
            return (0, false);
        }
        return (dw, true);
    }

    // parseHex16 reads exactly 16 hex nibbles from s starting at off into dw,
    // returning false on any non-hex character.
    private static bool parseHex16(string s, int off, out long dw)
    {
        dw = 0;
        int i = 0;
        while (i < 16)
        {
            char ch = s[off + i];
            long nib;
            if (ch >= '0' && ch <= '9')
            {
                nib = (long)(ch - '0');
            }
            else if (ch >= 'A' && ch <= 'F')
            {
                nib = (long)(ch - 'A' + 10);
            }
            else if (ch >= 'a' && ch <= 'f')
            {
                nib = (long)(ch - 'a' + 10);
            }
            else
            {
                return false;
            }
            dw = (dw << 4) | nib;
            i += 1;
        }
        return true;
    }
}

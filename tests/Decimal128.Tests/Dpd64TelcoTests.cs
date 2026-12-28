// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.D128CodecDpd;
using static Decimal128.Internal.d128;

namespace Decimal128.Tests;

// Telco corpus cross-check for the decimal64 (DPD) decoder d128_from_dpd64.
//
// The shared decimal128-resources submodule (mounted at <repo>/resources) holds each
// telco call duration twice:
//   *.testr / *.1e6r : the duration as a big-endian dpd64 word (8 bytes each)
//   *.testb / *.1e6b : the SAME duration as a plain big-endian uint64 integer
// Every duration is 1..2641 with exponent 0, so decoding the dpd64 word must be
// bitwise-equal to the integer built as decimalFNZ(false, 0, integer). Only whole
// 8-byte records are read; the trailing partial byte in the 10-record files is
// ignored. The 1e6 case skips when its files are absent.
public class Dpd64TelcoTests
{
    private const int RECLEN = 8;

    private static ulong readBeUint64(byte[] bytes, int off)
    {
        return ((ulong)bytes[off] << 56) | ((ulong)bytes[off + 1] << 48)
            | ((ulong)bytes[off + 2] << 40) | ((ulong)bytes[off + 3] << 32)
            | ((ulong)bytes[off + 4] << 24) | ((ulong)bytes[off + 5] << 16)
            | ((ulong)bytes[off + 6] << 8) | bytes[off + 7];
    }

    // <repo>/resources/telco, next to the rosetta corpora.
    private static string telcoDir() => Path.GetFullPath(Path.Combine(Rosetta.ResourcesPath, "..", "telco"));

    // Cross-checks every whole 8-byte record of rName (dpd64) against bName (uint64
    // integer). Returns the number of records checked, or -1 if absent.
    private static int crossCheck(string rName, string bName)
    {
        string rPath = Path.Combine(telcoDir(), rName);
        string bPath = Path.Combine(telcoDir(), bName);
        if (!File.Exists(rPath) || !File.Exists(bPath))
        {
            return -1;
        }
        byte[] rBytes = File.ReadAllBytes(rPath);
        byte[] bBytes = File.ReadAllBytes(bPath);
        int records = Math.Min(rBytes.Length, bBytes.Length) / RECLEN;
        for (int i = 0; i < records; i++)
        {
            int off = i * RECLEN;
            ulong dpd64 = readBeUint64(rBytes, off);
            ulong integer = readBeUint64(bBytes, off);
            d128 decoded = d128_from_dpd64(dpd64);
            // The 1e6 telco corpus includes zero-duration records (dpd64 +0e0), which
            // decimalFNZ rejects; those decode to positive zero at exponent 0.
            d128 expected = (integer == 0) ? d128_zero(false, 0) : decimalFNZ_64x64(false, 0, (long)integer, 0);
            Assert.True(d128_bitwiseEQ(decoded, expected),
                $"telco dpd64 record {i} ({rName}): dpd64=0x{dpd64:x} int={integer}");
        }
        return records;
    }

    [Fact]
    public void telcoSmoke()
    {
        int checkedN = crossCheck("telco.testr", "telco.testb");
        if (checkedN < 0)
        {
            return; // telco.testr/telco.testb absent
        }
        Assert.True(checkedN >= 10, "expected >= 10 telco records, checked " + checkedN);
    }

    [Fact]
    public void telcoOneMillion()
    {
        int checkedN = crossCheck("expon180.1e6r", "expon180.1e6b");
        if (checkedN < 0)
        {
            return; // expon180.1e6r/expon180.1e6b absent
        }
        Assert.True(checkedN >= 1_000_000, "expected 1e6 telco records, checked " + checkedN);
    }
}

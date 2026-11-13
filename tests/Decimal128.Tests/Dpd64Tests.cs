// Decode tests for the decimal64 (DPD) decoder d128_from_dpd64.
//
// decimal64 is a strict subset of decimal128, so decoding a 64-bit DPD word is
// exact: the resulting d128 must be bitwise-equal to the same value built from
// the Core factories. There is no decimal64 ENCODER (decode-only scope), so each
// hand case pairs a 64-bit DPD pattern with its expected d128 rather than
// round-tripping. The telco corpus cross-check decodes each dpd64 duration and
// compares it against the same duration held as a plain big-endian integer.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Xunit;
using Decimal128.Internal;
using static Decimal128.Internal.D128CodecDpd;

namespace Decimal128.Tests;

public class Dpd64Tests
{
    private readonly record struct Tc(string Name, ulong Dpd64, d128 Expected);

    [Fact]
    public void Dpd64Decode_HandVectors()
    {
        var cases = new List<Tc>
        {
            // Case A finite (leading digit 0..7)
            new("one", 0x2238000000000001UL, d128.decimalFNZ_64x64(false, 0, 1, 0)),
            new("negOne", 0xA238000000000001UL, d128.decimalFNZ_64x64(true, 0, 1, 0)),
            new("seven", 0x2238000000000007UL, d128.decimalFNZ_64x64(false, 0, 7, 0)),
            new("thousand", 0x2238000000000400UL, d128.decimalFNZ_64x64(false, 0, 1000, 0)),
            new("oneDotZeroZero", 0x2230000000000080UL, d128.decimalFNZ_64x64(false, -2, 100, 0)),
            new("tenToThe15_leadingDigit", 0x2638000000000000UL,
                d128.decimalFNZ_64x64(false, 0, 1_000_000_000_000_000L, 0)),

            // Case B finite (leading digit 8 or 9)
            new("caseB_nineLeading", 0x6E38000000000000UL,
                d128.decimalFNZ_64x64(false, 0, 9_000_000_000_000_000L, 0)),

            // zero preserves sign and quantum
            new("posZero_q0", 0x2238000000000000UL, d128.d128_zero(false, 0)),
            new("negZero_q0", 0xA238000000000000UL, d128.d128_zero(true, 0)),

            // specials
            new("posInfinity", 0x7800000000000000UL, d128.d128_infinity(false)),
            new("negInfinity", 0xF800000000000000UL, d128.d128_infinity(true)),
            new("posQNaN", 0x7C00000000000000UL, d128.d128_nan_64x64(false, false, 0, 0)),
            new("posSNaN", 0x7E00000000000000UL, d128.d128_nan_64x64(false, true, 0, 0)),
            new("negQNaN", 0xFC00000000000000UL, d128.d128_nan_64x64(true, false, 0, 0)),

            // NaN payloads (DPD declets)
            new("qnan_payload_5", 0x7C00000000000005UL, d128.d128_nan_64x64(false, false, 5, 0)),
            new("qnan_payload_1000", 0x7C00000000000400UL, d128.d128_nan_64x64(false, false, 1000, 0)),
            new("snan_payload_5", 0x7E00000000000005UL, d128.d128_nan_64x64(false, true, 5, 0)),
        };

        foreach (var tc in cases)
        {
            d128 decoded = d128_from_dpd64(tc.Dpd64);
            Assert.True(d128.d128_bitwiseEQ(decoded, tc.Expected), $"dpd64 decode mismatch for {tc.Name}");
            Assert.Equal(d128.d128_isNAN(tc.Expected), d128.d128_isNAN(decoded));
            Assert.Equal(d128.d128_isSNAN(tc.Expected), d128.d128_isSNAN(decoded));
            Assert.Equal(d128.d128_isINF(tc.Expected), d128.d128_isINF(decoded));
            Assert.Equal(d128.d128_isZER(tc.Expected), d128.d128_isZER(decoded));
            Assert.Equal(d128.d128_signFlag(tc.Expected), d128.d128_signFlag(decoded));
            if (d128.d128_isFNZ(tc.Expected))
            {
                Assert.Equal(d128.d128_qExp(tc.Expected), d128.d128_qExp(decoded));
            }
        }
    }

    // Telco cross-check: telco.testr holds 10 durations as dpd64 words, telco.testb
    // holds the SAME durations as plain big-endian uint64 integers. Each decoded
    // dpd64 must bitwise-equal FNZ(false, 0, integer). Whole 8-byte records only;
    // the trailing partial byte in the 10-record files is ignored.
    [Fact]
    public void Dpd64Decode_TelcoTest()
    {
        string dir = ResolveTelcoPath();
        CrossCheckTelco(Path.Combine(dir, "telco.testr"), Path.Combine(dir, "telco.testb"));
    }

    // 1,000,000-record cross-check; skipped if the (large) corpus files are absent.
    [Fact]
    public void Dpd64Decode_TelcoExpon1e6()
    {
        string dir = ResolveTelcoPath();
        string rFile = Path.Combine(dir, "expon180.1e6r");
        string bFile = Path.Combine(dir, "expon180.1e6b");
        if (!File.Exists(rFile) || !File.Exists(bFile))
        {
            return; // corpus not present; skip
        }
        CrossCheckTelco(rFile, bFile);
    }

    private static void CrossCheckTelco(string rFile, string bFile)
    {
        byte[] rBytes = File.ReadAllBytes(rFile);
        byte[] bBytes = File.ReadAllBytes(bFile);
        int records = Math.Min(rBytes.Length, bBytes.Length) / 8;
        Assert.True(records > 0, $"no telco records in {rFile}");

        for (int i = 0; i < records; i++)
        {
            int off = i * 8;
            ulong dpd = ReadBigEndianU64(rBytes, off);
            ulong intVal = ReadBigEndianU64(bBytes, off);

            d128 decoded = d128_from_dpd64(dpd);
            d128 expected = (intVal == 0)
                ? d128.d128_zero(false, 0)
                : d128.decimalFNZ_64x64(false, 0, unchecked((long)intVal), 0);
            Assert.True(d128.d128_bitwiseEQ(decoded, expected),
                $"telco dpd64 mismatch at record {i}: dpd=0x{dpd:X16} int={intVal}");
        }
    }

    private static ulong ReadBigEndianU64(byte[] b, int off)
    {
        return ((ulong)b[off] << 56) | ((ulong)b[off + 1] << 48) |
               ((ulong)b[off + 2] << 40) | ((ulong)b[off + 3] << 32) |
               ((ulong)b[off + 4] << 24) | ((ulong)b[off + 5] << 16) |
               ((ulong)b[off + 6] << 8) | b[off + 7];
    }

    // Resolve <repo>/resources/telco, honoring the DECIMAL128_TEST_RESOURCES
    // override (which points at resources/rosetta) by walking up to its parent.
    private static string ResolveTelcoPath([CallerFilePath] string thisFile = "")
    {
        string? env = Environment.GetEnvironmentVariable("DECIMAL128_TEST_RESOURCES");
        if (!string.IsNullOrEmpty(env))
        {
            return Path.GetFullPath(Path.Combine(env, "..", "telco"));
        }
        string testsDir = Path.GetDirectoryName(thisFile)!;
        return Path.GetFullPath(Path.Combine(testsDir, "..", "..", "resources", "telco"));
    }
}

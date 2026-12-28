// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Shared test helpers: the BigInteger oracle conversions, U128 construction from limbs,
// and an equality assertion that carries a message.

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Decimal128.Internal;

namespace Decimal128.Tests;

internal static class TestSupport
{
    // Low 64 bits of x as a two's-complement limb.
    internal static long lo64(BigInteger x) => (long)(ulong)(x & ulong.MaxValue);

    // Non-negative residue of a modulo m.
    internal static BigInteger mod(BigInteger a, BigInteger m)
    {
        BigInteger r = a % m;
        return (r.Sign < 0) ? r + m : r;
    }

    internal static BigInteger u(long x) => (ulong)x;

    // A uniformly random 64-bit limb (Random.NextInt64 never sets the sign bit).
    internal static long nextLong(Random rng)
    {
        Span<byte> b = stackalloc byte[8];
        rng.NextBytes(b);
        return BitConverter.ToInt64(b);
    }

    internal static U128 u128Of(long dw0, long dw1) => U128Arith.fromLoHi_128_64x64(dw0, dw1);

    internal static BigInteger big256(U256 v) =>
        (u(v.dw3) << 192) | (u(v.dw2) << 128) | (u(v.dw1) << 64) | u(v.dw0);

    // Decimal rendering of a U256 (the Swift/Java U256 description; C# has none).
    internal static string dec(U256 v) => big256(v).ToString(CultureInfo.InvariantCulture);

    internal static U256 u256Of(BigInteger v) =>
        new U256(lo64(v), lo64(v >> 64), lo64(v >> 128), lo64(v >> 192));

    // A decimal literal, `_` separators allowed.
    internal static U256 u256Of(string decimalDigits) =>
        u256Of(BigInteger.Parse(decimalDigits.Replace("_", ""), CultureInfo.InvariantCulture));

    // Asserts that kernel(args) traps: runs it in the Decimal128.TrapProbe child process
    // (Verify.impossible is Environment.FailFast, which no in-process handler survives)
    // and expects it to abort. A pow10 argument goes last, as in the kernel.
    internal static void expectTrap(string kernel, params long[] args)
    {
        string probe = Path.Combine(AppContext.BaseDirectory, "Decimal128.TrapProbe.dll");
        string host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        var psi = new ProcessStartInfo(host)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(probe);
        psi.ArgumentList.Add(kernel);
        foreach (long a in args)
        {
            psi.ArgumentList.Add(a.ToString(CultureInfo.InvariantCulture));
        }
        using Process proc = Process.Start(psi)!;
        proc.StandardOutput.ReadToEnd();
        string err = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        // FailFast reports "Process terminated." on stderr; a probe that failed to start
        // also exits non-zero, so the exit code alone does not prove the trap.
        Assert.True(proc.ExitCode != 0 && err.Contains("Process terminated."),
            $"{kernel}({string.Join(", ", args)}) did not trap (exit {proc.ExitCode}) {err}");
    }
}

internal static class Check
{
    internal static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            Assert.Fail($"{what}: expected {expected}, got {actual}");
        }
    }
}

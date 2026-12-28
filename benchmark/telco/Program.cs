// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using Decimal128;

namespace Decimal128.Telco;

class Program
{
    // Absolute path to the decimal128-resources submodule, captured at compile
    // time from this source file's location (cwd-independent).
    static string ResourcesDir([System.Runtime.CompilerServices.CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "resources"));

    static void Main(string[] args)
    {
        var sumT = new Decimal128(0);
        var sumB = new Decimal128(0);
        var sumD = new Decimal128(0);

        var baserate = Decimal128.Parse("0.0013");
        var distrate = Decimal128.Parse("0.00894");
        var basetax = Decimal128.Parse("0.0675");
        var disttax = Decimal128.Parse("0.0341");
        var quantumHundredth = Decimal128.Parse("0.01");

        var ctxHalfEven = new Context(Rounding.TiesToEven);
        var ctxTowardZero = new Context(Rounding.TowardZero);

        // Default input: the 1e6 primary workload from the decimal128-resources
        // submodule (cwd-independent). Override with a path argument.
        string filein = Path.Combine(ResourcesDir(), "telco", "expon180.1e6b");
        string fileou = Path.Combine(Path.GetTempPath(), "benchmark", "telco", "out", "csharp", "telco.out");
        bool calc = true;
        bool tax = true;

        int j = 0;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("-"))
            {
                switch (args[i])
                {
                    case "-nocalc":
                        calc = false;
                        break;
                    case "-notax":
                        tax = false;
                        break;
                    default:
                        Console.WriteLine($"Flag '{args[i]}' ignored");
                        break;
                }
            }
            else
            {
                j++;
                if (j == 1)
                    filein = args[i];
                else if (j == 2)
                    fileou = args[i];
                else
                    Console.WriteLine($"Extra parameter '{args[i]}' ignored");
            }
        }

        Console.WriteLine($"telco decimal128-csharp benchmark; processing '{filein}'");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fileou)!);
            if (File.Exists(fileou))
            {
                File.Delete(fileou);
            }
        }
        catch (IOException) {}

        if (!File.Exists(filein))
        {
            Console.WriteLine($"Error: file '{filein}' not found");
            Environment.Exit(1);
        }

        using (var fsIn = new FileStream(filein, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
        using (var fsOut = new FileStream(fileou, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        using (var writer = new StreamWriter(fsOut, Encoding.ASCII))
        {
            writer.NewLine = "\r\n";

            byte[] buffer = new byte[8];
            int numbers = 0;

            var stopwatch = Stopwatch.StartNew();

            while (fsIn.Read(buffer, 0, 8) == 8)
            {
                numbers++;
                string outStr;

                if (calc)
                {
                    // Decode big-endian uint64
                    ulong duration = ((ulong)buffer[0] << 56) |
                                     ((ulong)buffer[1] << 48) |
                                     ((ulong)buffer[2] << 40) |
                                     ((ulong)buffer[3] << 32) |
                                     ((ulong)buffer[4] << 24) |
                                     ((ulong)buffer[5] << 16) |
                                     ((ulong)buffer[6] << 8)  |
                                     buffer[7];

                    int calltype = (int)(duration & 1);

                    var n = new Decimal128(duration);
                    var rate = (calltype == 0) ? baserate : distrate;
                    var p = rate * n;

                    // Round price to 2 decimal places using round-half-even
                    p = ctxHalfEven.Quantize(p, quantumHundredth);

                    var t = p;
                    if (tax)
                    {
                        // Truncate basic tax to 2 decimal places (round toward zero)
                        var b = p * basetax;
                        b = ctxTowardZero.Quantize(b, quantumHundredth);
                        sumB += b;
                        t += b;

                        if (calltype != 0)
                        {
                            // Truncate distance tax to 2 decimal places (round toward zero)
                            var d = p * disttax;
                            d = ctxTowardZero.Quantize(d, quantumHundredth);
                            sumD += d;
                            t += d;
                        }
                    }
                    sumT += t;
                    outStr = t.ToString();
                }
                else
                {
                    outStr = "0.77";
                }

                writer.WriteLine(outStr);
            }

            writer.Flush();
            stopwatch.Stop();

            double totalUs = stopwatch.Elapsed.TotalMicroseconds;

            Console.WriteLine("-- telco C# benchmark result --");
            Console.WriteLine($"   {numbers} numbers read from '{filein}'");
            Console.WriteLine($"   Time per number: {totalUs / numbers:F3}us [{numbers}]");
            Console.WriteLine("--");
            Console.WriteLine($"   sumT = {sumT}");
            Console.WriteLine($"   sumB = {sumB}");
            Console.WriteLine($"   sumD = {sumD}");
        }
    }
}

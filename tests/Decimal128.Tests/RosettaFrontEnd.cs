// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Decimal128.Internal;

namespace Decimal128.Tests;

// Source-independent Rosetta FRONT-END (data model + four parsers + include/exclude
// maps + skip lists + operand codec + rounding-token bridge). Declared as a partial
// of Rosetta so the net10 core dispatch (RosettaDispatch.cs) calls these unchanged;
// ALSO linked into Decimal128.Net11.Rosetta, which drives the same cases against
// System.Numerics.Decimal128. Nothing here touches the core dispatch or flags.
public partial class Rosetta
{
    // The Rosetta corpora live once in the shared decimal128-resources submodule,
    // mounted at <repo>/resources (resources/rosetta), rather than duplicated per
    // port. Resolve them without hardcoding a machine path: honor the
    // DECIMAL128_TEST_RESOURCES env override (used by CI / relocated checkouts),
    // else derive the repo root from this source file — the .NET analog of rust's
    // CARGO_MANIFEST_DIR (captured at compile time via [CallerFilePath]).
    internal static readonly string ResourcesPath = ResolveResourcesPath();

    private static string ResolveResourcesPath([CallerFilePath] string thisFile = "")
    {
        string? env = Environment.GetEnvironmentVariable("DECIMAL128_TEST_RESOURCES");
        if (!string.IsNullOrEmpty(env))
        {
            return env;
        }
        // thisFile = <repo>/tests/Decimal128.Tests/RosettaFrontEnd.cs
        string testsDir = Path.GetDirectoryName(thisFile)!;
        return Path.GetFullPath(Path.Combine(testsDir, "..", "..", "resources", "rosetta"));
    }
    private static string flagLettersCanonical(string s)
    {
        bool x = false, u = false, o = false, z = false, i = false;
        foreach (char ch in s)
        {
            switch (ch)
            {
                case 'x': x = true; break;
                case 'u': u = true; break;
                case 'o': o = true; break;
                case 'z': z = true; break;
                case 'i': i = true; break;
            }
        }
        var sb = new StringBuilder();
        if (x) sb.Append('x');
        if (u) sb.Append('u');
        if (o) sb.Append('o');
        if (z) sb.Append('z');
        if (i) sb.Append('i');
        return sb.ToString();
    }

    internal static d128 decodeOperand(string s)
    {
        if (s == "#" || s == "S")
        {
            return d128.D128_SNAN0;
        }
        if (s == "Q")
        {
            return d128.D128_QNAN0;
        }
        if (s.Length > 0)
        {
            if (s[0] == '#')
            {
                var (u, ok) = CodecHexParse.dpd128ParseDecTestHex(s);
                if (ok)
                {
                    return D128CodecDpd.d128_from_dpd128(u);
                }
            }
            else if (s[0] == '[')
            {
                var (u, ok) = CodecHexParse.bid128ParseIntelHex(s);
                if (ok)
                {
                    return D128CodecBid.d128_from_bid128(u);
                }
            }
        }
        return D128Parse.d128_parseOrNaN(s);
    }

    internal static Round roundingFromToken(string tok)
    {
        return tok switch
        {
            "TIES_TO_EVEN" => Round.ROUND_TIES_TO_EVEN,
            "TIES_TO_AWAY" => Round.ROUND_TIES_TO_AWAY,
            "TOWARD_ZERO" => Round.ROUND_TOWARD_ZERO,
            "TOWARD_POSITIVE" => Round.ROUND_TOWARD_POSITIVE,
            "TOWARD_NEGATIVE" => Round.ROUND_TOWARD_NEGATIVE,
            "AWAY_FROM_ZERO" => Round.ROUND_AWAY_FROM_ZERO,
            "05_UP" => Round.ROUND_05_UP,
            _ => Round.ROUND_TIES_TO_EVEN
        };
    }
    // Parse a decimal64 operand written as a 16-hex word (optionally bracketed,
    // "[XXXXXXXXXXXXXXXX]") to its raw ulong bits. Op-specific: the from_bid64 /
    // from_dpd64 arms carry a 16-hex decimal64 word that the generic
    // decodeOperand (32-hex bid128 / #dpd128 / decimal) would misparse.
    internal static ulong decode64Hex(string s)
    {
        string t = s;
        if (t.Length > 0 && t[0] == '[') t = t.Substring(1);
        if (t.Length > 0 && t[t.Length - 1] == ']') t = t.Substring(0, t.Length - 1);
        return Convert.ToUInt64(t, 16);
    }
    internal sealed class NativeParseException : Exception
    {
        internal NativeParseException(string message) : base(message) { }
    }

    // A native line is active unless blank or a // comment. Counted here without the
    // parser, so a line the parser drops shows up as a count mismatch.
    private static bool isActiveNativeLine(string line)
    {
        string t = line.Trim();
        return (t.Length != 0) && !t.StartsWith("//");
    }

    // One active native line; `where` is "file:line". The case's Text is prefixed with
    // it. A malformed active line throws with its location instead of being dropped.
    internal static RosettaCase parseNativeLine(string line, string where)
    {
        line = line.Trim();
        int arrow = line.IndexOf("->");
        if (arrow < 0)
        {
            throw new NativeParseException($"{where}: native: missing '->' in line: {line}");
        }
        string leftPart = line.Substring(0, arrow).Trim();
        string rightPart = line.Substring(arrow + 2).Trim();
        string[] left = leftPart.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string[] right = rightPart.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if ((left.Length < 2) || (right.Length < 1))
        {
            throw new NativeParseException($"{where}: native: need 'op rounding operands... -> result [flags]': {line}");
        }
        var c = new RosettaCase
        {
            Src = Source.Native,
            Text = where + ": " + line,
            Token = left[0],
            Operation = left[0],
            Rounding = left[1],
            Result = right[0]
        };
        for (int i = 2; i < left.Length; i++) c.Operands.Add(left[i]);
        if (right.Length > 1)
        {
            c.ExpectedFlags = flagLettersCanonical(string.Join("", right, 1, right.Length - 1));
        }
        return c;
    }

    internal static List<RosettaCase> loadNativeFile(string path)
    {
        string name = Path.GetFileName(path);
        var list = new List<RosettaCase>();
        int number = 0;
        foreach (var line in File.ReadLines(path))
        {
            number++;
            if (isActiveNativeLine(line))
            {
                list.Add(parseNativeLine(line, $"{name}:{number}"));
            }
        }
        return list;
    }

    // The number of active lines in a native file, counted without the parser.
    internal static int nativeActiveLines(string path)
    {
        int n = 0;
        foreach (var line in File.ReadLines(path))
        {
            if (isActiveNativeLine(line)) n++;
        }
        return n;
    }

    private static string dectestConditionsToFlags(string[] words, int startIndex)
    {
        var sb = new StringBuilder();
        for (int i = startIndex; i < words.Length; i++)
        {
            switch (words[i].ToLower())
            {
                case "inexact": sb.Append('x'); break;
                case "underflow": sb.Append('u'); break;
                case "overflow": sb.Append('o'); break;
                case "division_by_zero": sb.Append('z'); break;
                case "invalid_operation":
                case "division_undefined":
                case "division_impossible":
                case "conversion_syntax":
                    sb.Append('i');
                    break;
            }
        }
        return flagLettersCanonical(sb.ToString());
    }

    // Split a dectest line fragment on whitespace, honouring quoted tokens: a token
    // starting with ' or " runs to the matching quote (a doubled quote inside is a
    // literal quote) and is returned without its quotes, so a quoted operand may
    // contain spaces (dqBase needs this).
    private static List<string> dectestTokens(string s)
    {
        var outList = new List<string>();
        int i = 0, n = s.Length;
        while (i < n)
        {
            while (i < n && char.IsWhiteSpace(s[i])) i++;
            if (i >= n) break;
            char q = s[i];
            if (q != '\'' && q != '"')
            {
                int start = i;
                while (i < n && !char.IsWhiteSpace(s[i])) i++;
                outList.Add(s.Substring(start, i - start));
                continue;
            }
            var sb = new StringBuilder();
            i++;
            while (i < n)
            {
                if (s[i] == q)
                {
                    if (i + 1 < n && s[i + 1] == q)
                    {
                        sb.Append(q);
                        i += 2;
                        continue;
                    }
                    i++;
                    break;
                }
                sb.Append(s[i]);
                i++;
            }
            outList.Add(sb.ToString());
        }
        return outList;
    }

    // Strips a trailing `--` comment: the leftmost `--` outside a single- or
    // double-quoted operand (dqbas504 toSci '--1', dqbas555 toSci '1E--1';
    // RosettaHarnessAlignmentWorkOrder.md Phase 4). A doubled quote toggles twice.
    private static string stripDectestComment(string line)
    {
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote == '\0')
            {
                if (c == '\'' || c == '"') quote = c;
                else if (c == '-' && i + 1 < line.Length && line[i + 1] == '-') return line.Substring(0, i);
            }
            else if (c == quote)
            {
                quote = '\0';
            }
        }
        return line;
    }

    private static RosettaCase parseDectestLine(string line, string rounding)
    {
        line = line.Trim();
        line = stripDectestComment(line).Trim();
        if (line == "") return null!;
        int arrow = line.IndexOf("->");
        if (arrow < 0) return null!;
        var left = dectestTokens(line.Substring(0, arrow));
        var right = dectestTokens(line.Substring(arrow + 2));
        if (left.Count < 3 || right.Count < 1) return null!;
        // Every operation maps through resources/rosetta/dectest.map (Rosetta.md §9);
        // an excluded or undecided token is dropped here and caught by
        // check_rosetta.py.
        string token = left[1].ToLowerInvariant();
        string? op = sharedOpFor("dectest", token);
        if (op == null) return null!;
        var c = new RosettaCase
        {
            Src = Source.Dectest,
            Text = line,
            Token = token,
            Operation = op,
            Result = right[0],
            Rounding = rounding
        };
        for (int i = 2; i < left.Count; i++)
        {
            c.Operands.Add(left[i]);
        }
        if (right.Count > 1)
        {
            c.ExpectedFlags = dectestConditionsToFlags(right.ToArray(), 1);
        }
        return c;
    }

    internal static (string, bool) parseDectestRounding(string line)
    {
        string l = line.Trim().ToLower();
        if (!l.StartsWith("rounding:")) return ("", false);
        string mode = l.Substring("rounding:".Length).Trim();
        return mode switch
        {
            "half_even" => ("TIES_TO_EVEN", true),
            "half_up" => ("TIES_TO_AWAY", true),
            "down" => ("TOWARD_ZERO", true),
            "ceiling" => ("TOWARD_POSITIVE", true),
            "floor" => ("TOWARD_NEGATIVE", true),
            "up" => ("AWAY_FROM_ZERO", true),
            "05up" => ("05_UP", true),
            _ => (roundingUnsupported, true)
        };
    }

    private static (int, bool) parseDectestPrecision(string line)
    {
        string l = line.Trim().ToLower();
        if (!l.StartsWith("precision:")) return (0, false);
        string precStr = l.Substring("precision:".Length).Trim();
        return (int.Parse(precStr), true);
    }

    internal const string roundingUnsupported = "UNSUPPORTED_ROUNDING";

    internal static List<RosettaCase> loadDectestFile(string path)
    {
        var list = new List<RosettaCase>();
        string rounding = "TIES_TO_EVEN";
        int precision = 34; // default
        // dectest.map's `precision` scope rule.
        int want = int.Parse(sharedScope("dectest", "precision"));
        foreach (var line in File.ReadLines(path))
        {
            var (r, okRnd) = parseDectestRounding(line);
            if (okRnd)
            {
                rounding = r;
                continue;
            }
            var (p, okPrec) = parseDectestPrecision(line);
            if (okPrec)
            {
                precision = p;
                continue;
            }
            var c = parseDectestLine(line, rounding);
            if (c == null || precision != want)
            {
                continue;
            }
            // A rounding directive with no IEEE 754 mode (half_down, 05up, ...) has no
            // mode to run the line in, and a bare "#" operand is decTest's null-operand
            // test, not a value: Swift's loader drops both, so every port loads the same
            // lines (WrapperDispatchCoverageWorkOrder.md WC-3, D-1).
            if (c.Rounding == roundingUnsupported || c.Operands.Contains("#"))
            {
                continue;
            }
            list.Add(c);
        }
        return list;
    }

    internal static RosettaCase? parseFptestLine(string line) => parseFptestSourceLine(line, Source.Fptest);

    internal static RosettaCase? parseCairoLine(string line) => parseFptestSourceLine(line, Source.Cairo);

    // fptest or cairo: the two share this line syntax; the source picks the map
    // (fptest.map / cairo.map) and the rounding-token dialect.
    private static RosettaCase? parseFptestSourceLine(string line, Source src)
    {
        string map = src == Source.Cairo ? "cairo" : "fptest";
        string trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith("--")) return null;
        string[] tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        // Coarse width pre-filter: only lines of fptest.map's `format` (d128).
        string format = sharedScope(map, "format");
        if (format.Length == 0 || !tokens[0].StartsWith(format, StringComparison.Ordinal)) return null;
        string op = tokens[0].Substring(format.Length);
        string roundStr = tokens[1];
        string rounding = roundStr switch
        {
            "=0" => "TIES_TO_EVEN",
            "=^" => "TIES_TO_AWAY",
            ">" => "TOWARD_POSITIVE",
            "<" => "TOWARD_NEGATIVE",
            "0" => "TOWARD_ZERO",
            // Cairo spells ties-to-away `h>`; fptest has no such token.
            "h>" when src == Source.Cairo => "TIES_TO_AWAY",
            _ => throw new Exception($"unknown fptest rounding: {roundStr}")
        };
        int idx = 2;
        string traps = "";
        if (idx < tokens.Length && isFptestExceptionStr(tokens[idx]))
        {
            traps = tokens[idx];
            idx++;
        }
        var operands = new List<string>();
        while (idx < tokens.Length && tokens[idx] != "->")
        {
            operands.Add(tokens[idx]);
            idx++;
        }
        if (idx >= tokens.Length) return null;
        idx++; // skip "->"
        if (idx >= tokens.Length) return null;
        string result = tokens[idx];
        idx++;
        string exceptions = idx < tokens.Length ? tokens[idx] : "";

        // Every operator maps through resources/rosetta/fptest.map; anything else is
        // dropped here and caught by check_rosetta.py.
        string? mappedOp = sharedOpFor(map, op);
        if (mappedOp == null) return null;

        return new RosettaCase
        {
            Src = src,
            Text = line,
            Token = op,
            Operation = mappedOp,
            Result = result,
            Rounding = rounding,
            ExpectedFlags = flagLettersCanonical(exceptions),
            Traps = traps,
            Operands = operands
        };
    }

    private static bool isFptestExceptionStr(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s)
        {
            if (c != 'x' && c != 'u' && c != 'o' && c != 'z' && c != 'i') return false;
        }
        return true;
    }

    // MARK: - Rosetta.md §9 operator partition
    //
    // Per source, every corpus operator token is in exactly one of include (token ->
    // dispatch token) or exclude (token -> reason it is not run); the coverage facts in
    // RosettaDispatch.cs fail otherwise. Keys and reasons are Swift's verbatim
    // (RosettaIntelMaps / RosettaDectestMaps / RosettaFptestMaps); include values are
    // this harness's dispatch tokens. Native is exempt (its tokens are dispatch names).

    // rosettaArity: the operand count every case of a dispatch token must carry (R-7).
    // A token missing here has no dispatch arm. An explicit table so it ports verbatim.
    internal static readonly Dictionary<string, int> rosettaArity = new()
    {
        ["d128_toString"] = 1,
        ["d128_toExpString"] = 1,
        ["d128_toEngString"] = 1,
        ["d128_toRawString"] = 1,
        ["d128_toIntelLibbidString"] = 1,
        ["d128_isSigned"] = 1,
        ["d128_isInf"] = 1,
        ["d128_isFinite"] = 1,
        ["d128_isNaN"] = 1,
        ["d128_isSignaling"] = 1,
        ["d128_isQNaN"] = 1,
        ["d128_isNormal"] = 1,
        ["d128_isSubnormal"] = 1,
        ["d128_isZero"] = 1,
        ["d128_quantexp"] = 1,
        ["d128_to_int64_rnint"] = 1,
        ["d128_to_int64_rninta"] = 1,
        ["d128_to_int64_ceil"] = 1,
        ["d128_to_int64_floor"] = 1,
        ["d128_to_int64_int"] = 1,
        ["d128_to_int64_xrnint"] = 1,
        ["d128_to_int64_xrninta"] = 1,
        ["d128_to_int64_xceil"] = 1,
        ["d128_to_int64_xfloor"] = 1,
        ["d128_to_int64_xint"] = 1,
        ["d128_to_uint64_rnint"] = 1,
        ["d128_to_uint64_rninta"] = 1,
        ["d128_to_uint64_ceil"] = 1,
        ["d128_to_uint64_floor"] = 1,
        ["d128_to_uint64_int"] = 1,
        ["d128_to_uint64_xrnint"] = 1,
        ["d128_to_uint64_xrninta"] = 1,
        ["d128_to_uint64_xceil"] = 1,
        ["d128_to_uint64_xfloor"] = 1,
        ["d128_to_uint64_xint"] = 1,
        ["d128_roundToIntegralSignalInexact"] = 1,
        ["tointegralx"] = 1,
        ["d128_round_integral_nearest_even"] = 1,
        ["d128_round_integral_nearest_away"] = 1,
        ["d128_round_integral_zero"] = 1,
        ["d128_round_integral_positive"] = 1,
        ["d128_round_integral_negative"] = 1,
        ["d128_sqrt_ctx"] = 1,
        ["squareroot"] = 1,
        ["d128_stripTrailingZeros"] = 1,
        ["reduce"] = 1,
        ["d128_logB_ctxnull"] = 1,
        ["logb"] = 1,
        ["d128_nextUp_ctxnull"] = 1,
        ["nextplus"] = 1,
        ["d128_nextDown_ctxnull"] = 1,
        ["nextminus"] = 1,
        ["d128_copy"] = 1,
        ["copy"] = 1,
        ["d128_abs"] = 1,
        ["copyabs"] = 1,
        ["d128_negate"] = 1,
        ["copynegate"] = 1,
        ["d128_ieeeClass"] = 1,
        ["class"] = 1,
        ["d128_canonical"] = 1,
        ["canonical"] = 1,
        ["d128_exp_ctx"] = 1,
        ["d128_exp10_ctx"] = 1,
        ["d128_log_ctx"] = 1,
        ["d128_log10_ctx"] = 1,
        ["d128_logp1_ctx"] = 1,
        ["d128_log2p1_ctx"] = 1,
        ["d128_log10p1_ctx"] = 1,
        ["d128_expm1_ctx"] = 1,
        ["d128_exp10m1_ctx"] = 1,
        ["d128_exp2_ctx"] = 1,
        ["d128_exp2m1_ctx"] = 1,
        ["d128_log2_ctx"] = 1,
        ["d128_rSqrt_ctx"] = 1,
        ["d128_fitsInt64"] = 1,
        ["d128_fitsUInt64"] = 1,
        ["d128_square_ctx"] = 1,
        ["d128_from_bid64"] = 1,
        ["d128_from_dpd64"] = 1,
        ["d128_parse"] = 1,
        ["apply"] = 1,
        ["abs"] = 1,
        ["minus"] = 1,
        ["tosci"] = 1,
        ["toeng"] = 1,
        ["from_int64"] = 1,
        ["from_uint64"] = 1,
        ["parse_ctx"] = 1,
        ["d128_parse_ctx"] = 1,
        ["round_integral_mode"] = 1,
        ["d128_roundToIntegral_ctx"] = 1,
        ["to_int64_xmode"] = 1,
        ["d128_toInt64SignalInexact_ctx"] = 1,
        ["d128_add_ctx"] = 2,
        ["add"] = 2,
        ["d128_subtract_ctx"] = 2,
        ["subtract"] = 2,
        ["d128_multiply_ctx"] = 2,
        ["multiply"] = 2,
        ["d128_divide_ctx"] = 2,
        ["divide"] = 2,
        ["d128_compare_ctx"] = 2,
        ["compare"] = 2,
        ["d128_compareSignaling_ctx"] = 2,
        ["comparesig"] = 2,
        ["d128_isEqual_ctx"] = 2,
        ["d128_isLess_ctx"] = 2,
        ["d128_isGreater_ctx"] = 2,
        ["d128_isGreaterEqual_ctx"] = 2,
        ["d128_isGreaterUnordered_ctx"] = 2,
        ["d128_isLessEqual_ctx"] = 2,
        ["d128_isLessUnordered_ctx"] = 2,
        ["d128_isNotEqual_ctx"] = 2,
        ["d128_isNotGreater_ctx"] = 2,
        ["d128_isNotLess_ctx"] = 2,
        ["d128_isOrdered_ctx"] = 2,
        ["d128_isUnordered_ctx"] = 2,
        ["d128_isEqualSignaling_ctx"] = 2,
        ["d128_isGreaterSignaling_ctx"] = 2,
        ["d128_isGreaterEqualSignaling_ctx"] = 2,
        ["d128_isGreaterUnorderedSignaling_ctx"] = 2,
        ["d128_isLessSignaling_ctx"] = 2,
        ["d128_isLessEqualSignaling_ctx"] = 2,
        ["d128_isLessUnorderedSignaling_ctx"] = 2,
        ["d128_isNotEqualSignaling_ctx"] = 2,
        ["d128_isNotGreaterSignaling_ctx"] = 2,
        ["d128_isNotLessSignaling_ctx"] = 2,
        ["d128_isOrderedSignaling_ctx"] = 2,
        ["d128_isUnorderedSignaling_ctx"] = 2,
        ["d128_totalOrderMag"] = 2,
        ["d128_divideInteger_ctx"] = 2,
        ["divideint"] = 2,
        ["d128_remainderTrunc_ctx"] = 2,
        ["remainder"] = 2,
        ["d128_remainderNear_ctx"] = 2,
        ["remaindernear"] = 2,
        ["d128_quantize_ctx"] = 2,
        ["quantize"] = 2,
        ["d128_scaleB_ctxnull"] = 2,
        ["scaleb"] = 2,
        ["d128_isSameQuantum"] = 2,
        ["samequantum"] = 2,
        ["d128_minimum_ctx"] = 2,
        ["d128_maximum_ctx"] = 2,
        ["d128_minimumMagnitude_ctx"] = 2,
        ["d128_maximumMagnitude_ctx"] = 2,
        ["d128_minimumNumber_ctx"] = 2,
        ["min"] = 2,
        ["d128_maximumNumber_ctx"] = 2,
        ["max"] = 2,
        ["d128_minimumMagnitudeNumber_ctx"] = 2,
        ["minmag"] = 2,
        ["d128_maximumMagnitudeNumber_ctx"] = 2,
        ["maxmag"] = 2,
        ["d128_totalOrder"] = 2,
        ["d128_compareTotal"] = 2,
        ["comparetotal"] = 2,
        ["d128_compareTotalMag"] = 2,
        ["comparetotmag"] = 2,
        ["d128_copySign"] = 2,
        ["copysign"] = 2,
        ["d128_pow_ctx"] = 2,
        ["d128_hypot_ctx"] = 2,
        ["d128_powr_ctx"] = 2,
        ["d128_pown_ctx"] = 2,
        ["d128_rootn_ctx"] = 2,
        ["d128_compound_ctx"] = 2,
        ["d128_fma_ctx"] = 3,
        ["fma"] = 3,
        ["fms"] = 3,
    };

    // fitOperands applies the R-7 operand-count rule. Too few operands is always an
    // error. Intel's own runner (readtest.c) splits a line by token count and passes
    // each function only the operands it takes, so an Intel line may carry extra
    // operands the op ignores (18 nextup/nextdown lines do): those are trimmed here.
    // Every other source must match exactly.
    internal static bool fitOperands(RosettaCase c)
    {
        if (!rosettaArity.TryGetValue(c.Operation, out int n)) return false;
        if (c.Src == Source.Intel && c.Operands.Count > n)
        {
            c.Operands.RemoveRange(n, c.Operands.Count - n);
        }
        return c.Operands.Count == n;
    }

    // MARK: - corpus token scans (before any vector filter or skip list)

    private static string intelRoundingToToken(int r)
    {
        return r switch
        {
            0 => "TIES_TO_EVEN",
            1 => "TOWARD_NEGATIVE",
            2 => "TOWARD_POSITIVE",
            3 => "TOWARD_ZERO",
            4 => "TIES_TO_AWAY",
            _ => throw new Exception($"unknown intel rounding: {r}")
        };
    }

    private static string intelFlagsToExceptionLetters(int flags)
    {
        var sb = new StringBuilder();
        if ((flags & 0x20) != 0) sb.Append('x');
        if ((flags & 0x10) != 0) sb.Append('u');
        if ((flags & 0x08) != 0) sb.Append('o');
        if ((flags & 0x04) != 0) sb.Append('z');
        if ((flags & 0x01) != 0) sb.Append('i');
        return sb.ToString();
    }

    // A bare 1–2 hex-digit token (the exception-flag column), optionally 0x-prefixed.
    private static bool isIntelFlagRegister(string tok)
    {
        string t = tok.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? tok.Substring(2) : tok;
        if (t.Length < 1 || t.Length > 2) return false;
        foreach (char ch in t)
        {
            if (!Uri.IsHexDigit(ch)) return false;
        }
        return true;
    }

    // One readtest.in line, or null for comments, blanks and operations not in
    // intelInclude (excluded or undecided — the coverage fact catches undecided ones).
    // The operand count comes from the line shape, never a per-op table (R-7):
    //   <func> <rnd-int> <op1> [<op2>] [<op3>] <result> <flags-hex> [tail-attrs]
    // The flag register is the rightmost bare 1–2 hex-digit token, so the trailing
    // attributes (ulp=, longintsize=, str_prefix=|…|) need no parsing.
    internal static RosettaCase? parseIntelLine(string line)
    {
        string body = line;
        int dd = body.IndexOf("--", StringComparison.Ordinal);
        if (dd >= 0) body = body.Substring(0, dd);
        string[] tokens = body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        string? mappedOp = sharedOpFor("intel", tokens[0]);
        if (mappedOp == null) return null;
        int fi = -1;
        for (int j = tokens.Length - 1; j >= 0; j--)
        {
            if (isIntelFlagRegister(tokens[j]))
            {
                fi = j;
                break;
            }
        }
        if (fi < 4) return null;
        string rounding = intelRoundingToToken(int.Parse(tokens[1]));
        string flagHexStr = tokens[fi].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? tokens[fi].Substring(2) : tokens[fi];
        int flags = Convert.ToInt32(flagHexStr, 16);
        var c = new RosettaCase
        {
            Src = Source.Intel,
            Text = line,
            Token = tokens[0],
            Operation = mappedOp,
            Result = tokens[fi - 1],
            Rounding = rounding,
            ExpectedFlags = intelFlagsToExceptionLetters(flags),
        };
        for (int i = 2; i < fi - 1; i++)
        {
            c.Operands.Add(tokens[i]);
        }
        return c;
    }

}

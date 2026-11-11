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
// of RosettaTests so the net10 core dispatch (RosettaTests.cs) calls these unchanged;
// ALSO linked into Decimal128.Net11.Rosetta, which drives the same cases against
// System.Numerics.Decimal128. Nothing here touches the core dispatch or flags.
public partial class RosettaTests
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
        // thisFile = <repo>/tests/Decimal128.Tests/RosettaTests.cs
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
                var (u, ok) = SerdeHexParse.dpd128ParseDecTestHex(s);
                if (ok)
                {
                    return DpdSerde.d128_from_dpd128(u);
                }
            }
            else if (s[0] == '[')
            {
                var (u, ok) = SerdeHexParse.bid128ParseIntelHex(s);
                if (ok)
                {
                    return BidSerde.d128_from_bid128(u);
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
    private static RosettaCase parseNativeLine(string line, string where)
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

    private static RosettaCase parseDectestLine(string line, string rounding)
    {
        line = line.Trim();
        int dd = line.IndexOf("--", StringComparison.Ordinal);
        if (dd >= 0) line = line.Substring(0, dd).Trim();
        if (line == "") return null!;
        int arrow = line.IndexOf("->");
        if (arrow < 0) return null!;
        var left = dectestTokens(line.Substring(0, arrow));
        var right = dectestTokens(line.Substring(arrow + 2));
        if (left.Count < 3 || right.Count < 1) return null!;
        // Every operation maps through dectestInclude (Rosetta.md §9); an excluded or
        // undecided token is dropped here and caught by the coverage fact.
        if (!dectestInclude.TryGetValue(left[1].ToLowerInvariant(), out string? op)) return null!;
        var c = new RosettaCase
        {
            Src = Source.Dectest,
            Text = line,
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

    private static (string, bool) parseDectestRounding(string line)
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

    private const string roundingUnsupported = "UNSUPPORTED_ROUNDING";

    internal static List<RosettaCase> loadDectestFile(string path)
    {
        var list = new List<RosettaCase>();
        string rounding = "TIES_TO_EVEN";
        int precision = 34; // default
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
            if (c != null)
            {
                if (precision == 34)
                {
                    list.Add(c);
                }
            }
        }
        return list;
    }

    internal static RosettaCase? parseFptestLine(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith("--")) return null;
        string[] tokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        string t0 = tokens[0];
        if (!t0.StartsWith("d128")) return null;
        string op = t0.Substring(4);
        string roundStr = tokens[1];
        string rounding = roundStr switch
        {
            "=0" => "TIES_TO_EVEN",
            "=^" => "TIES_TO_AWAY",
            ">" => "TOWARD_POSITIVE",
            "<" => "TOWARD_NEGATIVE",
            "0" => "TOWARD_ZERO",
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

        // Every operator maps through fptestInclude; anything else is dropped here and
        // caught by the coverage fact.
        if (!fptestInclude.TryGetValue(op, out string? mappedOp)) return null;

        return new RosettaCase
        {
            Src = Source.Fptest,
            Text = line,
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
    // RosettaTests.cs fail otherwise. Keys and reasons are Swift's verbatim
    // (RosettaIntelMaps / RosettaDectestMaps / RosettaFptestMaps); include values are
    // this harness's dispatch tokens. Native is exempt (its tokens are dispatch names).

    // The full corpus file lists (Swift's), shared by every runner and the coverage
    // facts (R-6) instead of directory globs.
    internal static readonly string[] DectestFiles =
    {
        "_754_2019.dectest", "decQuad.decTest", "dqAbs.decTest", "dqAdd.decTest",
        "dqBase.decTest", "dqCanonical.decTest", "dqClass.decTest", "dqCompare.decTest",
        "dqCompareSig.decTest", "dqCompareTotal.decTest", "dqCompareTotalMag.decTest", "dqCopy.decTest",
        "dqCopyAbs.decTest", "dqCopyNegate.decTest", "dqCopySign.decTest", "dqDivide.decTest",
        "dqDivideInt.decTest", "dqEncode.decTest", "dqFMA.decTest", "dqLogB.decTest",
        "dqMax.decTest", "dqMaxMag.decTest", "dqMin.decTest", "dqMinMag.decTest",
        "dqMinus.decTest", "dqMultiply.decTest", "dqNextMinus.decTest", "dqNextPlus.decTest",
        "dqPlus.decTest", "dqQuantize.decTest", "dqReduce.decTest", "dqRemainder.decTest",
        "dqRemainderNear.decTest", "dqSameQuantum.decTest", "dqScaleB.decTest", "dqShift.decTest",
        "dqSubtract.decTest", "dqToIntegral.decTest", "exp.decTest", "ln.decTest",
        "log10.decTest",
    };

    internal static readonly string[] FptestFiles =
    {
        "Decimal-Basic-Types-Inputs.fptest",
        "Decimal-Basic-Types-Intermediate.fptest",
        "Decimal-Clamping.fptest",
        "Decimal-Mul-Trailing-Zeros.fptest",
        "Decimal-Overflow-correctedByMTH.fptest",
        "Decimal-Rounding.fptest",
        "Decimal-Trailing-And-Leading-Zeros-Input.fptest",
        "Decimal-Trailing-And-Leading-Zeros-Result.fptest",
        "Decimal-Underflow.fptest",
    };

    // Coarse width pre-filter: only decimal128 (bid128_) Intel tokens reach the partition.
    internal static bool intelInScope(string op) => op.StartsWith("bid128_", StringComparison.Ordinal);

    // intelInclude: bid128_ operator -> dispatch token. The C99-named entries (copy,
    // negate, from_*, ldexp, scalbln, logb, llquantexp, nearbyint, llrint, lrint,
    // llround, lround) map to the IEEE 754 operation the core implements
    // (RosettaCoveragePartitionWorkOrder.md Phase 1).
    internal static readonly Dictionary<string, string> intelInclude = new()
    {
        ["bid128_abs"] = "d128_abs",
        ["bid128_add"] = "add",
        ["bid128_class"] = "class",
        ["bid128_copy"] = "d128_copy",
        ["bid128_copySign"] = "copysign",
        ["bid128_div"] = "divide",
        ["bid128_exp"] = "d128_exp_ctx",
        ["bid128_exp10"] = "d128_exp10_ctx",
        ["bid128_expm1"] = "d128_expm1_ctx",
        ["bid128_fma"] = "fma",
        ["bid128_from_int32"] = "from_int64",
        ["bid128_from_int64"] = "from_int64",
        ["bid128_from_string"] = "parse_ctx",
        ["bid128_from_uint32"] = "from_uint64",
        ["bid128_from_uint64"] = "from_uint64",
        ["bid128_isFinite"] = "d128_isFinite",
        ["bid128_isInf"] = "d128_isInf",
        ["bid128_isNaN"] = "d128_isNaN",
        ["bid128_isNormal"] = "d128_isNormal",
        ["bid128_isSignaling"] = "d128_isSignaling",
        ["bid128_isSigned"] = "d128_isSigned",
        ["bid128_isSubnormal"] = "d128_isSubnormal",
        ["bid128_isZero"] = "d128_isZero",
        ["bid128_ldexp"] = "scaleb",
        ["bid128_llquantexp"] = "d128_quantexp",
        ["bid128_llrint"] = "to_int64_xmode",
        ["bid128_llround"] = "d128_to_int64_rninta",
        ["bid128_log"] = "d128_ln_ctx",
        ["bid128_log10"] = "d128_log10_ctx",
        ["bid128_log1p"] = "d128_lnp1_ctx",
        ["bid128_logb"] = "logb",
        ["bid128_lrint"] = "to_int64_xmode",
        ["bid128_lround"] = "d128_to_int64_rninta",
        ["bid128_maxnum"] = "max",
        ["bid128_maxnum_mag"] = "maxmag",
        ["bid128_minnum"] = "min",
        ["bid128_minnum_mag"] = "minmag",
        ["bid128_mul"] = "multiply",
        ["bid128_nearbyint"] = "round_integral_mode",
        ["bid128_negate"] = "d128_negate",
        ["bid128_nextdown"] = "nextminus",
        ["bid128_nextup"] = "nextplus",
        ["bid128_quantexp"] = "d128_quantexp",
        ["bid128_quantize"] = "quantize",
        ["bid128_quiet_equal"] = "d128_isEqual_ctx",
        ["bid128_quiet_greater"] = "d128_isGreater_ctx",
        ["bid128_quiet_greater_equal"] = "d128_isGreaterEqual_ctx",
        ["bid128_quiet_greater_unordered"] = "d128_isGreaterUnordered_ctx",
        ["bid128_quiet_less"] = "d128_isLess_ctx",
        ["bid128_quiet_less_equal"] = "d128_isLessEqual_ctx",
        ["bid128_quiet_less_unordered"] = "d128_isLessUnordered_ctx",
        ["bid128_quiet_not_equal"] = "d128_isNotEqual_ctx",
        ["bid128_quiet_not_greater"] = "d128_isNotGreater_ctx",
        ["bid128_quiet_not_less"] = "d128_isNotLess_ctx",
        ["bid128_quiet_ordered"] = "d128_isOrdered_ctx",
        ["bid128_quiet_unordered"] = "d128_isUnordered_ctx",
        ["bid128_rem"] = "remaindernear",
        ["bid128_round_integral_exact"] = "tointegralx",
        ["bid128_round_integral_nearest_away"] = "d128_round_integral_nearest_away",
        ["bid128_round_integral_nearest_even"] = "d128_round_integral_nearest_even",
        ["bid128_round_integral_negative"] = "d128_round_integral_negative",
        ["bid128_round_integral_positive"] = "d128_round_integral_positive",
        ["bid128_round_integral_zero"] = "d128_round_integral_zero",
        ["bid128_sameQuantum"] = "samequantum",
        ["bid128_scalbln"] = "scaleb",
        ["bid128_scalbn"] = "scaleb",
        ["bid128_signaling_greater"] = "d128_isGreaterSignaling_ctx",
        ["bid128_signaling_greater_equal"] = "d128_isGreaterEqualSignaling_ctx",
        ["bid128_signaling_greater_unordered"] = "d128_isGreaterUnorderedSignaling_ctx",
        ["bid128_signaling_less"] = "d128_isLessSignaling_ctx",
        ["bid128_signaling_less_equal"] = "d128_isLessEqualSignaling_ctx",
        ["bid128_signaling_less_unordered"] = "d128_isLessUnorderedSignaling_ctx",
        ["bid128_signaling_not_greater"] = "d128_isNotGreaterSignaling_ctx",
        ["bid128_signaling_not_less"] = "d128_isNotLessSignaling_ctx",
        ["bid128_sqrt"] = "squareroot",
        ["bid128_sub"] = "subtract",
        ["bid128_to_int64_ceil"] = "d128_to_int64_ceil",
        ["bid128_to_int64_floor"] = "d128_to_int64_floor",
        ["bid128_to_int64_int"] = "d128_to_int64_int",
        ["bid128_to_int64_rnint"] = "d128_to_int64_rnint",
        ["bid128_to_int64_rninta"] = "d128_to_int64_rninta",
        ["bid128_to_int64_xceil"] = "d128_to_int64_xceil",
        ["bid128_to_int64_xfloor"] = "d128_to_int64_xfloor",
        ["bid128_to_int64_xint"] = "d128_to_int64_xint",
        ["bid128_to_int64_xrnint"] = "d128_to_int64_xrnint",
        ["bid128_to_int64_xrninta"] = "d128_to_int64_xrninta",
        ["bid128_to_uint64_ceil"] = "d128_to_uint64_ceil",
        ["bid128_to_uint64_floor"] = "d128_to_uint64_floor",
        ["bid128_to_uint64_int"] = "d128_to_uint64_int",
        ["bid128_to_uint64_rnint"] = "d128_to_uint64_rnint",
        ["bid128_to_uint64_rninta"] = "d128_to_uint64_rninta",
        ["bid128_to_uint64_xceil"] = "d128_to_uint64_xceil",
        ["bid128_to_uint64_xfloor"] = "d128_to_uint64_xfloor",
        ["bid128_to_uint64_xint"] = "d128_to_uint64_xint",
        ["bid128_to_uint64_xrnint"] = "d128_to_uint64_xrnint",
        ["bid128_to_uint64_xrninta"] = "d128_to_uint64_xrninta",
        ["bid128_totalOrder"] = "d128_totalOrder",
        ["bid128_totalOrderMag"] = "d128_totalOrderMag",
    };

    // intelExclude: bid128_ operator -> reason it is not run.
    internal static readonly Dictionary<string, string> intelExclude = new()
    {
        ["bid128_acos"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_acosh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_asin"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_asinh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_atan"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_atan2"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_atanh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_cbrt"] = "not an IEEE 754-2019 operation (rootn covers cube roots)",
        ["bid128_cos"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_cosh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_erf"] = "not an IEEE 754-2019 operation",
        ["bid128_erfc"] = "not an IEEE 754-2019 operation",
        ["bid128_exp2"] = "IEEE 754-2019 §9.2 recommended operation, not implemented",
        ["bid128_fdim"] = "C99 <math.h> helper with no IEEE 754 counterpart in the core",
        ["bid128_fmod"] = "C fmod is exact for any quotient; d128_remainderTrunc (GDAS remainder) raises division-impossible when the quotient exceeds 34 digits (10 of 90 vectors differ)",
        ["bid128_frexp"] = "C99 <math.h> helper with no IEEE 754 counterpart in the core (two results)",
        ["bid128_hypot"] = "IEEE 754-2019 §9.2 recommended operation, not implemented",
        ["bid128_ilogb"] = "integer-result logB — not implemented; bid128_logb covers the value",
        ["bid128_inf"] = "special-value constructor — out of scope (library builds these directly)",
        ["bid128_isCanonical"] = "isCanonical over a UBD value is always true (754-conformant: UBD admits only canonical representations). Intel tests BID-encoding canonicality, which is normalized away at decode per 754-2019 — not a property of a decoded value, so not expressible through d128_isCanonical (which is correctly a `{ true }` stub).",
        ["bid128_lgamma"] = "not an IEEE 754-2019 operation",
        ["bid128_log2"] = "IEEE 754-2019 §9.2 recommended operation, not implemented (log2p1 is)",
        ["bid128_modf"] = "C99 <math.h> helper with no IEEE 754 counterpart in the core (two results)",
        ["bid128_nan"] = "special-value constructor — out of scope (library builds these directly)",
        ["bid128_nextafter"] = "nextafter/nexttoward — declined (not in IEEE 754-2019; see decision log)",
        ["bid128_nexttoward"] = "nextafter/nexttoward — declined (not in IEEE 754-2019; see decision log)",
        ["bid128_pow"] = "not yet passing (134/168 in Phase 0): inexact-result cohort (punchlist: pow drops a trailing zero), x < 0 with a huge integer y (punchlist), and Intel conventions; include when fixed",
        ["bid128_quantum"] = "754 quantum as a decimal (1E q) — not implemented; quantexp covers the exponent",
        ["bid128_radix"] = "radix() constant accessor — trivially 10; not a test-worthy operation",
        ["bid128_sin"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_sinh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_tan"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_tanh"] = "trig/inverse-trig — not required by IEEE 754-2019 decimal",
        ["bid128_tgamma"] = "not an IEEE 754-2019 operation",
        ["bid128_to_bid32"] = "narrowing to other decimal width — out of scope (this library is decimal128 only)",
        ["bid128_to_bid64"] = "narrowing to other decimal width — out of scope (this library is decimal128 only)",
        ["bid128_to_binary128"] = "decimal→binary interchange conversion — out of scope",
        ["bid128_to_binary32"] = "decimal→binary interchange conversion — out of scope",
        ["bid128_to_binary64"] = "decimal→binary interchange conversion — out of scope",
        ["bid128_to_binary80"] = "decimal→binary interchange conversion — out of scope",
        ["bid128_to_int16_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int16_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int32_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_int8_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_string"] = "Intel's own text format (+cccE±q, +Inf, +NaN); our raw format differs only in sign and special-value spelling",
        ["bid128_to_uint16_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint16_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint32_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_ceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_floor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_int"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_rnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_rninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_xceil"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_xfloor"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_xint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_xrnint"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
        ["bid128_to_uint8_xrninta"] = "8/16/32-bit integer conversion — out of scope (int64 and uint64 are in scope)",
    };

    // dectestInclude: dectest operation (lower-cased) -> dispatch token. canonical
    // (dqCanonical decodes non-canonical DPD encodings) runs as copy; class compares
    // d128_ieeeClass by its dectest name.
    internal static readonly Dictionary<string, string> dectestInclude = new()
    {
        ["abs"] = "abs",
        ["add"] = "add",
        ["apply"] = "apply",
        ["canonical"] = "canonical",
        ["class"] = "class",
        ["compare"] = "compare",
        ["comparesig"] = "comparesig",
        ["comparetotal"] = "comparetotal",
        ["comparetotmag"] = "comparetotmag",
        ["copy"] = "copy",
        ["copyabs"] = "copyabs",
        ["copynegate"] = "copynegate",
        ["copysign"] = "copysign",
        ["divide"] = "divide",
        ["divideint"] = "divideint",
        ["exp"] = "d128_exp_ctx",
        ["fma"] = "fma",
        ["ln"] = "d128_ln_ctx",
        ["log10"] = "d128_log10_ctx",
        ["logb"] = "logb",
        ["max"] = "max",
        ["maxmag"] = "maxmag",
        ["min"] = "min",
        ["minmag"] = "minmag",
        ["minus"] = "minus",
        ["multiply"] = "multiply",
        ["nextminus"] = "nextminus",
        ["nextplus"] = "nextplus",
        ["quantize"] = "quantize",
        ["reduce"] = "reduce",
        ["remainder"] = "remainder",
        ["remaindernear"] = "remaindernear",
        ["samequantum"] = "samequantum",
        ["scaleb"] = "scaleb",
        ["subtract"] = "subtract",
        ["toeng"] = "toeng",
        ["tointegralx"] = "tointegralx",
        ["tosci"] = "tosci",
    };

    // dectestExclude: dectest operation -> reason.
    internal static readonly Dictionary<string, string> dectestExclude = new()
    {
        ["plus"] = "plus (unary 0+x) — not an IEEE 754-2019 operation (Cowlishaw GDAS only); see dq-coverage decision log",
        ["shift"] = "shift (coefficient digit shift) — not an IEEE 754-2019 operation (Cowlishaw GDAS only); see dq-coverage decision log",
    };

    // fptestInclude: fptest operator symbol -> dispatch token.
    internal static readonly Dictionary<string, string> fptestInclude = new()
    {
        ["+"] = "add",
        ["-"] = "subtract",
        ["*"] = "multiply",
        ["/"] = "divide",
    };

    // fptestExclude is empty: every operator fptest carries is in scope.
    internal static readonly Dictionary<string, string> fptestExclude = new();

    // rosettaArity: the operand count every case of a dispatch token must carry (R-7).
    // A token missing here has no dispatch arm. An explicit table so it ports verbatim.
    internal static readonly Dictionary<string, int> rosettaArity = new()
    {
        ["d128_toString"] = 1,
        ["d128_toExpString"] = 1,
        ["d128_toEngString"] = 1,
        ["d128_toRawString"] = 1,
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
        ["d128_ln_ctx"] = 1,
        ["d128_log10_ctx"] = 1,
        ["d128_lnp1_ctx"] = 1,
        ["d128_log2p1_ctx"] = 1,
        ["d128_log10p1_ctx"] = 1,
        ["d128_expm1_ctx"] = 1,
        ["d128_exp10m1_ctx"] = 1,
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
        ["round_integral_mode"] = 1,
        ["to_int64_xmode"] = 1,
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
        ["d128_remainder_ctx"] = 2,
        ["remainder"] = 2,
        ["d128_remainderNear_ctx"] = 2,
        ["remaindernear"] = 2,
        ["d128_quantize_ctxnull"] = 2,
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
        ["comparetotal"] = 2,
        ["comparetotmag"] = 2,
        ["d128_copySign"] = 2,
        ["copysign"] = 2,
        ["d128_pow_ctx"] = 2,
        ["d128_pown_ctx"] = 2,
        ["d128_rootn_ctx"] = 2,
        ["d128_compound_ctx"] = 2,
        ["d128_fma_ctx"] = 3,
        ["fma"] = 3,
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

    internal static SortedSet<string> intelCorpusTokens()
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var raw in File.ReadLines(Path.Combine(ResourcesPath, "intel", "readtest.in")))
        {
            string line = raw;
            int dd = line.IndexOf("--", StringComparison.Ordinal);
            if (dd >= 0) line = line.Substring(0, dd);
            string[] f = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length > 0 && intelInScope(f[0])) set.Add(f[0]);
        }
        return set;
    }

    internal static SortedSet<string> dectestCorpusTokens()
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in DectestFiles)
        {
            foreach (var raw in File.ReadLines(Path.Combine(ResourcesPath, "dectest", name)))
            {
                string line = raw;
                int dd = line.IndexOf("--", StringComparison.Ordinal);
                if (dd >= 0) line = line.Substring(0, dd);
                if (!line.Contains("->")) continue;
                string[] f = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length > 1) set.Add(f[1].ToLowerInvariant());
            }
        }
        return set;
    }

    internal static SortedSet<string> fptestCorpusTokens()
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in FptestFiles)
        {
            foreach (var line in File.ReadLines(Path.Combine(ResourcesPath, "fptest", name)))
            {
                string[] f = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length > 0 && f[0].StartsWith("d128", StringComparison.Ordinal)) set.Add(f[0].Substring(4));
            }
        }
        return set;
    }

    // partitionErrors is the §9 check: no key in both maps, no corpus token in neither,
    // no map key the corpus no longer contains, no exclusion without a reason, and a
    // non-empty corpus.
    internal static List<string> partitionErrors(string source, SortedSet<string> corpus,
        Dictionary<string, string> include, Dictionary<string, string> exclude)
    {
        var errs = new List<string>();
        if (corpus.Count == 0) errs.Add(source + ": no operators found in the corpus — path or parser broken?");
        var both = include.Keys.Where(exclude.ContainsKey).OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (both.Count != 0) errs.Add(source + ": contradictory decision for: " + string.Join(", ", both));
        var undecided = corpus.Where(k => !include.ContainsKey(k) && !exclude.ContainsKey(k)).ToList();
        if (undecided.Count != 0) errs.Add(source + ": undecided operator(s) — add to include or exclude:\n  " + string.Join("\n  ", undecided));
        var stale = include.Keys.Concat(exclude.Keys).Where(k => !corpus.Contains(k)).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (stale.Count != 0) errs.Add(source + ": map key(s) not present in the corpus — prune:\n  " + string.Join("\n  ", stale));
        var noReason = exclude.Where(kv => string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        if (noReason.Count != 0) errs.Add(source + ": exclusion(s) with no reason: " + string.Join(", ", noReason));
        return errs;
    }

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
        if (tokens.Length == 0 || !intelInScope(tokens[0])) return null;
        if (!intelInclude.TryGetValue(tokens[0], out string? mappedOp)) return null;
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

    private static readonly HashSet<string> dectestSkips = new()
    {
        "dqabs523 abs  sNaN    ->  NaN   Invalid_operation",
        "dqabs525 abs  sNaN33  ->  NaN33 Invalid_operation",
        "dqabs526 abs  -NaN22  -> -NaN22",
        "dqabs527 abs -sNaN33  -> -NaN33 Invalid_operation",
        "dqabs900 abs  # -> NaN Invalid_operation",
        "dqbas561 toSci \"qNaN\"            -> NaN Conversion_syntax",
        "dqbas725 toSci 'NaN1234567890123456781234567890123456' -> NaN Conversion_syntax",
        "dqbas745 toSci 'sNaN1234567890123456787234561234567890' -> NaN Conversion_syntax",
        "dqmax161 max  sNaN -Inf   ->  NaN  Invalid_operation",
        "dqmax162 max  sNaN -1000  ->  NaN  Invalid_operation",
        "dqmax163 max  sNaN -1     ->  NaN  Invalid_operation",
        "dqmax164 max  sNaN -0     ->  NaN  Invalid_operation",
        "dqmax165 max  sNaN  0     ->  NaN  Invalid_operation",
        "dqmax166 max  sNaN  1     ->  NaN  Invalid_operation",
        "dqmax167 max  sNaN  1000  ->  NaN  Invalid_operation",
        "dqmax171 max -Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmax172 max -1000 sNaN   ->  NaN  Invalid_operation",
        "dqmax173 max -1    sNaN   ->  NaN  Invalid_operation",
        "dqmax174 max -0    sNaN   ->  NaN  Invalid_operation",
        "dqmax175 max  0    sNaN   ->  NaN  Invalid_operation",
        "dqmax176 max  1    sNaN   ->  NaN  Invalid_operation",
        "dqmax177 max  1000 sNaN   ->  NaN  Invalid_operation",
        "dqmax178 max  Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmax191 max  sNaN99 -Inf    ->  NaN99 Invalid_operation",
        "dqmax192 max  sNaN98 -1      ->  NaN98 Invalid_operation",
        "dqmax196 max -Inf    sNaN92  ->  NaN92 Invalid_operation",
        "dqmax197 max  0      sNaN91  ->  NaN91 Invalid_operation",
        "dqmax198 max  Inf   -sNaN90  -> -NaN90 Invalid_operation",
        "dqmin161 min  sNaN -Inf   ->  NaN  Invalid_operation",
        "dqmin162 min  sNaN -1000  ->  NaN  Invalid_operation",
        "dqmin163 min  sNaN -1     ->  NaN  Invalid_operation",
        "dqmin164 min  sNaN -0     ->  NaN  Invalid_operation",
        "dqmin165 min -sNaN  0     -> -NaN  Invalid_operation",
        "dqmin166 min -sNaN  1     -> -NaN  Invalid_operation",
        "dqmin167 min  sNaN  1000  ->  NaN  Invalid_operation",
        "dqmin171 min -Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmin172 min -1000 sNaN   ->  NaN  Invalid_operation",
        "dqmin173 min -1    sNaN   ->  NaN  Invalid_operation",
        "dqmin174 min -0    sNaN   ->  NaN  Invalid_operation",
        "dqmin175 min  0    sNaN   ->  NaN  Invalid_operation",
        "dqmin176 min  1    sNaN   ->  NaN  Invalid_operation",
        "dqmin177 min  1000 sNaN   ->  NaN  Invalid_operation",
        "dqmin178 min  Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmin191 min  sNaN99 -Inf    ->  NaN99 Invalid_operation",
        "dqmin192 min  sNaN98 -11     ->  NaN98 Invalid_operation",
        "dqmin196 min -Inf    sNaN92  ->  NaN92 Invalid_operation",
        "dqmin197 min  088    sNaN91  ->  NaN91 Invalid_operation",
        "dqmin198 min  Inf   -sNaN90  -> -NaN90 Invalid_operation",
        "dqmng161 minmag  sNaN -Inf   ->  NaN  Invalid_operation",
        "dqmng162 minmag  sNaN -1000  ->  NaN  Invalid_operation",
        "dqmng163 minmag  sNaN -1     ->  NaN  Invalid_operation",
        "dqmng164 minmag  sNaN -0     ->  NaN  Invalid_operation",
        "dqmng165 minmag -sNaN  0     -> -NaN  Invalid_operation",
        "dqmng166 minmag -sNaN  1     -> -NaN  Invalid_operation",
        "dqmng167 minmag  sNaN  1000  ->  NaN  Invalid_operation",
        "dqmng171 minmag -Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmng172 minmag -1000 sNaN   ->  NaN  Invalid_operation",
        "dqmng173 minmag -1    sNaN   ->  NaN  Invalid_operation",
        "dqmng174 minmag -0    sNaN   ->  NaN  Invalid_operation",
        "dqmng175 minmag  0    sNaN   ->  NaN  Invalid_operation",
        "dqmng176 minmag  1    sNaN   ->  NaN  Invalid_operation",
        "dqmng177 minmag  1000 sNaN   ->  NaN  Invalid_operation",
        "dqmng178 minmag  Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmng191 minmag  sNaN99 -Inf    ->  NaN99 Invalid_operation",
        "dqmng192 minmag  sNaN98 -11     ->  NaN98 Invalid_operation",
        "dqmng196 minmag -Inf    sNaN92  ->  NaN92 Invalid_operation",
        "dqmng197 minmag  088    sNaN91  ->  NaN91 Invalid_operation",
        "dqmng198 minmag  Inf   -sNaN90  -> -NaN90 Invalid_operation",
        "dqmns021 minus         NaN  -> NaN",
        "dqmns022 minus        -NaN  -> -NaN",
        "dqmns023 minus        sNaN  -> NaN  Invalid_operation",
        "dqmns024 minus       -sNaN  -> -NaN Invalid_operation",
        "dqmns031 minus       NaN13  -> NaN13",
        "dqmns032 minus      -NaN13  -> -NaN13",
        "dqmns033 minus      sNaN13  -> NaN13   Invalid_operation",
        "dqmns034 minus     -sNaN13  -> -NaN13  Invalid_operation",
        "dqmns035 minus       NaN70  -> NaN70",
        "dqmns036 minus      -NaN70  -> -NaN70",
        "dqmns037 minus      sNaN101 -> NaN101  Invalid_operation",
        "dqmns038 minus     -sNaN101 -> -NaN101 Invalid_operation",
        "dqmns111 minus          0   -> 0",
        "dqmns113 minus       0E+4   -> 0E+4",
        "dqmns115 minus     0.0000   -> 0.0000",
        "dqmns117 minus      0E-141  -> 0E-141",
        "dqmxg161 maxmag  sNaN -Inf   ->  NaN  Invalid_operation",
        "dqmxg162 maxmag  sNaN -1000  ->  NaN  Invalid_operation",
        "dqmxg163 maxmag  sNaN -1     ->  NaN  Invalid_operation",
        "dqmxg164 maxmag  sNaN -0     ->  NaN  Invalid_operation",
        "dqmxg165 maxmag  sNaN  0     ->  NaN  Invalid_operation",
        "dqmxg166 maxmag  sNaN  1     ->  NaN  Invalid_operation",
        "dqmxg167 maxmag  sNaN  1000  ->  NaN  Invalid_operation",
        "dqmxg171 maxmag -Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmxg172 maxmag -1000 sNaN   ->  NaN  Invalid_operation",
        "dqmxg173 maxmag -1    sNaN   ->  NaN  Invalid_operation",
        "dqmxg174 maxmag -0    sNaN   ->  NaN  Invalid_operation",
        "dqmxg175 maxmag  0    sNaN   ->  NaN  Invalid_operation",
        "dqmxg176 maxmag  1    sNaN   ->  NaN  Invalid_operation",
        "dqmxg177 maxmag  1000 sNaN   ->  NaN  Invalid_operation",
        "dqmxg178 maxmag  Inf  sNaN   ->  NaN  Invalid_operation",
        "dqmxg191 maxmag  sNaN99 -Inf    ->  NaN99 Invalid_operation",
        "dqmxg192 maxmag  sNaN98 -1      ->  NaN98 Invalid_operation",
        "dqmxg196 maxmag -Inf    sNaN92  ->  NaN92 Invalid_operation",
        "dqmxg197 maxmag  0      sNaN91  ->  NaN91 Invalid_operation",
        "dqmxg198 maxmag  Inf   -sNaN90  -> -NaN90 Invalid_operation",
        "dqrem1051 remainder  1e+277  1e-311 ->  NaN Division_impossible",
        "dqrem1052 remainder  1e+277 -1e-311 ->  NaN Division_impossible",
        "dqrem1053 remainder -1e+277  1e-311 ->  NaN Division_impossible",
        "dqrem1054 remainder -1e+277 -1e-311 ->  NaN Division_impossible",
        "dqrem421 remainder   1E+6144        1  ->   NaN Division_impossible",
        "dqrem772  remainder  1234568888888887777777777890123456   0.1  ->  NaN Division_impossible",
        "dqrem773  remainder  1234568888888887777777777890123456   0.01 ->  NaN Division_impossible",
        "dqrmn1051 remaindernear  1e+277  1e-311 ->  NaN Division_impossible",
        "dqrmn1052 remaindernear  1e+277 -1e-311 ->  NaN Division_impossible",
        "dqrmn1053 remaindernear -1e+277 -1e-311 ->  NaN Division_impossible",
        "dqrmn1054 remaindernear -1e+277 -1e-311 ->  NaN Division_impossible",
        "dqrmn421 remaindernear   1E+6144        1  ->   NaN Division_impossible",
        "dqrmn772  remaindernear  1234500000000000000000067890123456   0.1  ->  NaN Division_impossible",
        "dqrmn773  remaindernear  1234500000000000000000067890123456   0.01 ->  NaN Division_impossible",
        "dqscb018 scaleb  10  Infinity -> NaN Invalid_operation",
        "dqscb019 scaleb  10 -Infinity -> NaN Invalid_operation",
        "dqscb025 scaleb    4    NaN    -> NaN",
        "dqscb026 scaleb -Inf   -NaN    -> -NaN",
        "dqscb027 scaleb    4   sNaN    -> NaN Invalid_operation",
        "dqscb028 scaleb  Inf  -sNaN    -> -NaN Invalid_operation",
        "dqscb031 scaleb  1.23    1.00 ->  NaN Invalid_operation",
        "dqscb032 scaleb  1.23    1.1  ->  NaN Invalid_operation",
        "dqscb033 scaleb  1.23    1.01 ->  NaN Invalid_operation",
        "dqscb034 scaleb  1.23    0.01 ->  NaN Invalid_operation",
        "dqscb035 scaleb  1.23    0.11 ->  NaN Invalid_operation",
        "dqscb036 scaleb  1.23    0.999999999 ->  NaN Invalid_operation",
        "dqscb039 scaleb  1.23   -1.1  ->  NaN Invalid_operation",
        "dqscb040 scaleb  1.23   -1.01 ->  NaN Invalid_operation",
        "dqscb041 scaleb  1.23   -0.01 ->  NaN Invalid_operation",
        "dqscb042 scaleb  1.23   -0.11 ->  NaN Invalid_operation",
        "dqscb043 scaleb  1.23   -0.999999999 ->  NaN Invalid_operation",
        "dqscb044 scaleb  1.23    0.1         ->  NaN Invalid_operation",
        "dqscb045 scaleb  1.23    1E+1        ->  NaN Invalid_operation",
        "dqscb046 scaleb  1.23    1.1234E+6   ->  NaN Invalid_operation",
        "dqscb047 scaleb  1.23    1.123E+4    ->  NaN Invalid_operation",
        "dqscb0614 scaleb  1.23   -1.00 ->  NaN Invalid_operation",
        "dqscb122 scaleb  1.23    12357       ->  NaN Invalid_operation",
        "dqscb123 scaleb  1.23    12358       ->  NaN Invalid_operation",
        "dqscb126 scaleb  1.23   -12357       ->  NaN Invalid_operation",
        "dqscb127 scaleb  1.23   -12358       ->  NaN Invalid_operation",
        "dqscb861 scaleb  NaN01   -Inf     ->  NaN1",
        "dqscb864 scaleb  NaN04    Inf     ->  NaN4",
        "dqscb865 scaleb  NaN05    NaN61   ->  NaN5",
        "dqscb866 scaleb -Inf     -NaN71   -> -NaN71",
        "dqscb867 scaleb -1000     NaN81   ->  NaN81",
        "dqscb868 scaleb  1000     NaN91   ->  NaN91",
        "dqscb869 scaleb  Inf      NaN101  ->  NaN101",
        "dqscb871 scaleb  sNaN011  -Inf    ->  NaN11  Invalid_operation",
        "dqscb874 scaleb  sNaN014   NaN171 ->  NaN14  Invalid_operation",
        "dqscb875 scaleb  sNaN015  sNaN181 ->  NaN15  Invalid_operation",
        "dqscb876 scaleb  NaN016   sNaN191 ->  NaN191 Invalid_operation",
        "dqscb877 scaleb -Inf      sNaN201 ->  NaN201 Invalid_operation",
        "dqscb878 scaleb -1000     sNaN211 ->  NaN211 Invalid_operation",
        "dqscb879 scaleb  1000    -sNaN221 -> -NaN221 Invalid_operation",
        "dqscb880 scaleb  Inf      sNaN231 ->  NaN231 Invalid_operation",
        "dqscb881 scaleb  NaN025   sNaN241 ->  NaN241 Invalid_operation",
        "logx1308 log10 1.0000000000000000000000000000000001 -> 4.342944819032518276511289189166051E-35 Inexact Rounded",
        "qscb876 scaleb  NaN016   sNaN191 ->  NaN191 Invalid_operation"
    };

    private static readonly HashSet<string> intelSkips = new()
    {
        "bid128_fma 0 [7f06536efdedf3ef,a00d0c0a84122060] [0008101000000000,8c6de2c3707e636c] [fd1f7eefdffff377,023b4c28d1de82a0] [fc000000000000000000000000000000] 01",
        "bid128_exp 0 [00000000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 0 [00000000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 0 [0000106F4216D9DBBD95C90355555555] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 0 [00420000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 0 [00420000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 1 [00000000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 1 [00000000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 1 [0000106F4216D9DBBD95C90355555555] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 1 [00420000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 1 [00420000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 2 [00000000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 2 [00000000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 2 [0000106F4216D9DBBD95C90355555555] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 2 [00420000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 2 [00420000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 3 [00000000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 3 [00000000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 3 [0000106F4216D9DBBD95C90355555556] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 3 [00420000000000000000000000000001] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp 3 [00420000000000000000000000000003] [2FFE314DC6448D9338C15B0A00000000] 00 ulp=0.0000000000e-01",
        "bid128_exp10 0 [b0058bf72fa4eea6e98489819368194d] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [b005db5e877e758bfe53dd5e06733086] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [b005b1d75299a5aa378acaa543a24b82] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [b0053af01b8a0125ac5437185b9f74bb] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [b0057e657e0fef7b8b7572acc164e1f3] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [b00552f25788a4e163d781ec08d2be04] [00000000000000000000000000000000] 20",
        "bid128_exp10 0 [3005da8d9306b37a08cd74840506b073] [78000000000000000000000000000000] 20",
        "bid128_exp10 0 [30059144adac675798f2764aabb361f2] [78000000000000000000000000000000] 20",
        "bid128_exp10 0 [3005967f3b6dc2b69607e01ce2a77a34] [78000000000000000000000000000000] 20",
        "bid128_maxnum 0 [dbf2000000000000,0000000000000000] [9e06000000000000,0000000000000000] [dbf20000000000000000000000000000] 00",
        "bid128_maxnum_mag 0 [0ad6000000000000,0000000000000000] [a3f2000000000000,0000000000000000] [a3f20000000000000000000000000000] 00",
        "bid128_minnum_mag 0 [4a29fdd3add4507a,b6884d65b20ee626] [ed47f4a2ed981eb5,fe78fff8fbfd7fed] [4a280000000000000000000000000000] 00",
        "bid128_rem 0 [26741c0590811072,ffffffff6ef7ffff] [0000000000000000,0300040220100840] [8000000000000000015515ab6c6033c0] 00",
        "bid128_rem 0 [397cdc9a254ff562,99bc2af7b316f57c] [268d807293a0dcac,afddbd631e831cbb] [a68c1d3c3991cbb19eee601c8bdcb12c] 00",
        "bid128_rem 0 [2000040000002200,f7fffffffd7fffff] [0100000000000000,0000000000000001] [01000000000000000000000000000000] 00",
        "bid128_rem 0 [4082000215010400,1f7dbeffb7fdff7d] [bfffbfff7ffa7fbf,240c30b8380ad037] [bffe0708356252ac4b444f585a0c6d93] 00",
        "bid128_rem 0 [97f3ca2bca3dcd34,321ba8822721f58f] [8000000000000000,bae106a1402505d6] [000000000000000025bf9a7041265ffe] 00",
        "bid128_rem 0 [9c5f9589d6c5fa51,caa6dcb43a12852e] [0080000000000000,0001000000000000] [80800000000000000000000000000000] 00",
        "bid128_rem 0 [a7f734b7f7e7a516,229ddcc454df042c] [0000000000000002,9fc80ebfc7fed6d1] [800000000000000118eb45cf8f8cc645] 00",
        "bid128_rem 1 [397cdc9a254ff562,99bc2af7b316f57c] [268d807293a0dcac,afddbd631e831cbb] [a68c1d3c3991cbb19eee601c8bdcb12c] 00",
        "bid128_rem 2 [397cdc9a254ff562,99bc2af7b316f57c] [268d807293a0dcac,afddbd631e831cbb] [a68c1d3c3991cbb19eee601c8bdcb12c] 00",
        "bid128_rem 3 [397cdc9a254ff562,99bc2af7b316f57c] [268d807293a0dcac,afddbd631e831cbb] [a68c1d3c3991cbb19eee601c8bdcb12c] 00",
        "bid128_rem 4 [397cdc9a254ff562,99bc2af7b316f57c] [268d807293a0dcac,afddbd631e831cbb] [a68c1d3c3991cbb19eee601c8bdcb12c] 00",
        // from_string: malformed strings. We return NaN and raise invalid; Intel
        // returns NaN with no flag (and reads the valid prefix of "1.1E-2E").
        "bid128_from_string 0 1.. [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 1.1P2 [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 1.1EE [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 1.1P-2 [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 1.1E-2E [303a000000000000000000000000000b] 00",
        "bid128_from_string 0 +INFi [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 +SNANi [7e000000000000000000000000000000] 00",
        "bid128_from_string 0 +INFINITYi [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 INFi [7c000000000000000000000000000000] 00",
        "bid128_from_string 0 SNANi [7e000000000000000000000000000000] 00",
        "bid128_from_string 0 INFINITYi [7c000000000000000000000000000000] 00"
    };

    // lrint/lround tagged `longintsize=32` test a 32-bit `long` result (like
    // to_int32_*, out of scope). On scalbln the same tag describes the exponent
    // argument, so those lines run.
    private static bool isOutOfScopeIntelLine(string t) =>
        (t.StartsWith("bid128_lrint ", StringComparison.Ordinal) || t.StartsWith("bid128_lround ", StringComparison.Ordinal))
        && t.Contains(" longintsize=32", StringComparison.Ordinal);

    internal static bool shouldSkip(RosettaCase c)
    {
        string trimmed = c.Text.Trim();
        if (c.Src == Source.Dectest)
        {
            return dectestSkips.Contains(trimmed);
        }
        if (c.Src == Source.Intel)
        {
            return isOutOfScopeIntelLine(trimmed) || intelSkips.Contains(trimmed);
        }
        return false;
    }
}

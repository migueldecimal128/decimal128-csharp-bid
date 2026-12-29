// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The D128 value type — raw BID128 (IEEE 754-2019 §3.5.2), stored as two int64
// dword limbs. Layout: bit 127 sign; bits 126..110 the 17-bit G combination
// field; bits 109..0 the 110-bit trailing significand T. Case A finite values
// (G0G1 != 11) carry the biased exponent E = qExp + 6176 in bits 126..113 and
// the coefficient in the low 113 bits. Operands are undecoded, arbitrary
// BID128 bit patterns (libbid posture, work order §2): BID ingress is the
// identity, non-canonical patterns are legal inputs treated per IEEE
// 754-2019 §3.5.2 (oversized coefficients — Case A ≥ 10^34 and every Case B —
// read as zero at their quantum; oversized NaN payloads read as 0), and the
// computational operators classify them at slow-path entry via
// d128_canonicalized after the fast-path gates exclude them. Computational
// results are always canonical; the §5.5.1 copy operations are bit-string
// passthrough.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.CalcBitLenDigitLen;
using static Decimal128.Internal.PrimitiveTables;
using static Decimal128.Internal.D128NonComputational;

namespace Decimal128.Internal;

internal readonly struct d128
{
    internal readonly long bidLo64;
    internal readonly long bidHi64;

    internal d128(long lo, long hi)
    {
        bidLo64 = lo;
        bidHi64 = hi;
    }

    // --- finite factories ---

    internal static d128 d128Pack(bool sign, int qExp, long coeffDw0, long coeffDw1)
    {
        verify("", qExp >= -6176 && qExp <= 6111);
        verify("", isLt_pow10_34_bool_128(coeffDw0, coeffDw1));
        long saeBits = (((sign) ? 1L : 0L) << 63) | ((long)(qExp + 6176) << 49);
        return new d128(coeffDw0, saeBits | coeffDw1);
    }

    internal static d128 d128FromQExpSignBit(long qExpAndSignBit, long coeffDw0, long coeffDw1)
    {
        verify("", ushr_64_64(qExpAndSignBit, 15) == 0);
        verify("", isLt_pow10_34_bool_128(coeffDw0, coeffDw1));
        return new d128(coeffDw0, (qExpAndSignBit << 49) | coeffDw1);
    }

    // --- field accessors ---

    internal static long d128_hi49(d128 x)
    {
        return x.bidHi64 & ((1L << 49) - 1L);
    }

    internal static int d128_signBit(d128 x)
    {
        return (int)ushr_64_64(x.bidHi64, 63);
    }

    internal static bool d128_signFlag(d128 x)
    {
        return d128_signBit(x) != 0;
    }

    internal static int d128_signMask(d128 x)
    {
        return (int)(x.bidHi64 >> 63);
    }

    // The encoded exponent (quantum) of a finite x.
    internal static int d128_qExp(d128 x)
    {
        // The naive Case A extract. Meaningful only for classified-finite canonical
        // operands -- Case B carries its E field two bits lower, and specials have no
        // exponent -- hence the verify.
        verify("", d128_isFinite(x));
        return (int)(ushr_64_64(x.bidHi64, 49) & 0x3FFF) - 6176;
    }

    internal static long d128_qExpAndSignBit(d128 x)
    {
        return ushr_64_64(x.bidHi64, 49);
    }

    // qExpFinite: the encoded quantum of ANY finite operand, canonical or not.
    // Case A (including oversized coefficients — their E field is where it
    // always is) reads the naive field; Case B carries its E field two bits
    // lower. This is the treat-as-zero quantum: a non-canonical finite pattern
    // is a zero AT THIS EXPONENT (IEEE 754-2019 §3.5.2).
    internal static int d128_qExpFinite(d128 x)
    {
        verify("", d128_isFinite(x));
        long sae = d128_qExpAndSignBit(x);
        if (d128_isSpecialTerm(sae) != 0)
        {
            return (int)(ushr_64_64(x.bidHi64, 47) & 0x3FFF) - 6176; // Case B
        }
        return (int)(sae & 0x3FFF) - 6176;
    }

    // Raw stored words. For the few call sites that deliberately exploit the full
    // stored word (the sae-carried-verbatim fast-path adds, the representation
    // hash, the identity BID serde); routing them through named accessors keeps
    // raw field access confined to this file.
    internal static long d128_rawLo64(d128 x)
    {
        return x.bidLo64;
    }

    internal static long d128_rawHi64(d128 x)
    {
        return x.bidHi64;
    }

    // coeffLo64: the coefficient's low 64 bits (Case A).
    internal static long d128_coeffLo64(d128 x)
    {
        return x.bidLo64;
    }

    // coeffHiBits: the coefficient's high 49 bits left-aligned (the 15-bit shift
    // discards sae). Zero ⟺ the coefficient fits in 64 bits (Case A).
    internal static long d128_coeffHiBits(d128 x)
    {
        return x.bidHi64 << 15;
    }

    // --- sae-domain helpers ---
    // sae = d128_qExpAndSignBit(x), the top 15 bits of the stored hi word. The
    // bit layout inside sae is representation-owned: BID is [signBit:1 | E:14]
    // (sign at bit 14, biased exponent E = qExp + 6176 in bits 13..0). Gate call
    // sites use only these helpers, never sae bit positions.

    // isSpecialTerm: nonzero ⟺ the naive E field has the 11-prefix (bits 13 and
    // 12 both set) — IEEE special values AND Case B patterns, exactly the set
    // the fast paths must exclude. Term (not bool) form so gates can fold it
    // branchlessly with `|`. Contract: must never consult the sae sign bit
    // (bit 14) — sign-masked gate equality (sub, compare) constrains only the
    // exponent bits.
    internal static long d128_isSpecialTerm(long sae)
    {
        return sae & (sae << 1) & 0x2000;
    }

    internal static bool d128_isSpecial(d128 x)
    {
        return (d128_isSpecialTerm(d128_qExpAndSignBit(x)) != 0);
    }

    // saeExpOnly: sae with the sign bit cleared — the sign-masked equality form
    // for gates that admit unlike signs (mask distributes over XOR, so
    // saeExpOnly(xSae ^ ySae) == 0 tests exponent-only equality).
    internal static long d128_saeExpOnly(long sae)
    {
        return sae & 0x3FFF;
    }

    // saeFlipSign: flip the sae sign bit when flip is true.
    internal static long d128_saeFlipSign(long sae, bool flip)
    {
        return sae ^ (((flip) ? 1L : 0L) << 14);
    }

    // qExpWindowOffset: the operand's qExp offset into the ratified fast-path
    // window qExp ∈ [-3072, 1023] ⟺ E ∈ [3104, 7199] (4096 = 2^12 wide; work
    // order §3.2). In-window ⟺ offset in [0, 4095]; everything else — including
    // every special and Case B pattern (naive E ≥ 12288) — sets high bits.
    // Gates OR-merge two operands' offsets and test with a single 12-bit shift:
    // ushr(xOff | yOff, 12) == 0 ⟺ both in-window (exact for a power-of-two
    // window). With both operands in-window the product exponent qx+qy spans
    // [-6144, 2046], always representable — the range check disappears. Reads
    // no sign bit. BID body: mask the biased E out of sae and rebase
    // (Ebase = -3072 + 6176 = 3104).
    internal static long d128_qExpWindowOffset(long sae)
    {
        return (sae & 0x3FFF) - 3104;
    }

    // The coefficient as a U128.
    internal static U128 d128_u128(d128 x)
    {
        verify("", d128_isFinite(x) && d128_isCanonical(x));
        return U128Arith.fromLoHi_128_64x64(x.bidLo64, d128_hi49(x));
    }

    // --- lengths and scientific exponent ---
    // Precondition throughout: canonical finite operand (naive coefficient
    // extraction; garbage for Case B and specials).

    internal static int d128_bitLen(d128 x)
    {
        verify("", d128_isFinite(x) && d128_isCanonical(x));
        return bitLen_int_128(x.bidLo64, d128_hi49(x));
    }

    internal static int d128_digitLen(d128 x)
    {
        verify("", d128_isFinite(x) && d128_isCanonical(x));
        return digitLen_int_128(x.bidLo64, d128_hi49(x));
    }

    internal static int d128_sciExp(d128 x)
    {
        int digitLen = d128_digitLen(x);
        return d128_qExp(x) + digitLen + (int)(-digitLen >> 63);
    }

    // --- predicates ---

    internal static bool d128_isSignMinus(d128 x)
    {
        return d128_signFlag(x);
    }

    // Whether `x` is infinite or NaN.
    internal static bool d128_isNotFinite(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 59) & 0xF) == 0xF;
    }

    internal static bool d128_isFinite(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 59) & 0xF) != 0xF;
    }

    // Whether `x` is zero: a finite value whose coefficient is zero.
    internal static bool d128_isZero(d128 x)
    {
        // IEEE 754-2019 Section 3.5.2 treat-as-zero semantics: a finite operand whose
        // coefficient is zero OR a non-canonical finite pattern (Case B, or Case A
        // coefficient >= 10^34). Specials are never zero.
        // True IEEE specials only -- G0..G3 = 1111 (bits 62..59). Case B (11-prefix,
        // non-canonical zero) is FINITE.
        if (d128_isSpecialTerm(d128_qExpAndSignBit(x)) != 0)
        {
            return d128_isFinite(x); // 11-prefix: Case B is a zero, specials are not
        }
        long hi49 = d128_hi49(x);
        if ((hi49 | x.bidLo64) == 0)
        {
            return true;
        }
        return !isLt_pow10_34_bool_128(x.bidLo64, hi49);
    }

    internal static bool d128_isNotZero(d128 x)
    {
        return !d128_isZero(x);
    }

    internal static bool d128_isFiniteNonzero(d128 x)
    {
        return d128_isFinite(x) && !d128_isZero(x);
    }

    internal static bool d128_isInfinite(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 58) & 0x1F) == 0x1E;
    }

    internal static bool d128_isNaN(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 58) & 0x1F) == 0x1F;
    }

    internal static bool d128_isNotNaN(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 58) & 0x1F) != 0x1F;
    }

    internal static bool d128_isQuietNaN(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 57) & 0x3F) == 0x3E;
    }

    internal static bool d128_isSignaling(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 57) & 0x3F) == 0x3F;
    }

    internal static bool d128_isNotSignaling(d128 x)
    {
        return (ushr_64_64(x.bidHi64, 57) & 0x3F) != 0x3F;
    }

    internal static bool d128_isSubnormal(d128 x)
    {
        return d128_isFiniteNonzero(x) && d128_sciExp(x) < -6143;
    }

    internal static bool d128_isNormal(d128 x)
    {
        return d128_isFiniteNonzero(x) && d128_sciExp(x) >= -6143;
    }

    // Whether x is finite and canonical: Case A (not the 11 prefix of Case B and the
    // specials, the large-coefficient encoding being non-canonical) with a coefficient
    // below 10^34 (a non-canonical one is a zero, IEEE 754-2019 3.5.2). The D8 entry
    // gate (decimal128-c-bid): a slow-path entry falls through on it, and any other
    // operand goes to d128_canonicalized. Short-circuit for one operand, as in
    // decimal128-c-bid: the special test and the high-word compare usually decide it,
    // without building all of 10^34.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isFiniteCanonical(d128 x)
    {
        ulong h = (ulong)x.bidHi64;
        ulong c1 = h & ((1UL << 49) - 1UL);
        return ((h >> 61) & 3) != 3
            && (c1 < (ulong)pow10_128_dw1(34) || (c1 == (ulong)pow10_128_dw1(34) && (ulong)x.bidLo64 < (ulong)pow10_128_dw0(34)));
    }

    // The same test as a 0/1 word, branch-free (decimal128-c-bid 222e15c), for the
    // tests of several operands below, which are then a single branch: the
    // special-or-Case-B test (bits 62 and 61 both set) and the coefficient compare
    // (the borrow of coefficient - 10^34) are combined with `&`.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong d128_isFiniteCanonicalBit(d128 x)
    {
        ulong h = (ulong)x.bidHi64;
        ulong c1 = h & ((1UL << 49) - 1UL);
        FinalizeTte.sub64(out ulong b, (ulong)x.bidLo64, (ulong)pow10_128_dw0(34), 0);
        FinalizeTte.sub64(out ulong below, c1, (ulong)pow10_128_dw1(34), b);
        return ~((h & (h << 1)) >> 62) & below;
    }

    // Whether x and y are both finite in their canonical encodings (one branch).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_bothFiniteCanonical(d128 x, d128 y)
    {
        return (d128_isFiniteCanonicalBit(x) & d128_isFiniteCanonicalBit(y)) != 0;
    }

    // Whether x is zero, for an x already known to be canonical finite (after a D8 gate):
    // its coefficient bits are all zero. One test, where d128_isZero also classifies
    // specials and non-canonical patterns.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool d128_isZeroGivenFiniteCanonical(d128 x)
    {
        verify("", d128_isFiniteCanonical(x));
        return (d128_hi49(x) | x.bidLo64) == 0;
    }

    // Whether x is a canonical encoding (IEEE 754-2019 Section 3.5.2).
    internal static bool d128_isCanonical(d128 x)
    {
        // Real BID canonicality. Case A finite <=> coefficient < 10^34; Case B is never
        // canonical; canonical Inf has G5..G16 and T all zero; canonical NaN has G6..G16
        // zero and payload <= 10^33 - 1.
        if (d128_isSpecialTerm(d128_qExpAndSignBit(x)) == 0)
        {
            return isLt_pow10_34_bool_128(x.bidLo64, d128_hi49(x));
        }
        if (d128_isFinite(x))
        {
            return false; // Case B
        }
        if (d128_isInfinite(x))
        {
            return ((x.bidHi64 & ((1L << 58) - 1L)) | x.bidLo64) == 0;
        }
        return (x.bidHi64 & (((1L << 57) - 1L) ^ ((1L << 46) - 1L))) == 0 &&
            cmp_int_128x128_pow10(x.bidLo64, x.bidHi64 & ((1L << 46) - 1L), 33) < 0;
    }

    internal static bool d128_bothFinite(d128 x, d128 y)
    {
        return d128_isFinite(x) && d128_isFinite(y);
    }

    // canonicalized: the canonical encoding of the datum x represents (IEEE
    // 754-2019 §3.5.2) — identity for canonical x, the overwhelmingly common
    // case. Oversized coefficients (Case A ≥ 10^34, and every Case B pattern:
    // its implicit 0b100‖T coefficient prefix is structurally oversized) read
    // as coefficient 0 — a zero at the encoding's quantum. Infinities drop
    // their junk trailing bits; NaNs keep sign/signaling and canonicalize the
    // payload (junk combination bits drop; oversized payload reads as 0, via
    // the factory). This is THE classifier: computational slow paths call it
    // behind the D8 gate (d128_isFiniteCanonical); BID ingress does not. The §5.5.1 copy operations
    // deliberately do NOT — they are bit-string operations and pass
    // non-canonical encodings through (clause 5.5.2 passthrough).
    internal static d128 d128_canonicalized(d128 x)
    {
        if (d128_isCanonical(x))
        {
            return x;
        }
        if (d128_isFinite(x))
        {
            return d128_zero(d128_signFlag(x), d128_qExpFinite(x));
        }
        if (d128_isInfinite(x))
        {
            return d128_infinity(d128_signFlag(x));
        }
        return d128_nan_64x64(d128_signFlag(x), d128_isSignaling(x),
            x.bidLo64, x.bidHi64 & ((1L << 46) - 1L));
    }

    // --- IEEE 754-2019 §5.7.2 class codes (matching Intel bid128_class 0-9) ---

    internal const int CLASS_SIGNALING_NAN = 0;
    internal const int CLASS_QUIET_NAN = 1;
    internal const int CLASS_NEGATIVE_INFINITY = 2;
    internal const int CLASS_NEGATIVE_NORMAL = 3;
    internal const int CLASS_NEGATIVE_SUBNORMAL = 4;
    internal const int CLASS_NEGATIVE_ZERO = 5;
    internal const int CLASS_POSITIVE_ZERO = 6;
    internal const int CLASS_POSITIVE_SUBNORMAL = 7;
    internal const int CLASS_POSITIVE_NORMAL = 8;
    internal const int CLASS_POSITIVE_INFINITY = 9;

    internal static int d128_ieeeClass(d128 x)
    {
        if (d128_isSignaling(x))
        {
            return CLASS_SIGNALING_NAN;
        }
        if (d128_isQuietNaN(x))
        {
            return CLASS_QUIET_NAN;
        }
        if (d128_isInfinite(x))
        {
            return d128_isSignMinus(x) ? CLASS_NEGATIVE_INFINITY : CLASS_POSITIVE_INFINITY;
        }
        if (d128_isZero(x))
        {
            return d128_isSignMinus(x) ? CLASS_NEGATIVE_ZERO : CLASS_POSITIVE_ZERO;
        }
        if (d128_isSubnormal(x))
        {
            return d128_isSignMinus(x) ? CLASS_NEGATIVE_SUBNORMAL : CLASS_POSITIVE_SUBNORMAL;
        }
        return d128_isSignMinus(x) ? CLASS_NEGATIVE_NORMAL : CLASS_POSITIVE_NORMAL;
    }

    // --- non-finite factories ---

    private const long d128InfHi64 = 0x1EL << 58; // G0..G4 = 11110
    private const long d128NanHi64 = 0x1FL << 58; // G0..G4 = 11111

    internal static d128 d128_infinity(bool sign)
    {
        return new d128(0, (((sign) ? 1L : 0L) << 63) | d128InfHi64);
    }

    internal static d128 d128_nan_64x64(bool sign, bool signaling, long payloadDw0, long payloadDw1)
    {
        long payload110Lo, payload110Hi;
        if (cmp_int_128x128_pow10(payloadDw0, payloadDw1, 33) >= 0)
        {
            payload110Lo = 0;
            payload110Hi = 0;
        }
        else
        {
            payload110Lo = payloadDw0;
            payload110Hi = payloadDw1;
        }
        // The payload sits contiguously in T: low 64 bits in the lo word, the
        // remaining bits in the hi word's T field (canonical payload < 10^33
        // < 2^110, so the hi part fits the 46 T bits below the G field).
        verify("", ushr_64_64(payload110Hi, 46) == 0);
        long signBit = ((sign) ? 1L : 0L) << 63;
        long snanBit = ((signaling) ? 1L : 0L) << 57; // G5
        return new d128(payload110Lo, d128NanHi64 | snanBit | signBit | payload110Hi);
    }

    internal static readonly d128 D128_QNAN0 = new d128(0, d128NanHi64);
    internal static readonly d128 D128_SNAN0 = new d128(0, d128NanHi64 | (1L << 57));
    internal static readonly d128 D128_POS_INFINITY = d128_infinity(false);
    internal static readonly d128 D128_NEG_INFINITY = d128_infinity(true);

    internal static U128 d128_nanPayload(d128 x)
    {
        if (!d128_isNaN(x))
        {
            return new U128(0);
        }
        long payloadHi46 = x.bidHi64 & ((1L << 46) - 1L);
        return U128Arith.fromLoHi_128_64x64(x.bidLo64, payloadHi46);
    }

    internal static d128 d128_quieted(d128 x)
    {
        verify("", d128_isNaN(x));
        return new d128(x.bidLo64, x.bidHi64 & ~(1L << 57));
    }

    // --- finite factories ---

    internal static d128 d128_zero(bool sign, int qExp)
    {
        int qClamped = Math.Min(Math.Max(qExp, -6176), 6111);
        return d128Pack(sign, qClamped, 0, 0);
    }

    internal static d128 decimalFNZ_128(bool sign, int qExp, long coeffDw0, long coeffDw1)
    {
        verify("", qExp >= -6176 && qExp <= 6111);
        verify("", !isZero_bool_128(coeffDw0, coeffDw1));
        return d128Pack(sign, qExp, coeffDw0, coeffDw1);
    }

    // Limb-native FNZ: pack the D128 straight from the coefficient dwords, without
    // building a U128.
    internal static d128 decimalFNZ_64x64(bool sign, int qExp, long dw0, long dw1)
    {
        verify("", qExp >= -6176 && qExp <= 6111);
        verify("", !isZero_bool_128(dw0, dw1));
        verify("", isLt_pow10_34_bool_128(dw0, dw1));
        long saeBits = (((sign) ? 1L : 0L) << 63) | ((long)(qExp + 6176) << 49);
        return new d128(dw0, saeBits | dw1);
    }

    internal static bool d128_bitwiseEQ(d128 x, d128 y)
    {
        return x.bidLo64 == y.bidLo64 && x.bidHi64 == y.bidHi64;
    }

    internal static d128 d128_fromInt64(long n)
    {
        long mask = n >> 63;
        long abs = unchecked((n ^ mask) - mask);
        long signBit = mask & (1L << 63);
        return new d128(abs, signBit | (6176L << 49));
    }

    internal static d128 d128_fromUInt64(ulong u)
    {
        return new d128(unchecked((long)u), 6176L << 49);
    }

    internal static d128 d128_negate(d128 x, bool performNegation)
    {
        return new d128(x.bidLo64, x.bidHi64 ^ (((performNegation) ? 1L : 0L) << 63));
    }

    // Placeholder arithmetic/parsing methods for compiling Context/Rounding wrappers
    internal static d128 d128_add_ctx(d128 x, d128 y, context ctx)
    {
        return D128ArithAdd.d128_add_ctx(x, y, ctx);
    }

    internal static d128 d128_subtract_ctx(d128 x, d128 y, context ctx)
    {
        return D128ArithSub.d128_subtract_ctx(x, y, ctx);
    }

    internal static d128 d128_multiply_ctx(d128 x, d128 y, context ctx)
    {
        return D128ArithMul.d128_multiply_ctx(x, y, ctx);
    }

    internal static d128 d128_divide_ctx(d128 x, d128 y, context ctx)
    {
        return D128ArithDiv.d128_divide_ctx(x, y, ctx);
    }

    internal static d128 d128_add_rnd(d128 x, d128 y, Round rnd)
    {
        return D128ArithAdd.d128_add_rnd(x, y, rnd);
    }

    internal static d128 d128_subtract_rnd(d128 x, d128 y, Round rnd)
    {
        return D128ArithSub.d128_subtract_rnd(x, y, rnd);
    }

    internal static d128 d128_multiply_rnd(d128 x, d128 y, Round rnd)
    {
        return D128ArithMul.d128_multiply_rnd(x, y, rnd);
    }

    internal static d128 d128_divide_rnd(d128 x, d128 y, Round rnd)
    {
        return D128ArithDiv.d128_divide_rnd(x, y, rnd);
    }

    internal static (d128, bool) d128_parse_ctx(string text, context ctx)
    {
        return D128Parse.d128_parse_ctx(text, ctx);
    }
}

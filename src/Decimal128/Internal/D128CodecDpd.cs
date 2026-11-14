// DPD (Densely Packed Decimal) encode/decode for decimal128. On-the-wire format:
// 1 sign bit + 17-bit combination field G + 110-bit trailing significand T
// encoded as 11 declets of 10 bits. The declet codec is Cowlishaw's branchless
// dpd2bcd/bcd2dpd.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.Sign;
using static Decimal128.Internal.Tier0;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U128DivRem;
using static Decimal128.Internal.CalcBitLenDigitLen;

namespace Decimal128.Internal;

internal static class D128CodecDpd
{
    private const long eighteenNines = 999_999_999_999_999_999L; // 10^18 - 1
    private const long tenPow15U64 = 1_000_000_000_000_000L;
    private const long tenPow18U64 = 1_000_000_000_000_000_000L;

    public static d128 dpd128Decode(long dpdHi, long dpdLo)
    {
        const int bias = 6176;
        const int w = 12;  // exponent continuation width
        const int w5 = 17; // combination field width
        const int t = 110; // trailing field width

        bool sign = ushr_64_64(dpdHi, 63) != 0;
        int combination = (int)ushr_64_64(dpdHi, t - 64) & 0x1FFFF;
        int expContinuation = combination & 0x0FFF;

        long d0;
        int qExp;
        bool isNaN = false;

        int top2 = combination >> (w5 - 2);
        int top4 = combination >> (w5 - 4);
        int top5 = combination >> (w5 - 5);

        if (top2 != 0b11)
        {
            int expMSB = top2;
            int biasedExponent = (expMSB << w) | expContinuation;
            qExp = biasedExponent - bias;
            d0 = (long)((combination >> w) & 0b111);
        }
        else if (top4 != 0b1111)
        {
            int expMSB = (combination >> (w5 - 4)) & 0b11;
            int biasedExponent = (expMSB << w) | expContinuation;
            qExp = biasedExponent - bias;
            d0 = 8L + (long)((combination >> w) & 0b1);
        }
        else if (top5 == 0b11110)
        {
            return d128.d128_infinity(sign);
        }
        else
        {
            verify("", top5 == 0b11111);
            isNaN = true;
            d0 = 0;
            qExp = 0;
        }

        long decletsHi6 = (d0 << 50) | ((dpdHi & 0x3FFF_FFFF_FFFFL) << 4) | ushr_64_64(dpdLo, 60);
        long decletsLo6 = dpdLo & 0x0FFF_FFFF_FFFF_FFFFL;

        long binHi = binFromDecletsUpTo7(decletsHi6);
        long binLo = binFromDecletsUpTo7(decletsLo6);

        long coeffLo, coeffHi;
        if (binHi == 0)
        {
            coeffLo = binLo;
            coeffHi = 0;
        }
        else
        {
            U128 prodHi = mul_128_64x64(binHi, tenPow18U64);
            U128 sum = add_128_128x128(prodHi.dw0, prodHi.dw1, binLo, 0);
            coeffLo = sum.dw0;
            coeffHi = sum.dw1;
        }

        if (isNaN)
        {
            bool isSignaling = ((combination >> (w5 - 6)) & 1) != 0;
            return d128.d128_nan_64x64(sign, isSignaling, coeffLo, coeffHi);
        }
        if (isZero_bool_128(coeffLo, coeffHi))
        {
            return d128.d128_zero(sign, qExp);
        }
        return d128.decimalFNZ_64x64(sign, qExp, coeffLo, coeffHi);
    }

    public static U128 dpd128Encode(d128 d)
    {
        // DPD is a genuine re-encoding: classify first (work order §2), then
        // emit canonical declets from the canonical parts.
        d = d128.d128_canonicalized(d);
        U128 coeff;
        if (d128.d128_isFIN(d))
        {
            coeff = d128.d128_u128(d);
        }
        else if (d128.d128_isNAN(d))
        {
            coeff = d128.d128_nanPayload(d);
        }
        else
        {
            verify("", d128.d128_isINF(d));
            coeff = new U128(0);
        }
        verify("", PrimitiveTables.isLt_pow10_34_bool_128(coeff.dw0, coeff.dw1));

        int dlen = digitLen_int_128(coeff.dw0, coeff.dw1);
        verify("", dlen <= 34);

        int mostSigBcd4 = 0;
        long declets5Hi = 0;
        long binLo;

        if (dlen > 18)
        {
            quot128Rem64 qr = divRem_q128r64_128x64(coeff.dw0, coeff.dw1, tenPow18U64);
            binLo = qr.remDw0;
            verify("", qr.quotDw1 == 0);
            long binHi = qr.quotDw0;
            if (ucmp_int_64x64(binHi, tenPow15U64) >= 0)
            {
                long tt = udiv_64_64x64(binHi, tenPow15U64);
                binHi = binHi - (tt * tenPow15U64);
                mostSigBcd4 = (int)tt;
                verify("", mostSigBcd4 >= 0 && mostSigBcd4 <= 9);
            }
            verify("", ucmp_int_64x64(binHi, tenPow15U64) < 0);
            declets5Hi = declets6FromBin(binHi);
        }
        else
        {
            verify("", coeff.dw1 == 0);
            binLo = coeff.dw0;
        }

        long declets6Lo = declets6FromBin(binLo);
        int signCombo = encodeSignAndGCombinationFieldDpd128(d, mostSigBcd4);
        long dpdLo = (declets5Hi << 60) | declets6Lo;
        long dpdHi = ((long)signCombo << 46) | ushr_64_64(declets5Hi, 4);
        return U128Arith.fromLoHi_128_64x64(dpdLo, dpdHi);
    }

    private static int encodeSignAndGCombinationFieldDpd128(d128 d, int mostSigBcd4)
    {
        int sBit = d128.d128_signBit(d);
        int gField;

        if (d128.d128_isFIN(d))
        {
            verify("", mostSigBcd4 >= 0 && mostSigBcd4 <= 9);
            int biasedQExp = d128.d128_qExp(d) + 6176;
            int expMSB = (biasedQExp >> 12) & 0x3;
            int expLSB = biasedQExp & 0x0FFF;

            int gPrefix;
            if (mostSigBcd4 <= 7)
            {
                gPrefix = (expMSB << 3) | (mostSigBcd4 & 0x7);
            }
            else
            {
                gPrefix = 0b11000 | (expMSB << 1) | (mostSigBcd4 & 0x1);
            }
            gField = (gPrefix << 12) | expLSB;
        }
        else if (d128.d128_isINF(d))
        {
            gField = 0b11110 << 12;
        }
        else
        {
            verify("", d128.d128_isNAN(d));
            int isSignaling = d128.d128_isSNAN(d) ? 1 : 0;
            gField = (0b11111 << 12) | (isSignaling << 11);
        }
        return (sBit << 17) | gField;
    }

    // --- declet packing helpers ---

    private static long binFromDecletsUpTo7(long declets7)
    {
        long bin = 0;
        long decletsT = declets7;
        long multiplier = 1;
        while (decletsT != 0)
        {
            long declet = decletsT & 0x3FFL;
            long bin1 = dpdDecodeDeclet(declet);
            bin = bin + (bin1 * multiplier);
            multiplier = multiplier * 1000L;
            decletsT = ushr_64_64(decletsT, 10);
        }
        return bin;
    }

    private static long declets6FromBin(long bin)
    {
        verify("", ucmp_int_64x64(bin, eighteenNines) <= 0);
        long t = bin;
        long declets6 = 0;
        int shift = 0;
        while (t != 0)
        {
            long q = ushr_64_64(umulHi_64_64x64(t, 0x020C49BA5E353F7DL), 3);
            long r = t - (q * 1000L);
            long declet = dpdEncodeDeclet(r);
            declets6 |= declet << shift;
            shift += 10;
            t = q;
        }
        return declets6;
    }

    // --- declet codec (Cowlishaw's tables, branchless) ---

    public static long dpdDecodeDeclet(long declet)
    {
        verify("", ucmp_int_64x64(declet, 1023) <= 0);
        if (declet == 0)
        {
            return 0;
        }
        long p = ushr_64_64(declet, 9) & 1L;
        long q = ushr_64_64(declet, 8) & 1L;
        long r = ushr_64_64(declet, 7) & 1L;
        long s = ushr_64_64(declet, 6) & 1L;
        long t = ushr_64_64(declet, 5) & 1L;
        long u = ushr_64_64(declet, 4) & 1L;
        long v = ushr_64_64(declet, 3) & 1L;
        long w = ushr_64_64(declet, 2) & 1L;
        long x = ushr_64_64(declet, 1) & 1L;
        long y = declet & 1L;

        long ns = s ^ 1L;
        long nx = x ^ 1L;
        long nv = v ^ 1L;
        long nw = w ^ 1L;
        long nt = t ^ 1L;

        long a = (v & w) & (ns | t | nx);
        long b = p & (nv | nw | (s & (t ^ 1L) & x));
        long c = q & (nv | nw | (s & (t ^ 1L) & x));
        long d = r;

        long e = v & ((nw & x) | ((t ^ 1L) & x) | (s & x));
        long f = (s & (nv | nx)) | (p & ns & t & v & w & x);
        long g = (t & (nv | nx)) | (q & ns & t & w);
        long h = u;

        long i = v & ((nw & nx) | (w & x & (s | t)));
        long j = (nv & w) | (s & v & nw & x) | (p & w & (nx | (ns & (t ^ 1L))));
        long k = (nv & x) | (t & nw & x) | (q & v & w & (nx | (ns & nt)));
        long m = y;

        long d2 = (a << 3) | (b << 2) | (c << 1) | d;
        long d1 = (e << 3) | (f << 2) | (g << 1) | h;
        long d0 = (i << 3) | (j << 2) | (k << 1) | m;

        verify("", d2 <= 9L);
        verify("", d1 <= 9L);
        verify("", d0 <= 9L);
        return d2 * 100L + d1 * 10L + d0;
    }

    public static long dpdEncodeDeclet(long n)
    {
        verify("", ucmp_int_64x64(n, 999) <= 0);
        if (n == 0)
        {
            return 0;
        }
        long q10 = ushr_64_64(n * 205L, 11); // n / 10
        long q100 = ushr_64_64(n * 41L, 12); // n / 100

        long d2 = q100;
        long d1 = q10 - (q100 * 10L);
        long d0 = n - (q10 * 10L);

        long a = ushr_64_64(d2, 3) & 1L;
        long b = ushr_64_64(d2, 2) & 1L;
        long c = ushr_64_64(d2, 1) & 1L;
        long d = d2 & 1L;

        long e = ushr_64_64(d1, 3) & 1L;
        long f = ushr_64_64(d1, 2) & 1L;
        long g = ushr_64_64(d1, 1) & 1L;
        long h = d1 & 1L;

        long i = ushr_64_64(d0, 3) & 1L;
        long j = ushr_64_64(d0, 2) & 1L;
        long k = ushr_64_64(d0, 1) & 1L;
        long m = d0 & 1L;

        long na = a ^ 1L;
        long ne = e ^ 1L;
        long ni = i ^ 1L;

        long p = b | ((a & j) | ((a & f) & i));
        long q = c | ((a & k) | ((a & g) & i));
        long r = d;
        long s = (f & (na | ni)) | ((na & (e & j)) | (e & i));
        long t = g | ((na & (e & k)) | (a & i));
        long u = h;
        long v = a | (e | i);
        long w = a | ((e & i) | (ne & j));
        long x = e | ((a & i) | (na & k));
        long y = m;

        return (p << 9) | (q << 8) | (r << 7) | (s << 6) |
            (t << 5) | (u << 4) | (v << 3) | (w << 2) |
            (x << 1) | y;
    }

    // Decode a D128 from a 128-bit DPD-encoded value.
    public static d128 d128_from_dpd128(U256 dpd) => dpd128Decode(dpd.dw1, dpd.dw0);

    // Decode a D128 from a 128-bit DPD-encoded value.
    public static d128 d128_from_dpd128(U128 dpd) => dpd128Decode(dpd.dw1, dpd.dw0);

    public static U128 d128_to_dpd128(d128 x) => dpd128Encode(x);

    // dpd64Decode decodes a d128 from a 64-bit DPD-encoded decimal64 value
    // (IEEE 754-2019 §3.5.2, Table 3.6). Every decimal64 value is a strict subset
    // of decimal128, so this decode is exact and lossless — no rounding, no
    // context, no signaling. The 50-bit trailing significand holds 5 declets and
    // the coefficient (<= 16 digits, < 2^54) and NaN payload (<= 15 digits) each
    // fit one long, so unlike dpd128Decode this is entirely single-word. Because
    // DPD declets always decode to <= 999, no canonicalization check is needed:
    // d0 + 5 declets tops out at exactly 10^16 - 1 and payloads at 10^15 - 1.
    public static d128 dpd64Decode(long dpd64)
    {
        const int bias = 398;
        const int w = 8;   // exponent continuation width
        const int w5 = 13; // combination field width
        const int t = 50;  // trailing field width (5 declets)

        bool sign = ushr_64_64(dpd64, 63) != 0;
        int combination = (int)ushr_64_64(dpd64, t) & 0x1FFF;
        long coeffT = dpd64 & ((1L << t) - 1L); // low 50 bits: 5 declets
        int expContinuation = combination & 0xFF;

        long d0;
        int qExp;
        bool isNaN = false;

        int top2 = combination >> (w5 - 2);
        int top4 = combination >> (w5 - 4);
        int top5 = combination >> (w5 - 5);

        if (top2 != 0b11)
        {
            int expMSB = top2;
            int biasedExponent = (expMSB << w) | expContinuation;
            qExp = biasedExponent - bias;
            d0 = (long)((combination >> w) & 0b111);
        }
        else if (top4 != 0b1111)
        {
            int expMSB = (combination >> (w5 - 4)) & 0b11;
            int biasedExponent = (expMSB << w) | expContinuation;
            qExp = biasedExponent - bias;
            d0 = 8L + (long)((combination >> w) & 0b1);
        }
        else if (top5 == 0b11110)
        {
            return d128.d128_infinity(sign);
        }
        else
        {
            verify("", top5 == 0b11111);
            isNaN = true;
            d0 = 0;
            qExp = 0;
        }

        // Fold d0 into the 6th declet slot: dpdDecodeDeclet(d)==d for one digit
        // 0..9, so binFromDecletsUpTo7 folds it in at multiplier 10^15 — the same
        // trick dpd128Decode uses for its leading digit. For NaN, d0=0 and coeffT
        // alone is the raw payload.
        long coeff = binFromDecletsUpTo7((d0 << 50) | coeffT);

        if (isNaN)
        {
            bool isSignaling = ((combination >> (w5 - 6)) & 1) != 0;
            return d128.d128_nan_64x64(sign, isSignaling, coeff, 0);
        }
        if (coeff == 0)
        {
            return d128.d128_zero(sign, qExp);
        }
        return d128.decimalFNZ_64x64(sign, qExp, coeff, 0);
    }

    // Decode a D128 from a 64-bit DPD-encoded decimal64 value. The bit pattern is
    // taken as a ulong (the analog of BitConverter.DoubleToUInt64Bits), mirroring
    // the unsigned seam of d128_from_bid64; the internal dpd64Decode takes a long.
    public static d128 d128_from_dpd64(ulong dpd64) => dpd64Decode(unchecked((long)dpd64));
}

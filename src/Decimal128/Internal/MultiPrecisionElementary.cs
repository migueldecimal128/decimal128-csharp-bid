// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// A small multiple-precision binary floating-point arithmetic, and the correctly
// rounded evaluation built on it: a port of decimal128-c's MultiPrecisionElementary.c,
// itself a port of Go's math/decimal (internal/decimal mp.go and elementary.go), so
// that exp, log, log10, rootn, pow, pown and compound give Go's results bit for bit.
// exp10, ln(1 + x), log2(1 + x), log10(1 + x), e^x - 1 and 10^x - 1, which Go did not
// have when this was ported, use the same evaluation; exp2, log2 and 2^x - 1 are ported
// from Go's later expBaseDec, log2Dec and expm1Dec.
//
// Every operation takes its precision n, in 64-bit words, and truncates its result
// toward zero to n words. An evaluation computes its value at 3 words, takes 37 digits
// (the format's 34 and 3 more), and redoes it at twice the precision if an error of the
// evaluation could change those digits (Ziv's strategy).
//
// Function by function it follows the C (and decimal128-rust 2637f74, which ports the
// same with the same store), so that its results are the C's; each function's comment
// gives the Go name it ports.
//
// In C#: the library uses no unsafe code, so there are no pointers. The words of an
// evaluation are one store (WordArena), and a MultiWordFloat (Go's mpf, a slice in Go, a
// pointer and a length in C) names its words by their index in the store. The constant
// tables (ElementaryTables.cs), which the C passes as operands in place, are copied into
// the store when an operand needs them; small temporary buffers are stackalloc'd spans.
// An evaluation starts in a 128-word store on the stack, which every pass in the test
// inputs fits; a request beyond it moves the store's words into a 4096-word heap store
// allocated then, without zeroing (a spill), and the pass goes on there, so that no word
// is ever handed out twice. Because a spill replaces the store, a function reads
// a.words into a local only after its last request for words. Shifts by an amount the C
// guarantees to be below 64 are plain shifts; Go's shift by 64, which gives 0 (C#, like
// the hardware, would take the count modulo 64), is shiftRightOrZero.

using System.Numerics;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Finalize;
using static Decimal128.Internal.FinalizeTte;
using static Decimal128.Internal.ElementaryTables;
using static Decimal128.Internal.DivPow10WordReciprocal;

namespace Decimal128.Internal;

/// <summary>The kind of an UnpackedDecimal.</summary>
internal enum UnpackedKind
{
    UNPACKED_FINITE,
    UNPACKED_INFINITY,
    UNPACKED_NAN,
}

/// <summary>An unpacked decimal (Go's dec): a finite one is (-1)^negative * coefficient *
/// 10^exponent.</summary>
internal struct UnpackedDecimal
{
    internal UnpackedKind kind;
    internal bool negative;
    internal UInt128 coefficient;
    internal long exponent;

    internal UnpackedDecimal(UnpackedKind kind, bool negative, UInt128 coefficient, long exponent)
    {
        this.kind = kind;
        this.negative = negative;
        this.coefficient = coefficient;
        this.exponent = exponent;
    }
}

/// <summary>A value to be rounded (Go's result): for a finite one, (-1)^negative *
/// (coefficient + f) * 10^exponent, with f zero unless sticky is set, and then strictly
/// between 0 and 1.</summary>
internal struct UnroundedResult
{
    internal UnpackedDecimal value;
    internal bool sticky;

    internal UnroundedResult(UnpackedDecimal value, bool sticky)
    {
        this.value = value;
        this.sticky = sticky;
    }
}

internal static class MultiPrecisionElementary
{
    // MARK: - Words

    /// <summary>shiftRightOrZero is x >> s, 0 for s = 64 (Go's shr).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong shiftRightOrZero(ulong x, int s)
    {
        return (s >= 64) ? 0UL : x >> s;
    }

    /// <summary>leadingZeros64 is Go's lz64.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int leadingZeros64(ulong x)
    {
        return BitOperations.LeadingZeroCount(x);
    }

    /// <summary>bitLength64 is Go's len64.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int bitLength64(ulong x)
    {
        return 64 - BitOperations.LeadingZeroCount(x);
    }

    /// <summary>|v| as an unsigned word; long.MinValue gives 2^63.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong unsignedAbs(long v)
    {
        return (v < 0) ? 0UL - (ulong)v : (ulong)v;
    }

    /// <summary>divide128By64 is Go's bits.Div64, for hi &lt; d: the quotient of hi*2^64 +
    /// lo by d, and the remainder. Go's software division (Hacker's Delight divlu): .NET has
    /// no 128-by-64 division, and UInt128's is a long loop.</summary>
    internal static ulong divide128By64(ulong hi, ulong lo, ulong d, out ulong rem)
    {
        if (hi == 0)
        {
            rem = lo % d;
            return lo / d;
        }
        const ulong two32 = 1UL << 32;
        const ulong mask32 = two32 - 1;
        int s = BitOperations.LeadingZeroCount(d);
        d <<= s;
        ulong dHi = d >> 32;
        ulong dLo = d & mask32;
        ulong un32 = (s == 0) ? hi : (hi << s) | (lo >> (64 - s));
        ulong un10 = lo << s;
        ulong un1 = un10 >> 32;
        ulong un0 = un10 & mask32;
        ulong q1 = un32 / dHi;
        ulong rhat = un32 - q1 * dHi;
        while (q1 >= two32 || q1 * dLo > two32 * rhat + un1)
        {
            q1--;
            rhat += dHi;
            if (rhat >= two32)
            {
                break;
            }
        }
        ulong un21 = un32 * two32 + un1 - q1 * d;
        ulong q0 = un21 / dHi;
        rhat = un21 - q0 * dHi;
        while (q0 >= two32 || q0 * dLo > two32 * rhat + un0)
        {
            q0--;
            rhat += dHi;
            if (rhat >= two32)
            {
                break;
            }
        }
        rem = (un21 * two32 + un0 - q0 * d) >> s;
        return q1 * two32 + q0;
    }

    // MARK: - Multi-word floats (Go's mpf) and the arena

    /// <summary>A MultiWordFloat (Go's mpf) is the number (-1)^negative * words *
    /// 2^binaryExponent, where words is the integer whose wordCount words, least
    /// significant first, start at index words of the evaluation's store. A nonzero
    /// MultiWordFloat returned by a function here is normalized: the top bit of its last
    /// word is set. wordCount 0 is zero (Go's nil slice), and its words are never
    /// read.</summary>
    private struct MultiWordFloat
    {
        internal int words;
        internal int wordCount;
        internal long binaryExponent;
        internal bool negative;

        internal MultiWordFloat(int words, int wordCount, long binaryExponent, bool negative)
        {
            this.words = words;
            this.wordCount = wordCount;
            this.binaryExponent = binaryExponent;
            this.negative = negative;
        }
    }

    private static MultiWordFloat zeroFloat()
    {
        return default;
    }

    /// <summary>binaryExponentAbove (Go's top) returns the exponent of the power of two just
    /// above |x|.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long binaryExponentAbove(MultiWordFloat x)
    {
        return x.binaryExponent + 64L * x.wordCount;
    }

    /// <summary>The full store: what decimal128-c puts on the stack for every
    /// evaluation.</summary>
    private const int EVALUATION_STORE_WORDS = 4096;

    /// <summary>The store an evaluation starts in. The passes at 3 and 6 words, which nearly
    /// every evaluation ends with, need at most 78 words in the test corpora and random
    /// cases (decimal128-swift's measure); the constants this port copies in add a few. A
    /// pass that needs more spills into the full store.</summary>
    internal const int SMALL_STORE_WORDS = 128;

    /// <summary>The words of one evaluation (Go's arena): the stack store it starts in, or
    /// the heap store it spilled into. overflowed is set when a request does not fit in the
    /// full store, and the pass's value is not used (evaluateWithRisingPrecision sizes its
    /// precisions so that this does not happen; it is the backstop).</summary>
    private ref struct WordArena
    {
        internal Span<ulong> words;
        internal int used;
        internal bool overflowed;
    }

    /// <summary>arenaTakeWords is Go's arenaWords: the index of k words of the
    /// store.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int arenaTakeWords(ref WordArena a, int k)
    {
        if (a.used + k > a.words.Length)
        {
            arenaTakeWordsBeyond(ref a, k);
        }
        int w = a.used;
        a.used += k;
        return w;
    }

    /// <summary>arenaTakeWordsBeyond makes room for a request the store has none for: the
    /// words in use move to a larger store on the heap, at the same indices, and the pass
    /// goes on there. From the small store it spills into the full one. Past the full
    /// store (never in practice) the pass is marked overflowed, and its value is not used;
    /// the store still grows, so that the pass runs on words of its own.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void arenaTakeWordsBeyond(ref WordArena a, int k)
    {
        int need = a.used + k;
        if (a.words.Length >= EVALUATION_STORE_WORDS)
        {
            a.overflowed = true;
        }
        ulong[] larger = GC.AllocateUninitializedArray<ulong>(Math.Max(need, EVALUATION_STORE_WORDS));
        a.words.Slice(0, a.used).CopyTo(larger);
        a.words = larger;
    }

    /// <summary>copyWords copies k words from s to d in the store, ascending, so d may
    /// overlap s from below. Up to six words are stored one by one: a library memmove costs
    /// more than the copy at the sizes these evaluations use (3 to 6 words at the first
    /// precision).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void copyWords(Span<ulong> w, int d, int s, int k)
    {
        if (k > 6)
        {
            w.Slice(s, k).CopyTo(w.Slice(d, k));
            return;
        }
        if (k > 0) { w[d] = w[s]; }
        if (k > 1) { w[d + 1] = w[s + 1]; }
        if (k > 2) { w[d + 2] = w[s + 2]; }
        if (k > 3) { w[d + 3] = w[s + 3]; }
        if (k > 4) { w[d + 4] = w[s + 4]; }
        if (k > 5) { w[d + 5] = w[s + 5]; }
    }

    /// <summary>zeroWords sets k words at d to 0, storing up to six one by one, as copyWords
    /// does.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void zeroWords(Span<ulong> w, int d, int k)
    {
        if (k > 6)
        {
            w.Slice(d, k).Clear();
            return;
        }
        if (k > 0) { w[d] = 0; }
        if (k > 1) { w[d + 1] = 0; }
        if (k > 2) { w[d + 2] = 0; }
        if (k > 3) { w[d + 3] = 0; }
        if (k > 4) { w[d + 4] = 0; }
        if (k > 5) { w[d + 5] = 0; }
    }

    /// <summary>arenaTakeZeroedWords is Go's arenaZeros.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int arenaTakeZeroedWords(ref WordArena a, int k)
    {
        int w = arenaTakeWords(ref a, k);
        zeroWords(a.words, w, k);
        return w;
    }

    /// <summary>arenaCurrentMark is Go's arenaMark.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int arenaCurrentMark(ref WordArena a)
    {
        return a.used;
    }

    /// <summary>arenaReleaseToMark is Go's arenaRelease.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void arenaReleaseToMark(ref WordArena a, int m)
    {
        a.used = m;
    }

    /// <summary>arenaReleaseKeeping (Go's ret) gives back the words handed out since m, and
    /// returns x in words of its own (x may be among those given back).</summary>
    private static MultiWordFloat arenaReleaseKeeping(ref WordArena a, int m, MultiWordFloat x)
    {
        arenaReleaseToMark(ref a, m);
        if (x.wordCount == 0)
        {
            return x;
        }
        int w = arenaTakeWords(ref a, x.wordCount);
        Span<ulong> st = a.words;
        if (w <= x.words || w >= x.words + x.wordCount)
        {
            copyWords(st, w, x.words, x.wordCount); // w is at or below x.words: an ascending copy
        }
        else
        {
            st.Slice(x.words, x.wordCount).CopyTo(st.Slice(w, x.wordCount));
        }
        x.words = w;
        return x;
    }

    /// <summary>copyIntoSlot (Go's mpKeep) copies x, of at most the slot's words, into
    /// slot.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat copyIntoSlot(Span<ulong> st, int slot, MultiWordFloat x)
    {
        if (x.wordCount == 0)
        {
            return x;
        }
        if (slot != x.words)
        {
            if (slot < x.words || slot >= x.words + x.wordCount)
            {
                copyWords(st, slot, x.words, x.wordCount);
            }
            else
            {
                st.Slice(x.words, x.wordCount).CopyTo(st.Slice(slot, x.wordCount));
            }
        }
        x.words = slot;
        return x;
    }

    /// <summary>constantFloat copies the words of a constant table row into the store: the
    /// C passes the row itself as an operand.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat constantFloat(ref WordArena a, ReadOnlySpan<ulong> row, long binaryExponent)
    {
        int k = row.Length;
        int w = arenaTakeWords(ref a, k);
        row.CopyTo(a.words.Slice(w, k));
        return new MultiWordFloat(w, k, binaryExponent, false);
    }

    /// <summary>normalizeIntoWords (Go's mpNormTo) sets m (n words), which must not overlap
    /// the words at wi, to the first n words of the integer at wi (l words), and returns
    /// (-1)^neg * that integer * 2^exp truncated to them.</summary>
    private static MultiWordFloat normalizeIntoWords(Span<ulong> st, int m, int n, int wi, int l, long exp, bool neg)
    {
        while (l > 0 && st[wi + l - 1] == 0)
        {
            l--;
        }
        if (l == 0)
        {
            return zeroFloat();
        }
        int lz = leadingZeros64(st[wi + l - 1]);
        if (l >= n)
        {
            int d = l - n;
            int s = wi + d;
            if (lz == 0)
            {
                copyWords(st, m, s, n);
            }
            else
            {
                ulong lo = (d > 0) ? st[wi + d - 1] : 0;
                for (int i = 0; i < n; i++)
                {
                    ulong hi = st[s + i];
                    st[m + i] = (hi << lz) | (lo >> (64 - lz));
                    lo = hi;
                }
            }
            return new MultiWordFloat(m, n, exp + 64L * d - lz, neg);
        }
        // Fewer words than n: the integer's words at the top, zeros below.
        int off = n - l; // j = i - off
        for (int i = n - 1; i >= 0; i--)
        {
            ulong hi = 0, lo = 0;
            if (i >= off)
            {
                hi = st[wi + i - off];
            }
            if (i > off)
            {
                lo = st[wi + i - off - 1];
            }
            st[m + i] = hi << lz;
            if (lz != 0)
            {
                st[m + i] |= lo >> (64 - lz);
            }
        }
        return new MultiWordFloat(m, n, exp - 64L * off - lz, neg);
    }

    /// <summary>oneIntoWords sets m (n words) to 1 and returns it: normalizeIntoWords(m, n,
    /// {1}, 1, 0, false), the C's way of making 1 in a slot.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat oneIntoWords(Span<ulong> st, int m, int n)
    {
        zeroWords(st, m, n - 1);
        st[m + n - 1] = 1UL << 63;
        return new MultiWordFloat(m, n, 64L * (1 - n) - 63, false);
    }

    /// <summary>normalizeInArena is Go's mpNorm.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat normalizeInArena(ref WordArena a, int n, MultiWordFloat x)
    {
        int m = arenaTakeWords(ref a, n);
        return normalizeIntoWords(a.words, m, n, x.words, x.wordCount, x.binaryExponent, x.negative);
    }

    /// <summary>floatFromWord is Go's mpWord.</summary>
    private static MultiWordFloat floatFromWord(ref WordArena a, int n, ulong w)
    {
        if (w == 0)
        {
            return zeroFloat();
        }
        int m = arenaTakeZeroedWords(ref a, n);
        int lz = leadingZeros64(w);
        a.words[m + n - 1] = w << lz;
        return new MultiWordFloat(m, n, 64L * (1 - n) - lz, false);
    }

    /// <summary>floatFromUnsigned128 is Go's mpInt.</summary>
    private static MultiWordFloat floatFromUnsigned128(ref WordArena a, int n, UInt128 c)
    {
        ulong hi = (ulong)(c >> 64);
        ulong lo = (ulong)c;
        if (hi == 0)
        {
            return floatFromWord(ref a, n, lo);
        }
        int m = arenaTakeZeroedWords(ref a, n);
        int lz = leadingZeros64(hi);
        if (lz != 0)
        {
            hi = (hi << lz) | (lo >> (64 - lz));
            lo <<= lz;
        }
        Span<ulong> st = a.words;
        st[m + n - 1] = hi;
        if (n >= 2)
        {
            st[m + n - 2] = lo;
        }
        return new MultiWordFloat(m, n, 64L * (2 - n) - lz, false);
    }

    /// <summary>negateFloat is Go's mpNeg.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat negateFloat(MultiWordFloat x)
    {
        x.negative = !x.negative;
        return x;
    }

    /// <summary>scaleByPowerOfTwo is Go's mpShift.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat scaleByPowerOfTwo(MultiWordFloat x, long k)
    {
        if (x.wordCount != 0)
        {
            x.binaryExponent += k;
        }
        return x;
    }

    // MARK: - Three words

    /// <summary>Three words, least significant first: the operands and results of the
    /// three-word products, held in registers rather than in the store.</summary>
    private struct ThreeWords
    {
        internal ulong w0, w1, w2;

        internal ThreeWords(ulong w0, ulong w1, ulong w2)
        {
            this.w0 = w0;
            this.w1 = w1;
            this.w2 = w2;
        }
    }

    /// <summary>Six words, least significant first: a product of two ThreeWords.</summary>
    private struct SixWords
    {
        internal ulong w0, w1, w2, w3, w4, w5;
    }

    /// <summary>topThreeWordsOfProduct (Go's top3) sets z to the first 192 bits of w, the
    /// product of two three-word numbers whose top bits are set, and returns how far it
    /// shifted them up.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int topThreeWordsOfProduct(out ThreeWords z, in SixWords w)
    {
        int s = (int)(~w.w5 >> 63);
        z.w0 = (w.w3 << s) | shiftRightOrZero(w.w2, 64 - s);
        z.w1 = (w.w4 << s) | shiftRightOrZero(w.w3, 64 - s);
        z.w2 = (w.w5 << s) | shiftRightOrZero(w.w4, 64 - s);
        return s;
    }

    /// <summary>multiplyThreeWords is Go's mulWords3.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void multiplyThreeWords(out SixWords w, in ThreeWords x, in ThreeWords y)
    {
        ulong c, h0, l0, h1, l1, h2, l2;
        h0 = mul64(x.w0, y.w0, out l0);
        h1 = mul64(x.w0, y.w1, out l1);
        h2 = mul64(x.w0, y.w2, out l2);
        ulong w0 = l0;
        ulong w1 = add64(l1, h0, 0, out c);
        ulong w2 = add64(l2, h1, c, out c);
        ulong w3 = h2 + c;

        h0 = mul64(x.w1, y.w0, out l0);
        h1 = mul64(x.w1, y.w1, out l1);
        h2 = mul64(x.w1, y.w2, out l2);
        w1 = add64(w1, l0, 0, out c);
        w2 = add64(w2, l1, c, out c);
        w3 = add64(w3, l2, c, out c);
        ulong w4 = c;
        w2 = add64(w2, h0, 0, out c);
        w3 = add64(w3, h1, c, out c);
        w4 += h2 + c;

        h0 = mul64(x.w2, y.w0, out l0);
        h1 = mul64(x.w2, y.w1, out l1);
        h2 = mul64(x.w2, y.w2, out l2);
        w2 = add64(w2, l0, 0, out c);
        w3 = add64(w3, l1, c, out c);
        w4 = add64(w4, l2, c, out c);
        ulong w5 = c;
        w3 = add64(w3, h0, 0, out c);
        w4 = add64(w4, h1, c, out c);
        w5 += h2 + c;

        w.w0 = w0;
        w.w1 = w1;
        w.w2 = w2;
        w.w3 = w3;
        w.w4 = w4;
        w.w5 = w5;
    }

    /// <summary>squareThreeWords is Go's sqrWords3.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void squareThreeWords(out SixWords w, in ThreeWords x)
    {
        ulong c;
        ulong h01 = mul64(x.w0, x.w1, out ulong c1);
        ulong h02 = mul64(x.w0, x.w2, out ulong l02);
        ulong h12 = mul64(x.w1, x.w2, out ulong l12);
        ulong c2 = add64(h01, l02, 0, out c);
        ulong c3 = add64(h02, l12, c, out c);
        ulong c4 = h12 + c;

        ulong h0 = mul64(x.w0, x.w0, out ulong w0);
        ulong h1 = mul64(x.w1, x.w1, out ulong l1);
        ulong h2 = mul64(x.w2, x.w2, out ulong l2);
        ulong w1 = add64(c1 << 1, h0, 0, out c);
        ulong w2 = add64((c2 << 1) | (c1 >> 63), l1, c, out c);
        ulong w3 = add64((c3 << 1) | (c2 >> 63), h1, c, out c);
        ulong w4 = add64((c4 << 1) | (c3 >> 63), l2, c, out c);
        ulong w5 = (c4 >> 63) + h2 + c;

        w.w0 = w0;
        w.w1 = w1;
        w.w2 = w2;
        w.w3 = w3;
        w.w4 = w4;
        w.w5 = w5;
    }

    /// <summary>powerOfThreeWords (Go's powWords3) sets r to b^u for u >= 1, b the
    /// three-word number b * 2^bexp with its top bit set, and returns r's exponent.</summary>
    private static long powerOfThreeWords(out ThreeWords r, in ThreeWords b, long bexp, ulong u)
    {
        r = b;
        long exp = bexp;
        for (int i = bitLength64(u) - 2; i >= 0; i--)
        {
            squareThreeWords(out SixWords w, in r);
            exp = 2 * exp + 3 * 64 - topThreeWordsOfProduct(out r, in w);
            if (((u >> i) & 1) != 0)
            {
                multiplyThreeWords(out w, in r, in b);
                exp += bexp + 3 * 64 - topThreeWordsOfProduct(out r, in w);
            }
        }
        return exp;
    }

    /// <summary>The words of x (at most three) at the top of three words, zeros
    /// below.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ThreeWords threeWordsOf(Span<ulong> st, MultiWordFloat x)
    {
        int i = x.words;
        switch (x.wordCount)
        {
            case 3:
                return new ThreeWords(st[i], st[i + 1], st[i + 2]);
            case 2:
                return new ThreeWords(0, st[i], st[i + 1]);
            default:
                return new ThreeWords(0, 0, st[i]);
        }
    }

    // MARK: - Arithmetic

    /// <summary>multiplyFloats is Go's mpMul.</summary>
    private static MultiWordFloat multiplyFloats(ref WordArena a, int n, MultiWordFloat x, MultiWordFloat y)
    {
        if (x.wordCount == 0 || y.wordCount == 0)
        {
            return zeroFloat();
        }
        int r = arenaTakeWords(ref a, n);
        if (n == 3 && x.wordCount <= 3 && y.wordCount <= 3)
        {
            Span<ulong> s3 = a.words;
            ThreeWords xs = threeWordsOf(s3, x);
            ThreeWords ys = threeWordsOf(s3, y);
            multiplyThreeWords(out SixWords w, in xs, in ys);
            long exp = x.binaryExponent + y.binaryExponent + 64L * (x.wordCount + y.wordCount - 3);
            int sh = topThreeWordsOfProduct(out ThreeWords z, in w);
            s3[r] = z.w0;
            s3[r + 1] = z.w1;
            s3[r + 2] = z.w2;
            return new MultiWordFloat(r, 3, exp - sh, x.negative != y.negative);
        }
        int m = arenaCurrentMark(ref a);
        int lw = x.wordCount + y.wordCount;
        int p = arenaTakeZeroedWords(ref a, lw);
        Span<ulong> st = a.words;
        for (int i = 0; i < x.wordCount; i++)
        {
            ulong xi = st[x.words + i];
            ulong c = 0;
            for (int j = 0; j < y.wordCount; j++)
            {
                ulong hi = mul64(xi, st[y.words + j], out ulong lo);
                lo = add64(lo, st[p + i + j], 0, out ulong c1);
                lo = add64(lo, c, 0, out ulong c2);
                st[p + i + j] = lo;
                c = hi + c1 + c2;
            }
            st[p + i + y.wordCount] = c;
        }
        MultiWordFloat result = normalizeIntoWords(st, r, n, p, lw, x.binaryExponent + y.binaryExponent,
                                                   x.negative != y.negative);
        arenaReleaseToMark(ref a, m);
        return result;
    }

    /// <summary>multiplyFloatByWord is Go's mpMulWord.</summary>
    private static MultiWordFloat multiplyFloatByWord(ref WordArena a, int n, MultiWordFloat x, ulong w)
    {
        if (x.wordCount == 0 || w == 0)
        {
            return zeroFloat();
        }
        int r = arenaTakeWords(ref a, n);
        int m = arenaCurrentMark(ref a);
        int p = arenaTakeWords(ref a, x.wordCount + 1);
        Span<ulong> st = a.words;
        ulong c = 0;
        for (int i = 0; i < x.wordCount; i++)
        {
            ulong hi = mul64(st[x.words + i], w, out ulong lo);
            st[p + i] = add64(lo, c, 0, out ulong c1);
            c = hi + c1;
        }
        st[p + x.wordCount] = c;
        MultiWordFloat z = normalizeIntoWords(st, r, n, p, x.wordCount + 1, x.binaryExponent, x.negative);
        arenaReleaseToMark(ref a, m);
        return z;
    }

    /// <summary>divideBySmallWord (Go's divSmall) returns the quotient and remainder of
    /// hi*2^64 + lo by d, for hi &lt; d &lt; 2^32.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong divideBySmallWord(ulong hi, ulong lo, ulong d, out ulong rem)
    {
        ulong t = (hi << 32) | (lo >> 32);
        ulong qh = t / d, r = t % d;
        t = (r << 32) | (lo & 0xffffffffUL);
        rem = t % d;
        return (qh << 32) | (t / d);
    }

    /// <summary>divideFloatByWord is Go's mpDivWord.</summary>
    private static MultiWordFloat divideFloatByWord(ref WordArena a, int n, MultiWordFloat x, ulong w)
    {
        if (x.wordCount == 0)
        {
            return zeroFloat();
        }
        int r = arenaTakeWords(ref a, n);
        int m = arenaCurrentMark(ref a);
        int k = Math.Max(n - x.wordCount, 0) + 1;
        int lq = x.wordCount + k;
        int q = arenaTakeWords(ref a, lq);
        Span<ulong> st = a.words;
        ulong rem = 0;
        if (w >> 32 == 0)
        {
            for (int i = x.wordCount - 1; i >= 0; i--)
            {
                st[q + i + k] = divideBySmallWord(rem, st[x.words + i], w, out rem);
            }
            for (int i = k - 1; i >= 0; i--)
            {
                st[q + i] = divideBySmallWord(rem, 0, w, out rem);
            }
        }
        else
        {
            for (int i = x.wordCount - 1; i >= 0; i--)
            {
                st[q + i + k] = divide128By64(rem, st[x.words + i], w, out rem);
            }
            for (int i = k - 1; i >= 0; i--)
            {
                st[q + i] = divide128By64(rem, 0, w, out rem);
            }
        }
        MultiWordFloat z = normalizeIntoWords(st, r, n, q, lq, x.binaryExponent - 64L * k, x.negative);
        arenaReleaseToMark(ref a, m);
        return z;
    }

    /// <summary>divideFloatByPowerOfTen is divideFloatByWord(a, n, x, 10^k), k from 0 to 19,
    /// with reciprocal multiplies in place of the divides: the same quotient words.</summary>
    private static MultiWordFloat divideFloatByPowerOfTen(ref WordArena a, int n, MultiWordFloat x, int k)
    {
        if (x.wordCount == 0)
        {
            return zeroFloat();
        }
        int r = arenaTakeWords(ref a, n);
        int m = arenaCurrentMark(ref a);
        int kw = Math.Max(n - x.wordCount, 0) + 1;
        int lq = x.wordCount + kw;
        int q = arenaTakeWords(ref a, lq);
        Span<ulong> st = a.words;
        ulong rem = 0;
        for (int i = x.wordCount - 1; i >= 0; i--)
        {
            st[q + i + kw] = udiv128_pow10(rem, st[x.words + i], k, out rem);
        }
        for (int i = kw - 1; i >= 0; i--)
        {
            st[q + i] = udiv128_pow10(rem, 0, k, out rem);
        }
        MultiWordFloat z = normalizeIntoWords(st, r, n, q, lq, x.binaryExponent - 64L * kw, x.negative);
        arenaReleaseToMark(ref a, m);
        return z;
    }

    /// <summary>shiftWordsLeft (Go's shlWords) sets r, which is zero and long enough, to w
    /// (l words) * 2^s.</summary>
    private static void shiftWordsLeft(Span<ulong> st, int r, int w, int l, long s)
    {
        int ws = (int)(s / 64);
        int bs = (int)(s % 64);
        for (int i = 0; i < l; i++)
        {
            ulong wi = st[w + i];
            st[r + i + ws] |= wi << bs;
            if (bs != 0)
            {
                st[r + i + ws + 1] = wi >> (64 - bs);
            }
        }
    }

    /// <summary>cmpMagnitudes is Go's mpCmpAbs.</summary>
    private static int cmpMagnitudes(Span<ulong> st, MultiWordFloat x, MultiWordFloat y)
    {
        if (x.wordCount == 0 && y.wordCount == 0)
        {
            return 0;
        }
        if (x.wordCount == 0)
        {
            return -1;
        }
        if (y.wordCount == 0)
        {
            return 1;
        }
        if (binaryExponentAbove(x) != binaryExponentAbove(y))
        {
            return (binaryExponentAbove(x) < binaryExponentAbove(y)) ? -1 : 1;
        }
        int i = x.wordCount - 1, j = y.wordCount - 1;
        for (; i >= 0 && j >= 0; i--, j--)
        {
            ulong xw = st[x.words + i], yw = st[y.words + j];
            if (xw != yw)
            {
                return (xw < yw) ? -1 : 1;
            }
        }
        for (; i >= 0; i--)
        {
            if (st[x.words + i] != 0)
            {
                return 1;
            }
        }
        for (; j >= 0; j--)
        {
            if (st[y.words + j] != 0)
            {
                return -1;
            }
        }
        return 0;
    }

    /// <summary>addFloats is Go's mpAdd.</summary>
    private static MultiWordFloat addFloats(ref WordArena a, int n, MultiWordFloat x, MultiWordFloat y)
    {
        if (x.wordCount == 0)
        {
            return normalizeInArena(ref a, n, y);
        }
        if (y.wordCount == 0)
        {
            return normalizeInArena(ref a, n, x);
        }
        if (binaryExponentAbove(x) < binaryExponentAbove(y))
        {
            (x, y) = (y, x);
        }
        if (binaryExponentAbove(x) - binaryExponentAbove(y) > 64L * n + 64)
        {
            return normalizeInArena(ref a, n, x);
        }
        bool sub = x.negative != y.negative;
        if (sub && cmpMagnitudes(a.words, x, y) < 0)
        {
            (x, y) = (y, x);
        }
        int r = arenaTakeWords(ref a, n);
        int m = arenaCurrentMark(ref a);
        long e = Math.Min(x.binaryExponent, y.binaryExponent);
        long sx = x.binaryExponent - e, sy = y.binaryExponent - e;
        int l = (int)Math.Max(x.wordCount + sx / 64, y.wordCount + sy / 64) + 2;
        int p = arenaTakeZeroedWords(ref a, l);
        Span<ulong> st = a.words;
        shiftWordsLeft(st, p, x.words, x.wordCount, sx);
        int ws = (int)(sy / 64);
        int bs = (int)(sy % 64);
        ulong c = 0, low = 0;
        int t = p + ws;
        for (int i = 0; i < y.wordCount; i++)
        {
            ulong w = st[y.words + i];
            ulong v = (w << bs) | low;
            low = 0;
            if (bs != 0)
            {
                low = w >> (64 - bs);
            }
            st[t + i] = sub ? sub64(st[t + i], v, c, out c) : add64(st[t + i], v, c, out c);
        }
        for (int i = y.wordCount; (c | low) != 0; i++)
        {
            st[t + i] = sub ? sub64(st[t + i], low, c, out c) : add64(st[t + i], low, c, out c);
            low = 0;
        }
        MultiWordFloat z = normalizeIntoWords(st, r, n, p, l, e, x.negative);
        arenaReleaseToMark(ref a, m);
        return z;
    }

    /// <summary>subtractFloats is Go's mpSub.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat subtractFloats(ref WordArena a, int n, MultiWordFloat x, MultiWordFloat y)
    {
        return addFloats(ref a, n, x, negateFloat(y));
    }

    /// <summary>wordReciprocal (Go's reciprocal) returns floor((2^128-1)/d) - 2^64 for d with
    /// its top bit set: as in C, by Moller and Granlund's table seed and Newton steps, without
    /// the 128/64 divide.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong wordReciprocal(ulong d)
    {
        return ReciprocalDivMg.vReciprocal_64_64_mgNewton(d);
    }

    /// <summary>divideByReciprocal (Go's divRecip) returns the quotient and remainder of
    /// hi*2^64 + lo by d, whose top bit is set and whose reciprocal is inv, for hi &lt;
    /// d.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong divideByReciprocal(ulong hi, ulong lo, ulong d, ulong inv, out ulong rem)
    {
        ulong q = mul64(inv, hi, out ulong q0);
        q0 = add64(q0, lo, 0, out ulong c);
        q = add64(q, hi, c, out _);
        q++;
        ulong r = lo - q * d;
        if (r > q0)
        {
            q--;
            r += d;
        }
        if (r >= d)
        {
            q++;
            r -= d;
        }
        rem = r;
        return q;
    }

    /// <summary>divideWords (Go's divWords) sets q (lq words) to the quotient of the integer
    /// u (lu words) by v (nv words), whose top bit is set. The top word of u is zero, lq =
    /// lu - nv, and u is overwritten. q, u and v may be spans of the same store.</summary>
    private static void divideWords(Span<ulong> q, int lq, Span<ulong> u, ReadOnlySpan<ulong> v, int nv)
    {
        ulong inv = wordReciprocal(v[nv - 1]);
        if (nv == 1)
        {
            ulong r = 0;
            for (int i = lq - 1; i >= 0; i--)
            {
                q[i] = divideByReciprocal(r, u[i], v[0], inv, out r);
            }
            return;
        }
        ulong vn1 = v[nv - 1], vn2 = v[nv - 2];
        for (int j = lq - 1; j >= 0; j--)
        {
            ulong qhat = ~0UL;
            ulong ujn = u[j + nv];
            if (ujn < vn1)
            {
                qhat = divideByReciprocal(ujn, u[j + nv - 1], vn1, inv, out ulong rhat);
                for (;;)
                {
                    ulong hi = mul64(qhat, vn2, out ulong lo);
                    if (hi < rhat || (hi == rhat && lo <= u[j + nv - 2]))
                    {
                        break;
                    }
                    qhat--;
                    rhat += vn1;
                    if (rhat < vn1)
                    {
                        break;
                    }
                }
            }
            ulong borrow = 0, carry = 0;
            for (int i = 0; i < nv; i++)
            {
                ulong hi = mul64(qhat, v[i], out ulong lo);
                lo = add64(lo, carry, 0, out ulong c);
                carry = hi + c;
                u[j + i] = sub64(u[j + i], lo, borrow, out borrow);
            }
            u[j + nv] = sub64(u[j + nv], carry, borrow, out borrow);
            if (borrow != 0)
            {
                qhat--;
                ulong c = 0;
                for (int i = 0; i < nv; i++)
                {
                    u[j + i] = add64(u[j + i], v[i], c, out c);
                }
                u[j + nv] += c;
            }
            q[j] = qhat;
        }
    }

    /// <summary>divideFloats is Go's mpDiv.</summary>
    private static MultiWordFloat divideFloats(ref WordArena a, int n, MultiWordFloat x, MultiWordFloat y)
    {
        if (x.wordCount == 0)
        {
            return zeroFloat();
        }
        int r = arenaTakeWords(ref a, n);
        int m = arenaCurrentMark(ref a);
        int k = Math.Max(n + 1 + y.wordCount - x.wordCount, 0);
        int lu = k + x.wordCount + 1;
        int u = arenaTakeZeroedWords(ref a, lu);
        int lq = lu - y.wordCount;
        int q = arenaTakeWords(ref a, lq);
        Span<ulong> st = a.words;
        copyWords(st, u + k, x.words, x.wordCount);
        divideWords(st.Slice(q, lq), lq, st.Slice(u, lu), st.Slice(y.words, y.wordCount), y.wordCount);
        MultiWordFloat z = normalizeIntoWords(st, r, n, q, lq, x.binaryExponent - 64L * k - y.binaryExponent,
                                              x.negative != y.negative);
        arenaReleaseToMark(ref a, m);
        return z;
    }

    /// <summary>shiftWordStringLeft sets shifted to words shifted left by shift bits (shift
    /// &lt; 64), both of the same length, and returns the bits shifted out of the top word.
    /// The bits from the word below come from a shift by 64 - shift done in two steps, which
    /// gives 0 for shift 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong shiftWordStringLeft(Span<ulong> shifted, ReadOnlySpan<ulong> words, int shift)
    {
        ulong below = 0;
        for (int i = 0; i < words.Length; i++)
        {
            ulong w = words[i];
            shifted[i] = (w << shift) | ((below >> 1) >> (63 - shift));
            below = w;
        }
        return (below >> 1) >> (63 - shift);
    }

    /// <summary>The most words divideWordStrings takes in its dividend or its
    /// divisor.</summary>
    internal const int WORD_STRING_MAX_WORDS = 24;

    /// <summary>divideWordStrings sets quotient to floor(dividend / divisor), where both are
    /// unsigned integers stored as words, least significant first, and returns whether the
    /// remainder is nonzero. divisor's top word is not zero, divisorCount &lt;=
    /// dividendCount &lt;= WORD_STRING_MAX_WORDS, and quotient has room for dividendCount -
    /// divisorCount + 2 words, the top ones zero.</summary>
    internal static bool divideWordStrings(Span<ulong> quotient, ReadOnlySpan<ulong> dividend, int dividendCount,
                                           ReadOnlySpan<ulong> divisor, int divisorCount)
    {
        if (divisorCount == 1)
        {
            // One word: the reciprocal division (divideByReciprocal) on the divisor shifted
            // up to set its top bit, and the dividend shifted with it.
            int shift = leadingZeros64(divisor[0]);
            ulong normalized = divisor[0] << shift;
            ulong inverse = wordReciprocal(normalized);
            ulong remainder = (shift == 0) ? 0 : dividend[dividendCount - 1] >> (64 - shift);
            for (int i = dividendCount - 1; i >= 0; i--)
            {
                ulong below = (i > 0) ? dividend[i - 1] : 0;
                ulong word = (shift == 0) ? dividend[i] : ((dividend[i] << shift) | (below >> (64 - shift)));
                quotient[i] = divideByReciprocal(remainder, word, normalized, inverse, out remainder);
            }
            quotient[dividendCount] = 0;
            return remainder != 0;
        }
        // Knuth's algorithm D (divideWords) on the operands shifted so that the divisor's top
        // bit is set, with a zero word on top of the dividend.
        Span<ulong> shiftedDivisor = stackalloc ulong[WORD_STRING_MAX_WORDS];
        Span<ulong> shiftedDividend = stackalloc ulong[WORD_STRING_MAX_WORDS + 2];
        int sh = leadingZeros64(divisor[divisorCount - 1]);
        shiftWordStringLeft(shiftedDivisor.Slice(0, divisorCount), divisor.Slice(0, divisorCount), sh);
        shiftedDividend[dividendCount] =
            shiftWordStringLeft(shiftedDividend.Slice(0, dividendCount), dividend.Slice(0, dividendCount), sh);
        shiftedDividend[dividendCount + 1] = 0;
        int dividendWords = dividendCount + 2;
        divideWords(quotient, dividendWords - divisorCount, shiftedDividend, shiftedDivisor, divisorCount);
        for (int i = 0; i < divisorCount; i++)
        {
            if (shiftedDividend[i] != 0)
            {
                return true;
            }
        }
        return false;
    }

    // MARK: - 128-bit integers

    /// <summary>powerOfTen128 (Go's pow10U) returns 10^k, for k in [0, 38].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static UInt128 powerOfTen128(long k)
    {
        return new UInt128(p10hi((int)k), p10lo((int)k));
    }

    /// <summary>isOneUnsigned128 is Go's isOneU.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool isOneUnsigned128(UInt128 a)
    {
        return a == UInt128.One;
    }

    /// <summary>multiplyUnsigned128 (Go's mulU) returns a * b and whether it fits in 128
    /// bits (when it does not, the product is not used).</summary>
    private static UInt128 multiplyUnsigned128(UInt128 a, UInt128 b, out bool fits)
    {
        ulong ahi = (ulong)(a >> 64), alo = (ulong)a, bhi = (ulong)(b >> 64), blo = (ulong)b;
        if (ahi != 0 && bhi != 0)
        {
            fits = false;
            return UInt128.Zero;
        }
        ulong hi = mul64(alo, blo, out ulong lo);
        ulong h1 = mul64(ahi, blo, out ulong l1);
        ulong h2 = mul64(alo, bhi, out ulong l2);
        hi = add64(hi, l1, 0, out ulong c1);
        hi = add64(hi, l2, 0, out ulong c2);
        fits = (h1 | h2 | c1 | c2) == 0;
        return new UInt128(hi, lo);
    }

    /// <summary>divideUnsigned128ByWord (Go's divWordU) returns the quotient and remainder
    /// of a by d.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 divideUnsigned128ByWord(UInt128 a, ulong d, out ulong rem)
    {
        ulong ahi = (ulong)(a >> 64);
        ulong hi = ahi / d, r = ahi % d;
        ulong lo = divide128By64(r, (ulong)a, d, out rem);
        return new UInt128(hi, lo);
    }

    /// <summary>bitLengthUnsigned128 is Go's lenU.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int bitLengthUnsigned128(UInt128 a)
    {
        return 128 - (int)UInt128.LeadingZeroCount(a);
    }

    /// <summary>decimalDigitCount128 (Go's digitsU) returns the number of decimal digits of
    /// a, and 0 for zero.</summary>
    private static int decimalDigitCount128(UInt128 a)
    {
        int d = (bitLengthUnsigned128(a) * 1233) >> 12;
        if (d < 39 && a >= powerOfTen128(d))
        {
            d++;
        }
        return d;
    }

    /// <summary>stripTrailingZeros128 (Go's stripU) returns a nonzero a without its trailing
    /// decimal zeros, and how many there were.</summary>
    private static UInt128 stripTrailingZeros128(UInt128 a, out long n)
    {
        n = 0;
        while (((ulong)a & 1) == 0)
        {
            UInt128 q = divideUnsigned128ByWord(a, 10, out ulong r);
            if (r != 0)
            {
                break;
            }
            a = q;
            n++;
        }
        return a;
    }

    /// <summary>powerUnsigned128 (Go's powU) returns a^n and whether it fits in 128
    /// bits.</summary>
    private static UInt128 powerUnsigned128(UInt128 a, ulong n, out bool ok)
    {
        ulong l = (ulong)bitLengthUnsigned128(a);
        if (l > 1 && (n >= 128 || (l - 1) * n >= 128))
        {
            ok = false;
            return UInt128.Zero;
        }
        UInt128 r = UInt128.One;
        for (int i = bitLength64(n) - 1; i >= 0; i--)
        {
            r = multiplyUnsigned128(r, r, out bool fits);
            if (!fits)
            {
                ok = false;
                return r;
            }
            if (((n >> i) & 1) != 0)
            {
                r = multiplyUnsigned128(r, a, out fits);
                if (!fits)
                {
                    ok = false;
                    return r;
                }
            }
        }
        ok = true;
        return r;
    }

    // MARK: - Decimals

    /// <summary>farExp is an exponent beyond every format's range in either
    /// direction.</summary>
    private const long FAR_EXPONENT = 1L << 24;

    /// <summary>clampExponent is Go's clampExp.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long clampExponent(long e)
    {
        return Math.Clamp(e, -FAR_EXPONENT, FAR_EXPONENT);
    }

    /// <summary>multiplyExponent (Go's mulExp) returns e * n, limited to
    /// +-2*farExp.</summary>
    private static long multiplyExponent(long e, long n)
    {
        if (e == 0 || n == 0)
        {
            return 0;
        }
        if (n > FAR_EXPONENT || n < -FAR_EXPONENT)
        {
            if ((e < 0) != (n < 0))
            {
                return -2 * FAR_EXPONENT;
            }
            return 2 * FAR_EXPONENT;
        }
        return e * n;
    }

    private const int DECIMAL128_DIGITS = 34; // decimal128's digits

    private static UnpackedDecimal unpacked(UnpackedKind kind, bool negative, UInt128 coefficient, long exponent)
    {
        return new UnpackedDecimal(kind, negative, coefficient, exponent);
    }

    /// <summary>nanResult is Go's resNaN.</summary>
    private static UnroundedResult nanResult()
    {
        return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_NAN, false, 0, 0), false);
    }

    /// <summary>infinityResult is Go's resInf.</summary>
    private static UnroundedResult infinityResult(bool neg)
    {
        return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_INFINITY, neg, 0, 0), false);
    }

    /// <summary>zeroResult is Go's resZero.</summary>
    private static UnroundedResult zeroResult(bool neg, long e)
    {
        return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, neg, 0, clampExponent(e)), false);
    }

    /// <summary>oneResult is Go's resOne.</summary>
    private static UnroundedResult oneResult()
    {
        return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, false, 1, 0), false);
    }

    /// <summary>exactResult (Go's exact) returns the result for the exact value (-1)^neg * c
    /// * 10^e, written with the exponent nearest to pref that the precision allows.</summary>
    private static UnroundedResult exactResult(bool neg, UInt128 c, long e, long pref)
    {
        if (c == 0)
        {
            return zeroResult(neg, pref);
        }
        long k = Math.Min(e - pref, DECIMAL128_DIGITS - decimalDigitCount128(c));
        if (k > 0)
        {
            c = multiplyUnsigned128(c, powerOfTen128(k), out _);
            e -= k;
        }
        return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, neg, c, clampExponent(e)), false);
    }

    /// <summary>stripOperandTrailingZeros (Go's strip) returns x, finite and not zero, with
    /// no trailing zeros: its coefficient and exponent.</summary>
    private static UInt128 stripOperandTrailingZeros(UnpackedDecimal x, out long e)
    {
        UInt128 c = stripTrailingZeros128(x.coefficient, out long n);
        e = x.exponent + n;
        return c;
    }

    /// <summary>isExactlyOne is Go's isOne.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool isExactlyOne(UInt128 c, long e)
    {
        return isOneUnsigned128(c) && e == 0;
    }

    /// <summary>isBelowOne is Go's belowOne.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool isBelowOne(UInt128 c, long e)
    {
        return decimalDigitCount128(c) + e <= 0;
    }

    /// <summary>isZeroOperand is Go's decIsZero.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool isZeroOperand(UnpackedDecimal x)
    {
        return x.kind == UnpackedKind.UNPACKED_FINITE && x.coefficient == 0;
    }

    /// <summary>exactPower (Go's powExact) returns (c * 10^e)^n as N * 10^exp when that is a
    /// decimal of at most 38 digits; c has no trailing zeros and n is not 0. False
    /// otherwise.</summary>
    private static bool exactPower(UInt128 c, long e, long n, out UInt128 bigN, out long exp)
    {
        exp = multiplyExponent(e, n);
        bigN = c;
        if (isOneUnsigned128(c))
        {
            return true;
        }
        if (n < -127 || n > 127)
        {
            return false;
        }
        bool ok;
        if (n > 0)
        {
            bigN = powerUnsigned128(c, (ulong)n, out ok);
            return ok;
        }
        long m = -n;
        if ((c & (c - 1)) == 0)
        {
            // 1/2^a = 5^a / 10^a
            long a = (bitLengthUnsigned128(c) - 1) * m;
            if (a > 55)
            {
                return false;
            }
            bigN = powerUnsigned128(5, (ulong)a, out ok);
            exp -= a;
            return ok;
        }
        // 1/5^b = 2^b / 10^b
        long b = 0;
        for (;;)
        {
            UInt128 q = divideUnsigned128ByWord(c, 5, out ulong r);
            if (r != 0)
            {
                break;
            }
            c = q;
            b++;
        }
        if (!isOneUnsigned128(c) || b * m > 127)
        {
            return false;
        }
        b *= m;
        exp -= b;
        bigN = UInt128.One << (int)b;
        return true;
    }

    /// <summary>onePlusOperand (Go's onePlus) returns 1 + x as c * 10^e with c below 10^38
    /// and no trailing zeros, if it can be written so (ok); it returns x stripped when it
    /// cannot. x is finite, not zero and above -1.</summary>
    private static UInt128 onePlusOperand(UnpackedDecimal x, out long eOut, out bool ok)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        eOut = e;
        ok = false;
        if (e >= 0)
        {
            if (x.negative || e > 37)
            {
                return c;
            }
            UInt128 v0 = multiplyUnsigned128(c, powerOfTen128(e), out bool fits);
            if (!fits || v0 >= powerOfTen128(38))
            {
                return c;
            }
            UInt128 v = stripTrailingZeros128(v0 + 1, out long nz);
            eOut = nz;
            ok = v < powerOfTen128(38);
            return v;
        }
        if (-e > 37)
        {
            return c;
        }
        UInt128 one = powerOfTen128(-e);
        UInt128 s = stripTrailingZeros128(x.negative ? one - c : one + c, out long n);
        eOut = e + n;
        ok = true;
        return s;
    }

    // MARK: - Constants

    private const long LN2_BINARY_EXPONENT = -576;
    private const long LN10_BINARY_EXPONENT = -574;
    private const int LOG_CONSTANT_WORDS = 9;
    private const long MAX_POWER_OF_TEN_RECIPROCAL = 38;

    /// <summary>powerOfTenReciprocal returns the first 192 bits of 10^-k, for k in [1,
    /// 38].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat powerOfTenReciprocal(ref WordArena a, long k)
    {
        return constantFloat(ref a,
                             POWER_OF_TEN_RECIPROCALS.Slice((int)(k - 1) * POWER_OF_TEN_RECIPROCALS_ROW_WORDS,
                                                            POWER_OF_TEN_RECIPROCALS_ROW_WORDS),
                             -(bitLengthUnsigned128(powerOfTen128(k)) + 191));
    }

    // MARK: - Powers of ten

    /// <summary>powerOfTenFloat is Go's mpPow10.</summary>
    private static MultiWordFloat powerOfTenFloat(ref WordArena a, int n, long e)
    {
        ulong u = unsignedAbs(e);
        int m0 = arenaCurrentMark(ref a);
        if (u < 20)
        {
            if (e < 0)
            {
                MultiWordFloat one = floatFromWord(ref a, n, 1);
                MultiWordFloat q = divideFloatByPowerOfTen(ref a, n, one, (int)u);
                return arenaReleaseKeeping(ref a, m0, q);
            }
            return floatFromWord(ref a, n, p10lo((int)u));
        }
        int slot = arenaTakeWords(ref a, n + 1);
        MultiWordFloat r = oneIntoWords(a.words, slot, n + 1);
        MultiWordFloat p = floatFromWord(ref a, n + 1, 10);
        for (int i = bitLength64(u) - 1; i >= 0; i--)
        {
            int m = arenaCurrentMark(ref a);
            MultiWordFloat t = multiplyFloats(ref a, n + 1, r, r);
            if (((u >> i) & 1) != 0)
            {
                t = multiplyFloats(ref a, n + 1, t, p);
            }
            r = copyIntoSlot(a.words, slot, t);
            arenaReleaseToMark(ref a, m);
        }
        if (e < 0)
        {
            MultiWordFloat one = floatFromWord(ref a, n + 1, 1);
            MultiWordFloat q = divideFloats(ref a, n, one, r);
            return arenaReleaseKeeping(ref a, m0, q);
        }
        r.negative = false;
        MultiWordFloat z = normalizeInArena(ref a, n, r);
        return arenaReleaseKeeping(ref a, m0, z);
    }

    private const long MAX_EXACT_POWER_OF_TEN = 76;

    /// <summary>exactPowerOfTenFloat is Go's mpPow10Exact.</summary>
    private static MultiWordFloat exactPowerOfTenFloat(ref WordArena a, long k)
    {
        if (k <= 38)
        {
            UInt128 p = powerOfTen128(k);
            if ((p >> 64) == 0)
            {
                return floatFromWord(ref a, 1, (ulong)p);
            }
            return floatFromUnsigned128(ref a, 2, p);
        }
        UInt128 x = powerOfTen128(38);
        UInt128 y = powerOfTen128(k - 38);
        ulong xlo = (ulong)x, xhi = (ulong)(x >> 64), ylo = (ulong)y, yhi = (ulong)(y >> 64);
        ulong c, hi, lo;
        ulong w1 = mul64(xlo, ylo, out ulong w0);
        hi = mul64(xhi, ylo, out lo);
        w1 = add64(w1, lo, 0, out c);
        ulong w2 = hi + c;
        hi = mul64(xlo, yhi, out lo);
        w1 = add64(w1, lo, 0, out c);
        w2 = add64(w2, hi, c, out c);
        ulong w3 = c;
        hi = mul64(xhi, yhi, out lo);
        w2 = add64(w2, lo, 0, out c);
        w3 += hi + c;
        int l = (w3 != 0) ? 4 : (w2 != 0) ? 3 : (w1 != 0) ? 2 : 1;
        // The words in the store, then normalized in place (each word is read before the one
        // above it is written, from the top down).
        int t = arenaTakeWords(ref a, l);
        Span<ulong> st = a.words;
        st[t] = w0;
        if (l > 1) { st[t + 1] = w1; }
        if (l > 2) { st[t + 2] = w2; }
        if (l > 3) { st[t + 3] = w3; }
        int lz = leadingZeros64(st[t + l - 1]);
        if (lz != 0)
        {
            for (int i = l - 1; i >= 0; i--)
            {
                ulong below = (i > 0) ? st[t + i - 1] : 0;
                st[t + i] = (st[t + i] << lz) | (below >> (64 - lz));
            }
        }
        return new MultiWordFloat(t, l, -lz, false);
    }

    /// <summary>floatFromDecimal (Go's mpDec) returns (-1)^neg * c * 10^e to within four
    /// units in the last of n words.</summary>
    private static MultiWordFloat floatFromDecimal(ref WordArena a, int n, bool neg, UInt128 c, long e)
    {
        if (e < 0 && -e <= MAX_POWER_OF_TEN_RECIPROCAL && n == 3)
        {
            // The C puts c in a store of its own; here it takes three words of the arena,
            // which the caller's release gives back.
            MultiWordFloat cf = floatFromUnsigned128(ref a, n, c);
            MultiWordFloat rp = powerOfTenReciprocal(ref a, -e);
            MultiWordFloat product = multiplyFloats(ref a, n, cf, rp);
            product.negative = neg;
            return product;
        }
        int m = arenaCurrentMark(ref a);
        MultiWordFloat v = floatFromUnsigned128(ref a, n, c);
        if (e > 0 && e < 20)
        {
            v = multiplyFloatByWord(ref a, n, v, p10lo((int)e));
        }
        else if (e < 0 && -e < 20)
        {
            v = divideFloatByPowerOfTen(ref a, n, v, (int)-e);
        }
        else if (e > 0 && e <= MAX_EXACT_POWER_OF_TEN)
        {
            MultiWordFloat p = exactPowerOfTenFloat(ref a, e);
            v = multiplyFloats(ref a, n, v, p);
        }
        else if (e < 0 && -e <= MAX_EXACT_POWER_OF_TEN)
        {
            MultiWordFloat p = exactPowerOfTenFloat(ref a, -e);
            v = divideFloats(ref a, n, v, p);
        }
        else if (e != 0)
        {
            MultiWordFloat p = powerOfTenFloat(ref a, n, e);
            v = multiplyFloats(ref a, n, v, p);
        }
        v.negative = neg;
        return arenaReleaseKeeping(ref a, m, v);
    }

    /// <summary>scaleByPowerOfTen (Go's mpScale10) returns v * 10^-q to within four units
    /// in the last of n words.</summary>
    private static MultiWordFloat scaleByPowerOfTen(ref WordArena a, int n, MultiWordFloat v, long q)
    {
        if (q == 0)
        {
            return normalizeInArena(ref a, n, v);
        }
        if (q > 0 && q <= MAX_POWER_OF_TEN_RECIPROCAL && n == 3)
        {
            MultiWordFloat rp = powerOfTenReciprocal(ref a, q);
            return multiplyFloats(ref a, n, v, rp);
        }
        if (q >= -MAX_EXACT_POWER_OF_TEN && q <= MAX_EXACT_POWER_OF_TEN)
        {
            // The C puts the exact power in a store of its own; here it takes words of the
            // arena, which the caller's release gives back.
            if (q < 0)
            {
                MultiWordFloat pn = exactPowerOfTenFloat(ref a, -q);
                return multiplyFloats(ref a, n, v, pn);
            }
            MultiWordFloat pp = exactPowerOfTenFloat(ref a, q);
            return divideFloats(ref a, n, v, pp);
        }
        int m = arenaCurrentMark(ref a);
        MultiWordFloat p = powerOfTenFloat(ref a, n, -q);
        MultiWordFloat z = multiplyFloats(ref a, n, v, p);
        return arenaReleaseKeeping(ref a, m, z);
    }

    // MARK: - Powers, logarithms, the exponential

    /// <summary>The outcomes of an evaluation (Go's ev* constants).</summary>
    private enum EvaluationOutcome
    {
        EVALUATION_VALUE,
        EVALUATION_JUST_ABOVE,
        EVALUATION_JUST_BELOW,
        EVALUATION_OVERFLOW,
        EVALUATION_UNDERFLOW,
    }

    private const long MAX_POWER_BY_SQUARING = 1L << 20;

    /// <summary>integerPower (Go's mpPowInt) returns b^k for a positive b and |k| &lt;= 2^20,
    /// by repeated squaring.</summary>
    private static MultiWordFloat integerPower(ref WordArena a, int n, MultiWordFloat b, long k,
                                               out EvaluationOutcome ev)
    {
        ulong u = unsignedAbs(k);
        bool huge = false, tiny = false;
        long t = binaryExponentAbove(b);
        if (t > 1)
        {
            huge = u * (ulong)(t - 1) > (1UL << 24);
        }
        else if (t < 0)
        {
            tiny = u * (ulong)(-t) > (1UL << 24);
        }
        if ((huge && k > 0) || (tiny && k < 0))
        {
            ev = EvaluationOutcome.EVALUATION_OVERFLOW;
            return zeroFloat();
        }
        if (huge || tiny)
        {
            ev = EvaluationOutcome.EVALUATION_UNDERFLOW;
            return zeroFloat();
        }
        ev = EvaluationOutcome.EVALUATION_VALUE;
        int m0 = arenaCurrentMark(ref a);
        int slot = arenaTakeWords(ref a, n);
        if (u == 0)
        {
            return oneIntoWords(a.words, slot, n);
        }
        MultiWordFloat r;
        if (n == 3 && b.wordCount == 3)
        {
            Span<ulong> st = a.words;
            ThreeWords bw = new ThreeWords(st[b.words], st[b.words + 1], st[b.words + 2]);
            long exp = powerOfThreeWords(out ThreeWords rw, in bw, b.binaryExponent, u);
            st[slot] = rw.w0;
            st[slot + 1] = rw.w1;
            st[slot + 2] = rw.w2;
            r = new MultiWordFloat(slot, 3, exp, false);
        }
        else
        {
            r = normalizeIntoWords(a.words, slot, n, b.words, b.wordCount, b.binaryExponent, b.negative);
            for (int i = bitLength64(u) - 2; i >= 0 && !a.overflowed; i--)
            {
                int m = arenaCurrentMark(ref a);
                MultiWordFloat tt = multiplyFloats(ref a, n, r, r);
                if (((u >> i) & 1) != 0)
                {
                    tt = multiplyFloats(ref a, n, tt, b);
                }
                r = copyIntoSlot(a.words, slot, tt);
                arenaReleaseToMark(ref a, m);
            }
        }
        if (k < 0)
        {
            MultiWordFloat one = floatFromWord(ref a, n, 1);
            r = divideFloats(ref a, n, one, r);
        }
        return arenaReleaseKeeping(ref a, m0, r);
    }

    /// <summary>seriesTermWords is Go's termWords.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int seriesTermWords(int n, long top)
    {
        return (int)Math.Clamp((64L * n + top + 8 + bitLength64((ulong)n) + 63) / 64, 1L, (long)n);
    }

    /// <summary>truncateToTopWords (Go's mpTop) returns x truncated to its first k words, if
    /// it has more.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat truncateToTopWords(MultiWordFloat x, int k)
    {
        if (x.wordCount > k)
        {
            int d = x.wordCount - k;
            x.words += d;
            x.wordCount = k;
            x.binaryExponent += 64L * d;
        }
        return x;
    }

    /// <summary>multiplyFloatByInteger is Go's mpMulInt.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MultiWordFloat multiplyFloatByInteger(ref WordArena a, int n, MultiWordFloat x, long k)
    {
        if (k < 0)
        {
            return negateFloat(multiplyFloatByWord(ref a, n, x, unsignedAbs(k)));
        }
        return multiplyFloatByWord(ref a, n, x, (ulong)k);
    }

    /// <summary>twiceAtanh (Go's mpAtanh2) returns 2 atanh(z) = ln((1+z)/(1-z)), for |z|
    /// &lt;= 1/2.</summary>
    private static MultiWordFloat twiceAtanh(ref WordArena a, int n, MultiWordFloat z)
    {
        if (z.wordCount == 0)
        {
            return zeroFloat();
        }
        int m0 = arenaCurrentMark(ref a);
        MultiWordFloat w = multiplyFloats(ref a, n, z, z);
        int sumSlot = arenaTakeWords(ref a, n);
        int pSlot = arenaTakeWords(ref a, n);
        MultiWordFloat sum = oneIntoWords(a.words, sumSlot, n);
        MultiWordFloat p = copyIntoSlot(a.words, pSlot, sum);
        for (ulong k = 3; !a.overflowed; k += 2)
        {
            int m = arenaCurrentMark(ref a);
            int nk = seriesTermWords(n, binaryExponentAbove(p) + binaryExponentAbove(w));
            MultiWordFloat pw = multiplyFloats(ref a, nk, truncateToTopWords(p, nk), truncateToTopWords(w, nk));
            p = copyIntoSlot(a.words, pSlot, pw);
            if (p.wordCount == 0 || binaryExponentAbove(p) < -(64L * n + 2))
            {
                break;
            }
            MultiWordFloat term = divideFloatByWord(ref a, nk, p, k);
            MultiWordFloat s = addFloats(ref a, n, sum, term);
            sum = copyIntoSlot(a.words, sumSlot, s);
            arenaReleaseToMark(ref a, m);
        }
        MultiWordFloat zs = multiplyFloats(ref a, n, z, sum);
        return arenaReleaseKeeping(ref a, m0, scaleByPowerOfTwo(zs, 1));
    }

    /// <summary>ln2BySeries is Go's mpLn2Series.</summary>
    private static MultiWordFloat ln2BySeries(ref WordArena a, int n)
    {
        int m = arenaCurrentMark(ref a);
        MultiWordFloat one = floatFromWord(ref a, n, 1);
        MultiWordFloat third = divideFloatByWord(ref a, n, one, 3);
        MultiWordFloat r = twiceAtanh(ref a, n, third);
        return arenaReleaseKeeping(ref a, m, r);
    }

    /// <summary>ln2Float is Go's mpLn2.</summary>
    private static MultiWordFloat ln2Float(ref WordArena a, int n)
    {
        if (n <= LOG_CONSTANT_WORDS)
        {
            int d = LOG_CONSTANT_WORDS - n;
            return constantFloat(ref a, MULTI_PRECISION_LN2_WORDS.Slice(d), LN2_BINARY_EXPONENT + 64L * d);
        }
        return ln2BySeries(ref a, n);
    }

    /// <summary>ln10Float is Go's mpLn10.</summary>
    private static MultiWordFloat ln10Float(ref WordArena a, int n)
    {
        if (n <= LOG_CONSTANT_WORDS)
        {
            int d = LOG_CONSTANT_WORDS - n;
            return constantFloat(ref a, MULTI_PRECISION_LN10_WORDS.Slice(d), LN10_BINARY_EXPONENT + 64L * d);
        }
        int m = arenaCurrentMark(ref a);
        MultiWordFloat ln2 = ln2BySeries(ref a, n);
        MultiWordFloat threeLn2 = multiplyFloatByWord(ref a, n, ln2, 3);
        MultiWordFloat one = floatFromWord(ref a, n, 1);
        MultiWordFloat ninth = divideFloatByWord(ref a, n, one, 9);
        MultiWordFloat atanh = twiceAtanh(ref a, n, ninth);
        MultiWordFloat r = addFloats(ref a, n, threeLn2, atanh);
        return arenaReleaseKeeping(ref a, m, r);
    }

    /// <summary>The top word of c normalized (its top bit set): floatFromUnsigned128(1, c)'s
    /// word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong topWordOf(UInt128 c)
    {
        if (c == 0)
        {
            return 0;
        }
        int lz = (int)UInt128.LeadingZeroCount(c);
        return (ulong)((c << lz) >> 64);
    }

    /// <summary>Whether a * b >= c * d for words a, b, c, d: Go's mulWordU products
    /// compared.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool productAtLeast(ulong a, ulong b, ulong c, ulong d)
    {
        ulong h1 = mul64(a, b, out ulong l1);
        ulong h2 = mul64(c, d, out ulong l2);
        return h1 > h2 || (h1 == h2 && l1 >= l2);
    }

    /// <summary>naturalLog (Go's mpLn) returns ln(c * 10^e), for 0 &lt; c &lt; 10^38. The
    /// value must not be 1.</summary>
    private static MultiWordFloat naturalLog(ref WordArena a, int n, UInt128 c, long e)
    {
        long d = decimalDigitCount128(c) - 1;
        UInt128 p = powerOfTen128(d);
        if (c >= p + p + p)
        {
            d++;
        }
        p = powerOfTen128(d);
        long b = bitLengthUnsigned128(c) - bitLengthUnsigned128(p);
        int m0 = arenaCurrentMark(ref a);
        // The C takes these words from one-word floats in the arena.
        ulong tc = topWordOf(c);
        ulong tp = topWordOf(p);
        if (productAtLeast(tc, 70, tp, 99))
        {
            b++;
        }
        else if (!productAtLeast(tc, 99, tp, 70))
        {
            b--;
        }
        MultiWordFloat num = floatFromUnsigned128(ref a, n, c);
        MultiWordFloat den = floatFromUnsigned128(ref a, n, p);
        if (b < 0)
        {
            num = scaleByPowerOfTwo(num, -b);
        }
        else
        {
            den = scaleByPowerOfTwo(den, b);
        }
        MultiWordFloat difference = subtractFloats(ref a, n, num, den);
        MultiWordFloat total = addFloats(ref a, n, num, den);
        MultiWordFloat z = divideFloats(ref a, n, difference, total);
        MultiWordFloat v = twiceAtanh(ref a, n, z);
        if (b != 0)
        {
            MultiWordFloat ln2 = ln2Float(ref a, n);
            MultiWordFloat term = multiplyFloatByInteger(ref a, n, ln2, b);
            v = addFloats(ref a, n, v, term);
        }
        if (e + d != 0)
        {
            MultiWordFloat ln10 = ln10Float(ref a, n);
            MultiWordFloat term = multiplyFloatByInteger(ref a, n, ln10, e + d);
            v = addFloats(ref a, n, v, term);
        }
        return arenaReleaseKeeping(ref a, m0, v);
    }

    /// <summary>naturalLogOnePlus (Go's mpLn1p) returns ln(1+x) for a finite x above -1 and
    /// not zero.</summary>
    private static MultiWordFloat naturalLogOnePlus(ref WordArena a, int n, UnpackedDecimal x)
    {
        UInt128 bc = onePlusOperand(x, out long be, out bool bok);
        if (bok)
        {
            return naturalLog(ref a, n, bc, be);
        }
        int m = arenaCurrentMark(ref a);
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        MultiWordFloat xf = floatFromDecimal(ref a, n, x.negative, c, e);
        MultiWordFloat two = floatFromWord(ref a, n, 2);
        if (e < 0)
        {
            MultiWordFloat denominator = addFloats(ref a, n, two, xf);
            MultiWordFloat z = divideFloats(ref a, n, xf, denominator);
            MultiWordFloat r = twiceAtanh(ref a, n, z);
            return arenaReleaseKeeping(ref a, m, r);
        }
        MultiWordFloat one = floatFromWord(ref a, n, 1);
        MultiWordFloat inv = divideFloats(ref a, n, one, xf);
        MultiWordFloat lnx = naturalLog(ref a, n, c, e);
        MultiWordFloat denominator2 = addFloats(ref a, n, two, inv);
        MultiWordFloat z2 = divideFloats(ref a, n, inv, denominator2);
        MultiWordFloat atanh = twiceAtanh(ref a, n, z2);
        MultiWordFloat sum = addFloats(ref a, n, lnx, atanh);
        return arenaReleaseKeeping(ref a, m, sum);
    }

    /// <summary>wordAtBit returns the 64 bits of x's words from bit p up.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong wordAtBit(Span<ulong> st, MultiWordFloat x, long p)
    {
        long i = p >> 6;
        int s = (int)(p & 63);
        ulong w = 0;
        if (i >= 0 && i < x.wordCount)
        {
            w = st[x.words + (int)i] >> s;
        }
        if (s != 0 && i + 1 >= 0 && i + 1 < x.wordCount)
        {
            w |= st[x.words + (int)i + 1] << (64 - s);
        }
        return w;
    }

    /// <summary>integerPartAndNearness (Go's mpFloor) returns the integer part of |x| as a
    /// 128-bit integer; near reports that the fraction is within 2^guard units of x's last
    /// bit of 0 or of 1. False if the integer part does not fit or x has too few fraction
    /// bits.</summary>
    private static bool integerPartAndNearness(Span<ulong> st, MultiWordFloat x, long guardBits, out UInt128 part,
                                               out bool near)
    {
        part = 0;
        near = false;
        long fracBits = -x.binaryExponent;
        if (x.wordCount == 0 || fracBits < guardBits + 2 || binaryExponentAbove(x) > 128)
        {
            return false;
        }
        bool zeros = true, ones = true;
        for (long p = guardBits; p < fracBits; p += 64)
        {
            ulong w = wordAtBit(st, x, p);
            long k = fracBits - p;
            if (k < 64)
            {
                w |= ~0UL << (int)k;
                if (w != ~0UL)
                {
                    ones = false;
                }
                w &= ~(~0UL << (int)k);
                if (w != 0)
                {
                    zeros = false;
                }
                break;
            }
            if (w != 0)
            {
                zeros = false;
            }
            if (w != ~0UL)
            {
                ones = false;
            }
        }
        part = new UInt128(wordAtBit(st, x, fracBits + 64), wordAtBit(st, x, fracBits));
        near = zeros || ones;
        return true;
    }

    /// <summary>exponentialOfSmall is Go's mpExpSmall.</summary>
    private static MultiWordFloat exponentialOfSmall(ref WordArena a, int n, MultiWordFloat rIn)
    {
        const int j = 12;
        int m0 = arenaCurrentMark(ref a);
        int sumSlot = arenaTakeWords(ref a, n);
        int termSlot = arenaTakeWords(ref a, n);
        MultiWordFloat sum = oneIntoWords(a.words, sumSlot, n);
        if (rIn.wordCount != 0)
        {
            MultiWordFloat r = scaleByPowerOfTwo(rIn, -j);
            int m = arenaCurrentMark(ref a);
            MultiWordFloat s = addFloats(ref a, n, sum, r);
            sum = copyIntoSlot(a.words, sumSlot, s);
            arenaReleaseToMark(ref a, m);
            MultiWordFloat term = r;
            for (ulong i = 2; !a.overflowed; i++)
            {
                m = arenaCurrentMark(ref a);
                int ni = seriesTermWords(n, binaryExponentAbove(term) + binaryExponentAbove(r));
                MultiWordFloat product =
                    multiplyFloats(ref a, ni, truncateToTopWords(term, ni), truncateToTopWords(r, ni));
                MultiWordFloat q = divideFloatByWord(ref a, ni, product, i);
                term = copyIntoSlot(a.words, termSlot, q);
                if (term.wordCount == 0 || binaryExponentAbove(term) < -(64L * n + 2))
                {
                    break;
                }
                s = addFloats(ref a, n, sum, term);
                sum = copyIntoSlot(a.words, sumSlot, s);
                arenaReleaseToMark(ref a, m);
            }
        }
        for (int i = 0; i < j; i++)
        {
            int m = arenaCurrentMark(ref a);
            MultiWordFloat s = multiplyFloats(ref a, n, sum, sum);
            sum = copyIntoSlot(a.words, sumSlot, s);
            arenaReleaseToMark(ref a, m);
        }
        return arenaReleaseKeeping(ref a, m0, sum);
    }

    /// <summary>The one-word float 1/2, the C's static {1 &lt;&lt; 63} at exponent -64.</summary>
    private static ReadOnlySpan<ulong> HALF_WORDS => [1UL << 63];

    /// <summary>exponential (Go's mpExp) returns e^t, t not zero.</summary>
    private static MultiWordFloat exponential(ref WordArena a, int n, MultiWordFloat t, out EvaluationOutcome ev)
    {
        ev = EvaluationOutcome.EVALUATION_VALUE;
        if (binaryExponentAbove(t) > 15)
        {
            ev = t.negative ? EvaluationOutcome.EVALUATION_UNDERFLOW : EvaluationOutcome.EVALUATION_OVERFLOW;
            return zeroFloat();
        }
        if (binaryExponentAbove(t) < -(64L * n - 50))
        {
            ev = t.negative ? EvaluationOutcome.EVALUATION_JUST_BELOW : EvaluationOutcome.EVALUATION_JUST_ABOVE;
            return zeroFloat();
        }
        if (binaryExponentAbove(t) < -1)
        {
            return exponentialOfSmall(ref a, n, t);
        }
        int m = arenaCurrentMark(ref a);
        MultiWordFloat ln2 = ln2Float(ref a, n + 1);
        MultiWordFloat quotient = divideFloats(ref a, 2, t, ln2);
        MultiWordFloat half = constantFloat(ref a, HALF_WORDS, -64);
        half.negative = t.negative;
        MultiWordFloat rounded = addFloats(ref a, 2, quotient, half);
        integerPartAndNearness(a.words, rounded, 0, out UInt128 part, out _);
        long k = (long)(ulong)part;
        if (t.negative)
        {
            k = -k;
        }
        MultiWordFloat kLn2 = multiplyFloatByInteger(ref a, n + 1, ln2, k);
        MultiWordFloat r = subtractFloats(ref a, n + 1, t, kLn2);
        MultiWordFloat rn = normalizeInArena(ref a, n, r);
        MultiWordFloat ex = exponentialOfSmall(ref a, n, rn);
        return arenaReleaseKeeping(ref a, m, scaleByPowerOfTwo(ex, k));
    }

    // MARK: - The digits

    private const long GUARD_BITS = 44;
    private const long LOG10_TWO = 330_985_980_541; // log10(2) * 2^40, truncated

    /// <summary>leadingDecimalDigits (Go's mpDigits) returns the first k digits of v, which
    /// is positive: c with 10^(k-1) &lt;= c &lt; 10^k and c &lt;= v/10^q &lt; c+1. ok is
    /// false if an error of up to 2^GUARD_BITS units in the last place of v could change
    /// c.</summary>
    private static UInt128 leadingDecimalDigits(ref WordArena a, int n, MultiWordFloat v, long k, out long qOut,
                                                out bool ok)
    {
        long q = (((binaryExponentAbove(v) - 1) * LOG10_TWO) >> 40) - (k - 1);
        UInt128 c = 0;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            int m = arenaCurrentMark(ref a);
            MultiWordFloat s = scaleByPowerOfTen(ref a, n, v, q);
            bool fits = integerPartAndNearness(a.words, s, GUARD_BITS, out UInt128 part, out bool near);
            arenaReleaseToMark(ref a, m);
            c = fits ? part : 0;
            if (fits && c < powerOfTen128(k) && c >= powerOfTen128(k - 1))
            {
                qOut = q;
                ok = !near;
                return c;
            }
            if (fits && c < powerOfTen128(k))
            {
                q--;
            }
            else
            {
                q++;
            }
        }
        qOut = q;
        ok = false;
        return c;
    }

    // MARK: - Evaluation

    private enum EvaluationKind
    {
        EVALUATE_POWER_BY_SQUARING,
        EVALUATE_COMPOUND_OF_HUGE,
        EVALUATE_POWER_BY_LOG,
        EVALUATE_COMPOUND_BY_LOG,
        EVALUATE_EXP,         // Go's evalExp: e^(+-c * 10^e)
        EVALUATE_LOG,         // Go's evalLog: |ln(c * 10^e)|
        EVALUATE_LOG10,       // Go's evalLog10: |log10(c * 10^e)|
        EVALUATE_ROOTN,       // Go's evalRootn: the nth root of c * 10^e
        EVALUATE_POW,         // Go's evalPow: (c * 10^e)^(+-c2 * 10^e2)
        EVALUATE_EXP10,       // not in Go: 10^(+-c * 10^e), as e^(x ln 10)
        EVALUATE_LOG_ONE_PLUS,  // not in Go: |ln(1 + x)|, |log2(1 + x)| or |log10(1 + x)|
        EVALUATE_EXP_MINUS_ONE, // not in Go: |e^x - 1|, |2^x - 1| or |10^x - 1|
        EVALUATE_EXP2,        // Go's evalExp with base 2: 2^(+-c * 10^e), as e^(x ln 2)
        EVALUATE_LOG2,        // Go's evalLog2: |log2(c * 10^e)|
    }

    private static readonly UnpackedDecimal NO_NEAR = new UnpackedDecimal(UnpackedKind.UNPACKED_FINITE, false, 0, 0);

    /// <summary>A value for evaluateWithRisingPrecision to compute (Go's eval).</summary>
    private struct Evaluation
    {
        internal EvaluationKind kind;
        internal UInt128 baseCoefficient;           // the base of a power, the operand of exp, log or rootn:
        internal long baseExponent;                 // baseCoefficient * 10^baseExponent, without trailing zeros
        internal long power;                        // the count of a power or a root
        internal UnpackedDecimal compoundOperand;   // the operand of a compound or of ln(1 + x)
        internal long farBit;                       // EVALUATE_COMPOUND_OF_HUGE (Go's evalCompoundFar): 2|n|/x is below 2^farBit
        internal bool farExact;                     // EVALUATE_COMPOUND_OF_HUGE: x^n is a short decimal
        internal bool negative;                     // the sign of exp's argument or of pow's y
        internal UInt128 exponentCoefficient;       // pow's |y| = exponentCoefficient * 10^exponentExponent
        internal long exponentExponent;
        internal long logBase;                      // EVALUATE_LOG_ONE_PLUS and EVALUATE_EXP_MINUS_ONE: 0 (e), 2 or 10
        internal long operandBitsAbove;             // EVALUATE_LOG_ONE_PLUS, EVALUATE_EXP_MINUS_ONE: |x| < 2^operandBitsAbove
        internal long tenPower;                     // EVALUATE_LOG_ONE_PLUS, base 10: k > 0 when x = 10^k, else 0

        internal Evaluation(EvaluationKind kind)
        {
            this = default;
            this.kind = kind;
            compoundOperand = NO_NEAR;
        }
    }

    /// <summary>approximateFloat returns x as a double, from its top word: within a part in
    /// 2^52.</summary>
    private static double approximateFloat(Span<ulong> st, MultiWordFloat x)
    {
        if (x.wordCount == 0)
        {
            return 0.0;
        }
        double v = Math.ScaleB((double)st[x.words + x.wordCount - 1],
                               (int)(x.binaryExponent + 64L * (x.wordCount - 1)));
        return x.negative ? -v : v;
    }

    /// <summary>expMinusOneValue returns |b^x - 1| (b is e, 2 or 10, by logBase) for the
    /// decimal x = (-1)^neg * c * 10^e, to within a relative 2^-(64n-30), or reports the
    /// outcomes that are not a value. The subtraction loses as many bits as |b^x - 1| is
    /// below b^x, and |x| is at least 2^-(64n-50) here, so the exponential runs at up to n +
    /// 1 more words.</summary>
    private static MultiWordFloat expMinusOneValue(ref WordArena a, int n, in Evaluation v, out EvaluationOutcome ev)
    {
        ev = EvaluationOutcome.EVALUATION_VALUE;
        MultiWordFloat t = floatFromDecimal(ref a, n, v.negative, v.baseCoefficient, v.baseExponent);
        if (v.logBase == 10)
        {
            MultiWordFloat ln10 = ln10Float(ref a, n);
            t = multiplyFloats(ref a, n, t, ln10);
        }
        else if (v.logBase == 2)
        {
            MultiWordFloat ln2 = ln2Float(ref a, n);
            t = multiplyFloats(ref a, n, t, ln2);
        }
        long top = binaryExponentAbove(t);
        if (top > 15)
        {
            if (t.negative)
            {
                // b^x < 2^-40000: 1 less a little
                ev = EvaluationOutcome.EVALUATION_JUST_BELOW;
                return zeroFloat();
            }
            ev = EvaluationOutcome.EVALUATION_OVERFLOW;
            return zeroFloat();
        }
        if (t.negative && -approximateFloat(a.words, t) > 0.6932 * (64 * n - 50) + 1.0)
        {
            // b^x = e^t is below 2^-(64n-50): |b^x - 1| is 1 less a little.
            ev = EvaluationOutcome.EVALUATION_JUST_BELOW;
            return zeroFloat();
        }
        if (top < -(64L * n - 31))
        {
            // e^t - 1 = t (1 + t/2 + ...): t is within a relative 2^-(64n-31) of it (only
            // 2^x - 1 and 10^x - 1 come here; a tiny e^x - 1 is reported as x and a bit).
            t.negative = false;
            return t;
        }
        int m = n + ((top < 0) ? (int)((-top + 2 + 63) / 64) : 0);
        if (m != n)
        {
            t = floatFromDecimal(ref a, m, v.negative, v.baseCoefficient, v.baseExponent);
            if (v.logBase == 10)
            {
                MultiWordFloat ln10 = ln10Float(ref a, m);
                t = multiplyFloats(ref a, m, t, ln10);
            }
            else if (v.logBase == 2)
            {
                MultiWordFloat ln2 = ln2Float(ref a, m);
                t = multiplyFloats(ref a, m, t, ln2);
            }
        }
        MultiWordFloat bx = exponential(ref a, m, t, out ev);
        if (ev == EvaluationOutcome.EVALUATION_UNDERFLOW)
        {
            ev = EvaluationOutcome.EVALUATION_JUST_BELOW;
        }
        if (ev != EvaluationOutcome.EVALUATION_VALUE)
        {
            return zeroFloat();
        }
        MultiWordFloat one = floatFromWord(ref a, m, 1);
        MultiWordFloat r = subtractFloats(ref a, m, bx, one);
        r.negative = false;
        return normalizeInArena(ref a, n, r);
    }

    /// <summary>runEvaluation is Go's evalRun.</summary>
    private static MultiWordFloat runEvaluation(in Evaluation v, ref WordArena a, int n, out EvaluationOutcome ev)
    {
        ev = EvaluationOutcome.EVALUATION_VALUE;
        MultiWordFloat t;
        switch (v.kind)
        {
            case EvaluationKind.EVALUATE_POWER_BY_SQUARING:
            {
                MultiWordFloat b = floatFromDecimal(ref a, n, false, v.baseCoefficient, v.baseExponent);
                return integerPower(ref a, n, b, v.power, out ev);
            }
            case EvaluationKind.EVALUATE_COMPOUND_OF_HUGE:
                if (v.farBit >= -(64L * n - 50))
                {
                    MultiWordFloat l = naturalLogOnePlus(ref a, n, v.compoundOperand);
                    t = multiplyFloatByInteger(ref a, n, l, v.power);
                }
                else if (!v.farExact)
                {
                    MultiWordFloat l = naturalLog(ref a, n, v.baseCoefficient, v.baseExponent);
                    t = multiplyFloatByInteger(ref a, n, l, v.power);
                }
                else
                {
                    ev = (v.power < 0) ? EvaluationOutcome.EVALUATION_JUST_BELOW : EvaluationOutcome.EVALUATION_JUST_ABOVE;
                    return zeroFloat();
                }
                break;
            case EvaluationKind.EVALUATE_POWER_BY_LOG:
            {
                MultiWordFloat l = naturalLog(ref a, n, v.baseCoefficient, v.baseExponent);
                t = multiplyFloatByInteger(ref a, n, l, v.power);
                break;
            }
            case EvaluationKind.EVALUATE_COMPOUND_BY_LOG:
            {
                MultiWordFloat l = naturalLogOnePlus(ref a, n, v.compoundOperand);
                t = multiplyFloatByInteger(ref a, n, l, v.power);
                break;
            }
            case EvaluationKind.EVALUATE_EXP:
                t = floatFromDecimal(ref a, n, v.negative, v.baseCoefficient, v.baseExponent);
                break;
            case EvaluationKind.EVALUATE_EXP10:
            {
                MultiWordFloat x = floatFromDecimal(ref a, n, v.negative, v.baseCoefficient, v.baseExponent);
                MultiWordFloat ln10 = ln10Float(ref a, n);
                t = multiplyFloats(ref a, n, x, ln10);
                break;
            }
            case EvaluationKind.EVALUATE_EXP2:
            {
                MultiWordFloat x = floatFromDecimal(ref a, n, v.negative, v.baseCoefficient, v.baseExponent);
                MultiWordFloat ln2 = ln2Float(ref a, n);
                t = multiplyFloats(ref a, n, x, ln2);
                break;
            }
            case EvaluationKind.EVALUATE_LOG:
            case EvaluationKind.EVALUATE_LOG2:
            case EvaluationKind.EVALUATE_LOG10:
            {
                MultiWordFloat r = naturalLog(ref a, n, v.baseCoefficient, v.baseExponent);
                if (v.kind == EvaluationKind.EVALUATE_LOG10)
                {
                    MultiWordFloat ln10 = ln10Float(ref a, n);
                    r = divideFloats(ref a, n, r, ln10);
                }
                else if (v.kind == EvaluationKind.EVALUATE_LOG2)
                {
                    MultiWordFloat ln2 = ln2Float(ref a, n);
                    r = divideFloats(ref a, n, r, ln2);
                }
                r.negative = false;
                return r;
            }
            case EvaluationKind.EVALUATE_ROOTN:
            {
                ulong u = unsignedAbs(v.power);
                MultiWordFloat l = naturalLog(ref a, n, v.baseCoefficient, v.baseExponent);
                MultiWordFloat q = divideFloatByWord(ref a, n, l, u);
                q.negative = q.negative != (v.power < 0);
                t = q;
                break;
            }
            case EvaluationKind.EVALUATE_POW:
            {
                MultiWordFloat y = floatFromDecimal(ref a, n, v.negative, v.exponentCoefficient, v.exponentExponent);
                MultiWordFloat l = naturalLog(ref a, n, v.baseCoefficient, v.baseExponent);
                t = multiplyFloats(ref a, n, y, l);
                break;
            }
            case EvaluationKind.EVALUATE_LOG_ONE_PLUS:
            {
                if (v.logBase == 0 && v.operandBitsAbove < -(64L * n - 50))
                {
                    // ln(1 + x) = x - x^2/2 + ...: |x| and a little less for x > 0, a little
                    // more for x < 0.
                    ev = v.compoundOperand.negative ? EvaluationOutcome.EVALUATION_JUST_ABOVE : EvaluationOutcome.EVALUATION_JUST_BELOW;
                    return zeroFloat();
                }
                if (v.tenPower * 3321 / 1000 > 64L * n - 50)
                {
                    // log10(1 + 10^k) = k + log10(1 + 10^-k): k and a little more, the little
                    // being below what n words show.
                    ev = EvaluationOutcome.EVALUATION_JUST_ABOVE;
                    return zeroFloat();
                }
                MultiWordFloat r = naturalLogOnePlus(ref a, n, v.compoundOperand);
                if (v.logBase == 2)
                {
                    MultiWordFloat ln2 = ln2Float(ref a, n);
                    r = divideFloats(ref a, n, r, ln2);
                }
                else if (v.logBase == 10)
                {
                    MultiWordFloat ln10 = ln10Float(ref a, n);
                    r = divideFloats(ref a, n, r, ln10);
                }
                r.negative = false;
                return r;
            }
            default: // EvaluationKind.EVALUATE_EXP_MINUS_ONE
                if (v.logBase == 0 && v.operandBitsAbove < -(64L * n - 50))
                {
                    // e^x - 1 = x + x^2/2 + ...: |x| and a little more for x > 0, a little
                    // less for x < 0.
                    ev = v.negative ? EvaluationOutcome.EVALUATION_JUST_BELOW : EvaluationOutcome.EVALUATION_JUST_ABOVE;
                    return zeroFloat();
                }
                return expMinusOneValue(ref a, n, in v, out ev);
        }
        return exponential(ref a, n, t, out ev);
    }

    private const long FAR_BINARY_EXPONENT = 1L << 17;

    // The store of an evaluation. Go's first evaluation, at 3 words, uses up to 53 words of
    // it and a second, at 6, up to 101; each doubling about doubles that. An evaluation runs
    // at n words only if STORE_WORDS_PER_PRECISION_WORD * n + STORE_SLACK_WORDS fit, which
    // allows 3, 6, ..., 96 words: beyond Go's first two attempts (one value in 2^24 needs a
    // second) by four doublings.
    private const int STORE_WORDS_PER_PRECISION_WORD = 24;
    private const int STORE_SLACK_WORDS = 128;

    /// <summary>evaluateWithRisingPrecision (Go's ziv) returns the result for the positive,
    /// inexact value that v computes, with the sign neg (with scale 0): the first 37 digits
    /// of the value and sticky, once an evaluation is close enough to be sure of
    /// them.</summary>
    private static UnroundedResult evaluateWithRisingPrecision(bool neg, UnpackedDecimal near, in Evaluation v)
    {
        if (near.coefficient == 0)
        {
            near.coefficient = 1;
        }
        Span<ulong> store = stackalloc ulong[SMALL_STORE_WORDS];
        WordArena a = new WordArena { words = store };
        return evaluationPasses(neg, near, in v, ref a);
    }

    /// <summary>evaluationPasses runs evaluateWithRisingPrecision's passes, from 3 words, in
    /// the arena.</summary>
    private static UnroundedResult evaluationPasses(bool neg, UnpackedDecimal near, in Evaluation v, ref WordArena a)
    {
        const long k = DECIMAL128_DIGITS + 3;
        UnroundedResult last = new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, neg, 1, 0), true);
        int n = 3;
        for (;;)
        {
            if (STORE_WORDS_PER_PRECISION_WORD * n + STORE_SLACK_WORDS > EVALUATION_STORE_WORDS)
            {
                // Go doubles on to 4096 words. A value that 96 words (6144 bits) cannot
                // separate from a number of 37 digits is one in about 2^6000; the last digits
                // found are used.
                return last;
            }
            arenaReleaseToMark(ref a, 0);
            a.overflowed = false;
            MultiWordFloat x = runEvaluation(in v, ref a, n, out EvaluationOutcome ev);
            if (a.overflowed)
            {
                n *= 2;
                continue; // the value is not used: try a precision that fits
            }
            if (ev == EvaluationOutcome.EVALUATION_VALUE)
            {
                long t = binaryExponentAbove(x);
                if (t > FAR_BINARY_EXPONENT)
                {
                    ev = EvaluationOutcome.EVALUATION_OVERFLOW;
                }
                else if (t < -FAR_BINARY_EXPONENT)
                {
                    ev = EvaluationOutcome.EVALUATION_UNDERFLOW;
                }
            }
            UnroundedResult r = new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, neg, 0, 0), true);
            switch (ev)
            {
                case EvaluationOutcome.EVALUATION_JUST_ABOVE:
                case EvaluationOutcome.EVALUATION_JUST_BELOW:
                {
                    r.value.coefficient = near.coefficient;
                    r.value.exponent = near.exponent;
                    long j = k - decimalDigitCount128(r.value.coefficient);
                    if (j > 0)
                    {
                        r.value.coefficient = multiplyUnsigned128(r.value.coefficient, powerOfTen128(j), out _);
                        r.value.exponent -= j;
                    }
                    if (ev == EvaluationOutcome.EVALUATION_JUST_BELOW)
                    {
                        r.value.coefficient -= 1;
                    }
                    break;
                }
                case EvaluationOutcome.EVALUATION_OVERFLOW:
                    r.value.coefficient = 1;
                    r.value.exponent = FAR_EXPONENT;
                    break;
                case EvaluationOutcome.EVALUATION_UNDERFLOW:
                    r.value.coefficient = 1;
                    r.value.exponent = -FAR_EXPONENT;
                    break;
                default: // EvaluationOutcome.EVALUATION_VALUE
                {
                    UInt128 c = leadingDecimalDigits(ref a, n, x, k, out long q, out bool ok);
                    if (a.overflowed)
                    {
                        n *= 2;
                        continue;
                    }
                    last.value.coefficient = c;
                    last.value.exponent = clampExponent(q);
                    if (!ok)
                    {
                        n *= 2;
                        continue;
                    }
                    r.value.coefficient = c;
                    r.value.exponent = q;
                    break;
                }
            }
            r.value.exponent = clampExponent(r.value.exponent);
            return r;
        }
    }

    // MARK: - pown and compound

    /// <summary>multiPrecisionPown128 is Go's mp_pown128: pown(x, n) = x^n for decimal128, x
    /// the unpacked operand, not a NaN unless n is 0.</summary>
    internal static UnroundedResult multiPrecisionPown128(UnpackedDecimal x, long n)
    {
        bool neg = x.negative && (n & 1) != 0;
        if (n == 0)
        {
            return oneResult();
        }
        if (isZeroOperand(x))
        {
            if (n < 0)
            {
                return infinityResult(neg);
            }
            return zeroResult(neg, multiplyExponent(x.exponent, n));
        }
        if (x.kind == UnpackedKind.UNPACKED_INFINITY)
        {
            if (n < 0)
            {
                return zeroResult(neg, 0);
            }
            return infinityResult(neg);
        }
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        if (exactPower(c, e, n, out UInt128 bigN, out long exp))
        {
            return exactResult(neg, bigN, exp, multiplyExponent(x.exponent, n));
        }
        Evaluation v = new Evaluation((n >= -MAX_POWER_BY_SQUARING && n <= MAX_POWER_BY_SQUARING)
                                          ? EvaluationKind.EVALUATE_POWER_BY_SQUARING
                                          : EvaluationKind.EVALUATE_POWER_BY_LOG);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.power = n;
        return evaluateWithRisingPrecision(neg, NO_NEAR, in v);
    }

    /// <summary>multiPrecisionCompound128 is Go's mp_compound128: compound(x, n) = (1+x)^n
    /// for decimal128, x the unpacked operand, not a NaN unless n is 0.</summary>
    internal static UnroundedResult multiPrecisionCompound128(UnpackedDecimal x, long n)
    {
        if (x.kind == UnpackedKind.UNPACKED_NAN)
        {
            return oneResult(); // n is 0
        }
        if (x.kind == UnpackedKind.UNPACKED_INFINITY)
        {
            if (x.negative)
            {
                return nanResult();
            }
            if (n == 0)
            {
                return oneResult();
            }
            if (n < 0)
            {
                return zeroResult(false, 0);
            }
            return infinityResult(false);
        }
        long e;
        UInt128 c;
        if (isZeroOperand(x) || n == 0)
        {
            if (x.negative && !isZeroOperand(x))
            {
                c = stripOperandTrailingZeros(x, out e);
                if (!isBelowOne(c, e) && !isExactlyOne(c, e))
                {
                    return nanResult(); // x < -1, even for n = 0
                }
            }
            return oneResult();
        }
        c = stripOperandTrailingZeros(x, out e);
        if (x.negative && !isBelowOne(c, e))
        {
            if (!isExactlyOne(c, e))
            {
                return nanResult(); // x < -1
            }
            if (n < 0)
            {
                return infinityResult(false); // 0^n, a division by zero
            }
            // An exact zero: the preferred exponent floor(n * min(0, Q(x))) (IEEE 754-2019
            // 9.2.2). Go returns +0E+0 here; fixed there too.
            return zeroResult(false, multiplyExponent(Math.Min(x.exponent, 0), n));
        }
        UInt128 bc = onePlusOperand(x, out long be, out bool bok);
        UInt128 bigN;
        long exp;
        if (bok)
        {
            if (exactPower(bc, be, n, out bigN, out exp))
            {
                return exactResult(false, bigN, exp, multiplyExponent(Math.Min(x.exponent, 0), n));
            }
        }
        if (bok && n >= -MAX_POWER_BY_SQUARING && n <= MAX_POWER_BY_SQUARING)
        {
            Evaluation vs = new Evaluation(EvaluationKind.EVALUATE_POWER_BY_SQUARING);
            vs.baseCoefficient = bc;
            vs.baseExponent = be;
            vs.power = n;
            return evaluateWithRisingPrecision(false, NO_NEAR, in vs);
        }
        if (bok || e < 0)
        {
            Evaluation vl = new Evaluation(EvaluationKind.EVALUATE_COMPOUND_BY_LOG);
            vl.power = n;
            vl.compoundOperand = x;
            return evaluateWithRisingPrecision(false, NO_NEAR, in vl);
        }
        // x is 10^37 or more: the result is x^n, a little more or less of it.
        bool pok = exactPower(c, e, n, out bigN, out exp);
        ulong an = unsignedAbs(n);
        long bit = bitLength64(an) + 1 - 3 * (decimalDigitCount128(c) - 1 + e);
        UnpackedDecimal near = unpacked(UnpackedKind.UNPACKED_FINITE, false, pok ? bigN : 0, clampExponent(pok ? exp : 0));
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_COMPOUND_OF_HUGE);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.power = n;
        v.compoundOperand = x;
        v.farBit = bit;
        v.farExact = pok;
        return evaluateWithRisingPrecision(false, near, in v);
    }

    // MARK: - exp, exp10, log, log10, rootn and pow

    /// <summary>rootUnsigned128 (Go's rootU) returns the integer u with u^n == a, if there is
    /// one, for n >= 1.</summary>
    private static bool rootUnsigned128(UInt128 a, ulong n, out UInt128 root)
    {
        root = a;
        if (n == 1 || isOneUnsigned128(a))
        {
            return true;
        }
        if (n >= 128)
        {
            return false; // 2^128 is too large already
        }
        // The root has at most ceil(128/n) bits; find it a bit at a time.
        UInt128 u = 0;
        for (int b = (int)(127 / n + 1) - 1; b >= 0; b--)
        {
            UInt128 t = u | (UInt128.One << b);
            UInt128 pt = powerUnsigned128(t, n, out bool okt);
            if (okt && pt <= a)
            {
                u = t;
            }
        }
        UInt128 p = powerUnsigned128(u, n, out bool ok);
        root = u;
        return ok && p == a;
    }

    /// <summary>divideUnsigned128ByPowerOfTen (Go's divPow10U) returns a / 10^k truncated,
    /// for k in [0, 38], and whether the division is exact.</summary>
    private static UInt128 divideUnsigned128ByPowerOfTen(UInt128 a, long k, out bool exact)
    {
        exact = true;
        while (k > 0)
        {
            long j = Math.Min(k, 19);
            udiv128by64_pow10((ulong)(a >> 64), (ulong)a, (int)j, out ulong hi, out ulong lo, out ulong r);
            a = new UInt128(hi, lo);
            exact = exact && r == 0;
            k -= j;
        }
        return a;
    }

    /// <summary>floorDivide (Go's floorDiv) returns the floor of a/b.</summary>
    private static long floorDivide(long a, long b)
    {
        long q = a / b;
        if (a % b != 0 && (a < 0) != (b < 0))
        {
            q--;
        }
        return q;
    }

    /// <summary>operandBitsAbove returns a b with |c * 10^e| &lt; 2^b for c not zero: for |x|
    /// below 1 it is at most a few bits above log2|x|.</summary>
    private static long operandBitsAbove(UInt128 c, long e)
    {
        long s = decimalDigitCount128(c) + e; // |x| < 10^s
        if (s > 0)
        {
            return Math.Min(s * 4, FAR_EXPONENT);
        }
        return Math.Max(s * 332 / 100, -4 * FAR_EXPONENT) + 1; // 332/100 < log2(10)
    }

    /// <summary>multiPrecisionExp128 is Go's expDec: exp(x) = e^x, for a finite x other than
    /// zero.</summary>
    internal static UnroundedResult multiPrecisionExp128(UnpackedDecimal x)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_EXP);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.negative = x.negative;
        return evaluateWithRisingPrecision(false, NO_NEAR, in v);
    }

    /// <summary>multiPrecisionExp10_128 returns 10^x, for a finite x other than zero with |x|
    /// &lt; 10^6. Not in Go: an integer x gives 1 * 10^x exactly; any other x an irrational
    /// value.</summary>
    internal static UnroundedResult multiPrecisionExp10_128(UnpackedDecimal x)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        if (e >= 0)
        {
            long k = (long)(ulong)c * (long)p10lo((int)e); // below 10^6
            long sk = x.negative ? -k : k;
            return exactResult(false, 1, sk, sk);
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_EXP10);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.negative = x.negative;
        return evaluateWithRisingPrecision(false, NO_NEAR, in v);
    }

    /// <summary>multiPrecisionLog128 is Go's logDec: ln(x), or log10(x) when base10, for a
    /// finite x above zero.</summary>
    internal static UnroundedResult multiPrecisionLog128(UnpackedDecimal x, bool base10)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        if (isOneUnsigned128(c) && (base10 || e == 0))
        {
            // The logarithm of 1 is 0, and log10 of 10^e is e. No other logarithm is rational.
            return exactResult(e < 0, unsignedAbs(e), 0, 0);
        }
        Evaluation v = new Evaluation(base10 ? EvaluationKind.EVALUATE_LOG10 : EvaluationKind.EVALUATE_LOG);
        v.baseCoefficient = c;
        v.baseExponent = e;
        return evaluateWithRisingPrecision(isBelowOne(c, e), NO_NEAR, in v);
    }

    /// <summary>multiPrecisionExp2_128 returns 2^x, for a finite x that is not a whole number,
    /// with |x| &lt; 10^6 (Go's expBaseDec with base 2, whose whole numbers are pown). 2^(p/q)
    /// for q > 1 is irrational.</summary>
    internal static UnroundedResult multiPrecisionExp2_128(UnpackedDecimal x)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_EXP2);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.negative = x.negative;
        return evaluateWithRisingPrecision(false, NO_NEAR, in v);
    }

    /// <summary>powerOfTwoExponent reports whether c * 10^e, c without trailing zeros, is 2^k,
    /// and sets k.</summary>
    private static bool powerOfTwoExponent(UInt128 c, long e, out long k)
    {
        k = 0;
        if (e == 0 && c != 0 && (c & (c - 1)) == 0)
        {
            k = bitLengthUnsigned128(c) - 1;
            return true;
        }
        if (e < 0 && -e <= 55) // 2^e = 5^-e * 10^e
        {
            UInt128 p = powerUnsigned128(5, (ulong)(-e), out bool ok);
            if (ok && p == c)
            {
                k = e;
                return true;
            }
        }
        return false;
    }

    /// <summary>multiPrecisionLog2_128 is Go's log2Dec, for a finite x above zero. Only a
    /// power of two, 2^k, has a rational log2, k.</summary>
    internal static UnroundedResult multiPrecisionLog2_128(UnpackedDecimal x)
    {
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        if (powerOfTwoExponent(c, e, out long k))
        {
            return exactResult(k < 0, unsignedAbs(k), 0, 0);
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_LOG2);
        v.baseCoefficient = c;
        v.baseExponent = e;
        return evaluateWithRisingPrecision(isBelowOne(c, e), NO_NEAR, in v);
    }

    /// <summary>multiPrecisionLogOnePlus128 returns ln(1 + x), log2(1 + x) or log10(1 + x)
    /// (base 0, 2 or 10), for a finite x above -1 and not zero. Not in Go. Only 1 + x = 2^k
    /// or 10^k gives a rational result, k; and 1 + x is then a short decimal.</summary>
    internal static UnroundedResult multiPrecisionLogOnePlus128(UnpackedDecimal x, long logBase)
    {
        if (logBase != 0)
        {
            UInt128 bc = onePlusOperand(x, out long be, out bool bok);
            if (bok)
            {
                long k = 0;
                bool exact = false;
                if (logBase == 10)
                {
                    exact = isOneUnsigned128(bc); // 10^eb, eb not 0 as x is not 0
                    k = be;
                }
                else if (be == 0 && !isOneUnsigned128(bc) && (bc & (bc - 1)) == 0)
                {
                    exact = true; // 2^k, k > 0
                    k = bitLengthUnsigned128(bc) - 1;
                }
                else if (be < 0 && -be <= 55)
                {
                    UInt128 p = powerUnsigned128(5, (ulong)(-be), out bool ok);
                    exact = ok && p == bc; // 5^-eb * 10^eb = 2^eb
                    k = be;
                }
                if (exact)
                {
                    return exactResult(k < 0, unsignedAbs(k), 0, 0);
                }
            }
        }
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        // The number a result just above or below is: x for a tiny x (base e), k for x = 10^k
        // (base 10).
        UnpackedDecimal near = unpacked(UnpackedKind.UNPACKED_FINITE, false, c, e);
        long tenPower = 0;
        if (logBase == 10 && !x.negative && isOneUnsigned128(c) && e > 0)
        {
            tenPower = e;
            near = unpacked(UnpackedKind.UNPACKED_FINITE, false, (ulong)e, 0);
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_LOG_ONE_PLUS);
        v.compoundOperand = x;
        v.logBase = logBase;
        v.operandBitsAbove = operandBitsAbove(c, e);
        v.tenPower = tenPower;
        return evaluateWithRisingPrecision(x.negative, near, in v);
    }

    /// <summary>multiPrecisionExpMinusOne128 returns e^x - 1, 2^x - 1 or 10^x - 1 (base 0, 2
    /// or 10), for a finite x other than zero with |x| &lt; 10^6 (Go's expm1Dec). Only 2^k - 1
    /// and 10^k - 1 for an integer k are rational.</summary>
    internal static UnroundedResult multiPrecisionExpMinusOne128(UnpackedDecimal x, long logBase)
    {
        bool base10 = logBase == 10;
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        if (logBase == 2 && e >= 0)
        {
            // 2^k - 1, k = +-c * 10^e below 10^6 in size: exact when short enough. For k > 0 it
            // is 2^k - 1, odd; for k < 0 it is -(1 - 2^k) = -(10^-k - 5^-k) * 10^k, ending in a 5.
            long k = (long)(ulong)c * (long)p10lo((int)e);
            if (!x.negative && k <= 127)
            {
                UInt128 p = UInt128.One << (int)k;
                return exactResult(false, p - UInt128.One, 0, 0);
            }
            if (x.negative && k <= 38)
            {
                UInt128 five = powerUnsigned128(5, (ulong)k, out _);
                return exactResult(true, powerOfTen128(k) - five, -k, 0);
            }
        }
        if (base10 && e >= 0)
        {
            long k = (long)(ulong)c * (long)p10lo((int)e); // 0 < |k| < 10^6
            UInt128 nines = powerOfTen128(Math.Min(k, 37)) - 1;
            if (x.negative)
            {
                // 10^-|k| - 1 = -(0.99...9, |k| nines)
                if (k <= 37)
                {
                    return exactResult(true, nines, -k, -k);
                }
                nines = powerOfTen128(37) - 1;
                return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, true, nines, -37), true);
            }
            if (k <= 37)
            {
                return exactResult(false, nines, 0, 0); // 99...9, k nines
            }
            return new UnroundedResult(unpacked(UnpackedKind.UNPACKED_FINITE, false, nines, clampExponent(k - 37)), true);
        }
        // The number a result just above or below is: x for a tiny x (base e), else 1 (b^x - 1
        // for a large negative x is -1 and a little).
        UnpackedDecimal near = NO_NEAR;
        if (logBase == 0 && isBelowOne(c, e))
        {
            near = unpacked(UnpackedKind.UNPACKED_FINITE, false, c, e);
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_EXP_MINUS_ONE);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.negative = x.negative;
        v.logBase = logBase;
        v.operandBitsAbove = operandBitsAbove(c, e);
        return evaluateWithRisingPrecision(x.negative, near, in v);
    }

    /// <summary>multiPrecisionRootn128 is Go's rootnDec: rootn(x, n), the nth root, for a
    /// finite x other than zero, n not zero, and x above zero unless n is odd.</summary>
    internal static UnroundedResult multiPrecisionRootn128(UnpackedDecimal x, long n)
    {
        bool neg = x.negative && (n & 1) != 0;
        UInt128 c = stripOperandTrailingZeros(x, out long e);
        ulong a = unsignedAbs(n);
        if (e == 0 || (a <= (ulong)FAR_EXPONENT && e % (long)a == 0))
        {
            // The root is rational only if c is an nth power and the exponent a multiple of
            // n: c has no trailing zeros, so neither has an nth power it might be.
            if (rootUnsigned128(c, (a > 128) ? 128 : a, out UInt128 u))
            {
                long sgn = (n < 0) ? -1 : 1;
                long q = (e != 0) ? e / (long)a : 0;
                if (exactPower(u, q, sgn, out UInt128 bigN, out long exp))
                {
                    return exactResult(neg, bigN, exp, floorDivide(x.exponent, n));
                }
            }
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_ROOTN);
        v.baseCoefficient = c;
        v.baseExponent = e;
        v.power = n;
        return evaluateWithRisingPrecision(neg, NO_NEAR, in v);
    }

    /// <summary>preferredPowerExponent (Go's prefPow) returns floor(y * q), the preferred
    /// exponent of an exact x^y where q is the exponent of x, limited to +-farExp.</summary>
    private static long preferredPowerExponent(UnpackedDecimal y, long q)
    {
        bool neg = y.negative != (q < 0);
        UInt128 m = multiplyUnsigned128(y.coefficient, unsignedAbs(q), out bool ok);
        bool exact = true;
        if (ok && m == 0)
        {
            // 0
        }
        else if (!ok || (y.exponent > 0 && m != 0 && (y.exponent > 7 || m >= (ulong)FAR_EXPONENT)))
        {
            m = (ulong)FAR_EXPONENT;
        }
        else if (y.exponent > 0)
        {
            m = multiplyUnsigned128(m, powerOfTen128(y.exponent), out _);
        }
        else if (y.exponent < -38)
        {
            exact = m == 0;
            m = 0;
        }
        else if (y.exponent < 0)
        {
            m = divideUnsigned128ByPowerOfTen(m, -y.exponent, out exact);
        }
        long v = FAR_EXPONENT;
        if (m < (ulong)FAR_EXPONENT)
        {
            v = (long)(ulong)m;
        }
        if (neg)
        {
            v = -v;
            if (!exact)
            {
                v--;
            }
        }
        return v;
    }

    /// <summary>multiPrecisionPreferredPowerExponent returns floor(y * q), the preferred
    /// exponent of an exact pow(x, y) or powr(x, y) for q = Q(x) (IEEE 754-2019 9.2.2), for a
    /// finite y; beyond +-2^24 it is +-2^24 or so, past every exponent.</summary>
    internal static long multiPrecisionPreferredPowerExponent(UnpackedDecimal y, long q)
    {
        return preferredPowerExponent(y, q);
    }

    /// <summary>multiPrecisionPow128 is Go's powDec, from the point where x is finite and
    /// not zero, positive unless y is an integer, and y is finite, not zero, and not an
    /// integer within +-2^62 (those go to pown, as in Go).</summary>
    internal static UnroundedResult multiPrecisionPow128(UnpackedDecimal x, UnpackedDecimal y)
    {
        UInt128 cx = stripOperandTrailingZeros(x, out long ex);
        UInt128 cy = stripOperandTrailingZeros(y, out long ey);
        bool yInt = ey >= 0;
        bool yOdd = ey == 0 && ((ulong)cy & 1) != 0;
        if (yInt && ey <= 18)
        {
            UInt128 v62 = multiplyUnsigned128(cy, powerOfTen128(ey), out bool fits);
            if (fits && v62 < (UInt128.One << 62))
            {
                long yn = (long)(ulong)v62;
                return multiPrecisionPown128(x, y.negative ? -yn : yn);
            }
        }
        bool neg = x.negative && yOdd;
        long pref = preferredPowerExponent(y, x.exponent);
        if (isOneUnsigned128(cx))
        {
            // x is 10^ex, and x^y is 10^(ex * y): exact if that exponent is an integer, and
            // irrational if not.
            ulong a = unsignedAbs(ex);
            if (a == 0)
            {
                return exactResult(neg, 1, 0, pref); // |x| is 1
            }
            UInt128 m = multiplyUnsigned128(cy, a, out bool ok);
            if (ey > 0)
            {
                m = (ulong)FAR_EXPONENT;
                ok = true;
            }
            else if (ey < 0)
            {
                ok = ok && -ey <= 38;
                if (ok)
                {
                    m = divideUnsigned128ByPowerOfTen(m, -ey, out ok);
                }
            }
            if (ok)
            {
                long exp = FAR_EXPONENT;
                if (m < (ulong)FAR_EXPONENT)
                {
                    exp = (long)(ulong)m;
                }
                if ((ex < 0) != y.negative)
                {
                    exp = -exp;
                }
                return exactResult(neg, 1, exp, pref);
            }
        }
        else if (!yInt)
        {
            // y is p/q in lowest terms with q > 1 a divisor of 10^-ey, and x^y is rational
            // only if x is the qth power of a rational: cx = u^q and q divides ex. Then x^y =
            // (u * 10^(ex/q))^p.
            long v5 = 0;
            UInt128 t = cy;
            for (;;)
            {
                UInt128 q5 = divideUnsigned128ByWord(t, 5, out ulong r);
                if (r != 0)
                {
                    break;
                }
                t = q5;
                v5++;
            }
            long v2 = (long)UInt128.TrailingZeroCount(cy);
            long a = Math.Max(-ey - v2, 0);
            long b = Math.Max(-ey - v5, 0);
            if (a <= 6 && b <= 2)
            {
                long q = 1L << (int)a;
                for (long i = 0; i < b; i++)
                {
                    q *= 5;
                }
                if (q <= 127 && ex % q == 0)
                {
                    if (rootUnsigned128(cx, (ulong)q, out UInt128 u))
                    {
                        // p = cy / (2^(-ey-a) * 5^(-ey-b)), an exact division.
                        long sh = -ey - a;
                        UInt128 p = (sh >= 128) ? 0 : cy >> (int)sh; // Go's shift, as the C's two cases
                        for (long i = -ey - b; i > 0; i--)
                        {
                            p = divideUnsigned128ByWord(p, 5, out _);
                        }
                        if (p <= (UInt128.One << 31))
                        {
                            long pn = (long)(ulong)p;
                            if (y.negative)
                            {
                                pn = -pn;
                            }
                            if (exactPower(u, ex / q, pn, out UInt128 bigN, out long exp))
                            {
                                return exactResult(false, bigN, exp, pref);
                            }
                        }
                    }
                }
            }
        }
        Evaluation v = new Evaluation(EvaluationKind.EVALUATE_POW);
        v.baseCoefficient = cx;
        v.baseExponent = ex;
        v.negative = y.negative;
        v.exponentCoefficient = cy;
        v.exponentExponent = ey;
        return evaluateWithRisingPrecision(neg, NO_NEAR, in v);
    }

    // MARK: - To and from decimal128

    /// <summary>unpackedFromD128 returns the finite or infinite (canonical) x
    /// unpacked.</summary>
    internal static UnpackedDecimal unpackedFromD128(d128 x)
    {
        if (d128.d128_isInfinite(x))
        {
            return unpacked(UnpackedKind.UNPACKED_INFINITY, d128.d128_signFlag(x), 0, 0);
        }
        return unpacked(UnpackedKind.UNPACKED_FINITE, d128.d128_signFlag(x), d128.d128_u128(x).Value, d128.d128_qExp(x));
    }

    /// <summary>roundUnroundedResult_ctxnull rounds a finite r into decimal128 with the
    /// rounding direction, raising inexact, overflow and underflow as they apply. r carries
    /// 37 digits and sticky when inexact, so the rounding drops at least three digits and
    /// the fraction below the last only breaks a tie among them.</summary>
    internal static d128 roundUnroundedResult_ctxnull(UnroundedResult r, Round rounding, context? ctxnull)
    {
        return finalize_128_ctxnull(r.value.negative, (int)r.value.exponent, new U128(r.value.coefficient),
                                             r.sticky ? Residue.RESIDUE_LT_HALF : Residue.RESIDUE_EXACT, rounding, ctxnull);
    }
}

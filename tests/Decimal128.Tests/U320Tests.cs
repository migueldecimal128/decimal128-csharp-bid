using System;
using System.Collections.Generic;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;
using Decimal128.Internal;

namespace Decimal128.Tests;

// The U320 primitives written for D48 (D48CsharpWorkOrder.md Phase 1, CS-11; Swift
// TestU320.swift, Java TestU320.java) against System.Numerics.BigInteger: U192/U320
// arithmetic, the width-aware power-of-ten helpers for every k = 0..96 (including each
// width-class boundary 19/20, 38/39, 57/58, 77/78), the recipmul divPow10-320 kernel and
// its fixed-k entries, the 320/160 MG divide (with the crafted add-back / all-ones-limb
// cases) and isqrt_320.
//
// Swift's ten tests with the same SplitMix seeds and draw order (Swift's UInt64 `%` is
// ulong `%` here); every check counts as one Swift #expect (Expect: record and
// continue), so a mutation's failure count compares across ports. Rust's two additions
// (fixed-k entries = the general kernel, mul_320_320x64) and Go's stripped-bits sticky
// test draw after Swift's, leaving Swift's counts unchanged.
public class U320Tests
{
    private readonly ITestOutputHelper output;

    public U320Tests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ----- Swift #expect semantics -----

    private sealed class Expect
    {
        private readonly string name;
        private readonly ITestOutputHelper output;
        internal int failures;

        internal Expect(string name, ITestOutputHelper output)
        {
            this.name = name;
            this.output = output;
        }

        internal void expect(bool ok, Func<string> what)
        {
            if (!ok)
            {
                failures += 1;
                if (failures <= 10)
                {
                    output.WriteLine(name + ": FAIL " + what());
                }
            }
        }

        internal void done()
        {
            output.WriteLine($"=== U320Tests {name}: {failures} failures ===");
            Assert.True(failures == 0, $"{name}: {failures} failures");
        }
    }

    // ----- SplitMix64 (deterministic, so a failure reproduces) -----

    private sealed class SplitMix
    {
        private ulong state;

        internal SplitMix(ulong seed)
        {
            state = seed;
        }

        internal ulong next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        // Swift's `Int(rng.next() % m)`: the UInt64 draw reduced unsigned.
        internal int mod(ulong m)
        {
            return (int)(next() % m);
        }
    }

    // ----- BigInteger <-> U320 helpers -----

    private static readonly BigInteger MASK64 = (BigInteger.One << 64) - 1;
    private static readonly BigInteger TWO320 = BigInteger.One << 320;
    private static readonly BigInteger POW10_96 = ten(96);
    private static readonly BigInteger Two = new BigInteger(2);

    private static BigInteger ten(int k) => BigInteger.Pow(10, k);

    private static BigInteger u64(ulong v) => new BigInteger(v);

    private static int bitLength(BigInteger x) => (int)x.GetBitLength();

    private static int cmpBig(BigInteger a, BigInteger b) => Math.Sign(a.CompareTo(b));

    private static BigInteger bi(U320 x)
    {
        BigInteger r = BigInteger.Zero;
        foreach (long dw in new[] { x.dw4, x.dw3, x.dw2, x.dw1, x.dw0 })
        {
            r = (r << 64) + u64((ulong)dw);
        }
        return r;
    }

    private static BigInteger bi(U192 x) => bi(new U320(x));

    private static BigInteger bi(quot320Residue g) => bi(g.quot);

    private static long limb(BigInteger x, int i) => (long)(ulong)((x >> (64 * i)) & MASK64);

    private static U320 u320(BigInteger x)
    {
        if ((x.Sign < 0) || (bitLength(x) > 320))
        {
            throw new ArgumentException("u320: out of range");
        }
        return new U320(limb(x, 0), limb(x, 1), limb(x, 2), limb(x, 3), limb(x, 4));
    }

    private static U192 u192(BigInteger x) => u320(x).u192;

    // A uniformly random value of exactly `bits` bits (bits >= 1), or 0 for bits 0.
    private static BigInteger randomBits(SplitMix rng, int bits)
    {
        if (bits == 0)
        {
            return BigInteger.Zero;
        }
        BigInteger r = BigInteger.Zero;
        int have = 0;
        while (have < bits)
        {
            r = (r << 64) + u64(rng.next());
            have += 64;
        }
        r >>= have - bits;
        BigInteger top = BigInteger.One << (bits - 1);
        return (r < top) ? r + top : r;
    }

    // A random value below `max` (max > 0).
    private static BigInteger randomBelow(SplitMix rng, BigInteger max)
    {
        return randomBits(rng, bitLength(max) + 64) % max;
    }

    private static Residue expectedResidue(BigInteger r, BigInteger d)
    {
        if (r.IsZero)
        {
            return Residue.EXACT;
        }
        int c = cmpBig(r << 1, d);
        return (c < 0) ? Residue.LT_HALF : ((c == 0) ? Residue.HALF : Residue.GT_HALF);
    }

    private static bool same(quot320Residue a, quot320Residue b) => (a.quot == b.quot) && (a.residue == b.residue);

    // ----- arithmetic -----

    [Fact]
    public void addSubShiftsCompare()
    {
        var e = new Expect("addSubShiftsCompare", output);
        var rng = new SplitMix(1);
        for (int it = 0; it < 5000; it++)
        {
            BigInteger a = randomBits(rng, rng.mod(320));
            BigInteger b = randomBits(rng, rng.mod(320));
            BigInteger hi = (a >= b) ? a : b;
            BigInteger lo = (a >= b) ? b : a;
            if (hi + lo < TWO320)
            {
                e.expect(bi(U320.add_320_320x320(u320(hi), u320(lo))) == hi + lo, () => $"add {hi} {lo}");
            }
            e.expect(bi(U320.sub_320_320x320(u320(hi), u320(lo))) == hi - lo, () => $"sub {hi} {lo}");
            e.expect(U320.cmp_int_320x320(u320(a), u320(b)) == cmpBig(a, b), () => $"cmp {a} {b}");
            e.expect(U320.bitLen_int_320(u320(a)) == bitLength(a), () => $"bitLen {a}");
            int n = rng.mod(320);
            e.expect(bi(U320.shr_320_320(u320(a), n)) == (a >> n), () => $"shr {a} {n}");
            if (bitLength(a) + n <= 320)
            {
                e.expect(bi(U320.shl_320_320(u320(a), n)) == (a << n), () => $"shl {a} {n}");
            }
            int low = rng.mod(321);
            bool want = !(a % (BigInteger.One << low)).IsZero && (low > 0);
            e.expect(U320.lowBitsNonZero_320(u320(a), low) == want, () => $"lowBitsNonZero n={low} a={a}");
        }
        e.done();
    }

    [Fact]
    public void multiplies()
    {
        var e = new Expect("multiplies", output);
        var rng = new SplitMix(2);
        BigInteger all1 = (BigInteger.One << 160) - 1;
        BigInteger all1w = TWO320 - 1;
        var pairs = new List<(BigInteger, BigInteger)> { (all1, all1), (BigInteger.Zero, all1), (BigInteger.One, all1) };
        for (int i = 0; i < 4000; i++)
        {
            BigInteger a = randomBits(rng, rng.mod(161));
            BigInteger b = randomBits(rng, rng.mod(161));
            pairs.Add((a, b));
        }
        foreach (var (a, b) in pairs)
        {
            e.expect(bi(U320Mul.mul_320_192x192(u192(a), u192(b))) == a * b, () => $"mul192 {a} {b}");
        }
        var wide = new List<(BigInteger, BigInteger)> { (all1w, all1w), (all1w, BigInteger.One), (BigInteger.Zero, all1w) };
        for (int i = 0; i < 4000; i++)
        {
            BigInteger a = randomBits(rng, rng.mod(321));
            BigInteger b = randomBits(rng, rng.mod(321));
            wide.Add((a, b));
        }
        foreach (var (a, b) in wide)
        {
            U640 w = U320Mul.mulWide_640_320x320(u320(a), u320(b));
            e.expect((bi(w.hi) << 320) + bi(w.lo) == a * b, () => $"mulWide {a} {b}");
        }
        // mul_320_320x64 (exp's n * ln10): random 320-bit x, one-limb y, fitting (Rust's
        // addition, after Swift's draws).
        for (int i = 0; i < 4000; i++)
        {
            ulong v = rng.next();
            ulong y = v >> rng.mod(64);
            BigInteger x = randomBits(rng, rng.mod(321));
            if (x * u64(y) < TWO320)
            {
                e.expect(bi(U320Mul.mul_320_320x64(u320(x), (long)y)) == x * u64(y), () => $"mul64 {x} {y}");
            }
        }
        e.done();
    }

    // ----- powers of ten (D-4), every k -----

    [Fact]
    public void mulPow10EveryKAndWidthClass()
    {
        var e = new Expect("mulPow10EveryKAndWidthClass", output);
        var rng = new SplitMix(3);
        int[] widths = { 1, 63, 64, 65, 127, 128, 129, 160, 191, 192, 193, 255, 256, 257 };
        for (int k = 0; k <= 96; k++)
        {
            int kk = k;
            BigInteger p = ten(k);
            e.expect(bi(U320Mul.mulPow10_320(new U320(1L), k)) == p, () => $"10^{kk}");
            // The largest x whose product still fits, and random x below it, of every
            // limb length that fits.
            BigInteger maxX = (TWO320 - 1) / p;
            var xs = new List<BigInteger> { BigInteger.Zero, BigInteger.One, maxX, maxX / 10 };
            for (int i = 0; i < 60; i++)
            {
                xs.Add(randomBelow(rng, maxX + 1));
            }
            foreach (int bits in widths)
            {
                if (bits <= bitLength(maxX))
                {
                    BigInteger x = randomBits(rng, bits);
                    if (x <= maxX)
                    {
                        xs.Add(x);
                    }
                }
            }
            foreach (BigInteger x in xs)
            {
                e.expect(bi(U320Mul.mulPow10_320(u320(x), k)) == x * p, () => $"x={x} k={kk}");
            }
        }
        e.done();
    }

    [Fact]
    public void digitLenAndComparesEveryK()
    {
        var e = new Expect("digitLenAndComparesEveryK", output);
        var rng = new SplitMix(4);
        e.expect(U320Pow10.digitLen_320(U320.zero) == 0, () => "digitLen 0");
        int[] widths = { 65, 129, 193, 257, 320 };
        for (int k = 0; k <= 96; k++)
        {
            int kk = k;
            BigInteger p = ten(k);
            e.expect(U320Pow10.digitLen_320(u320(p)) == k + 1, () => $"10^{kk}");
            if (k > 0)
            {
                e.expect(U320Pow10.digitLen_320(u320(p - 1)) == k, () => $"10^{kk}-1");
            }
            e.expect(U320Pow10.cmp_int_320_pow10(u320(p), k) == 0, () => $"cmp 10^{kk}");
            e.expect(U320Pow10.cmp_int_320_pow10(u320(p + 1), k) == 1, () => $"cmp 10^{kk}+1");
            if (k > 0)
            {
                e.expect(U320Pow10.cmp_int_320_pow10(u320(p - 1), k) == -1, () => $"cmp 10^{kk}-1");
            }
            // A value above 10^k whose extra width sits in limbs 10^k doesn't use.
            foreach (int bits in widths)
            {
                if (bits > bitLength(p))
                {
                    BigInteger x = randomBits(rng, bits);
                    e.expect(U320Pow10.cmp_int_320_pow10(u320(x), k) == 1, () => $"cmp wide {x} k={kk}");
                }
            }
        }
        for (int i = 0; i < 5000; i++)
        {
            BigInteger x = randomBits(rng, rng.mod(321));
            int want = x.IsZero ? 0 : x.ToString().Length;
            e.expect(U320Pow10.digitLen_320(u320(x)) == want, () => $"digitLen {x}");
        }
        e.expect(U320Pow10.digitLen_320(u320(TWO320 - 1)) == 97, () => "digitLen 2^320-1");
        e.done();
    }

    [Fact]
    public void residuesAgainstPow10AndDivisor()
    {
        var e = new Expect("residuesAgainstPow10AndDivisor", output);
        var rng = new SplitMix(5);
        for (int p = 0; p <= 48; p++)
        {
            int pp = p;
            BigInteger d = ten(p);
            var rems = new List<BigInteger> { BigInteger.Zero, d - 1 };
            if (p > 0)
            {
                BigInteger half = d / Two;
                rems.AddRange(new[] { BigInteger.One, half - 1, half, half + 1 });
            }
            for (int i = 0; i < 50; i++)
            {
                rems.Add(randomBelow(rng, d));
            }
            foreach (BigInteger r in rems)
            {
                if (r < d)
                {
                    Residue got = U320Pow10.residueFromRemainderPow10_320(u320(r), p);
                    e.expect(got == expectedResidue(r, d), () => $"p={pp} r={r}");
                }
            }
        }
        for (int i = 0; i < 5000; i++)
        {
            BigInteger d = randomBits(rng, rng.mod(318) + 1);
            BigInteger r0 = randomBelow(rng, d);
            BigInteger r = (rng.mod(4) == 0) ? d / Two : r0;
            Residue got = U320Pow10.residueFromRemainderDivisor_320(u320(r), u320(d));
            e.expect(got == expectedResidue(r, d), () => $"divisor d={d} r={r}");
        }
        e.done();
    }

    // ----- recipmul divPow10-320 -----

    private static void checkDivPow10(Expect e, BigInteger x, int k)
    {
        quot320Residue g = DivPow10RecipMul320.divPow10_q320res_320_recipmul(u320(x), k);
        BigInteger d = ten(k);
        e.expect(bi(g) == x / d, () => $"quot x={x} k={k}");
        e.expect(g.residue == expectedResidue(x % d, d), () => $"residue x={x} k={k}");
        // The fixed-k entries equal the general kernel (Rust's addition).
        U320 u = u320(x);
        quot320Residue f;
        switch (k)
        {
            case 48: f = DivPow10RecipMul320.divPow10_q320res_320_recipmul_48(u); break;
            case 47: f = DivPow10RecipMul320.divPow10_q320res_320_recipmul_47(u); break;
            case 1: f = DivPow10RecipMul320.divPow10_q320res_320_recipmul_1(u); break;
            default: return;
        }
        e.expect(same(f, g), () => $"fixed-k {k} x={x}");
    }

    [Fact]
    public void recipmulBoundaryAndRandomEveryK()
    {
        var e = new Expect("recipmulBoundaryAndRandomEveryK", output);
        var rng = new SplitMix(6);
        BigInteger xHi = POW10_96 - 1;
        for (int k = 1; k <= 96; k++)
        {
            BigInteger d = ten(k);
            BigInteger half = d / Two;
            var xs = new List<BigInteger> { BigInteger.Zero, BigInteger.One, d - 1, d, d + 1, half, half + 1,
                                            xHi, xHi - 1, xHi - half };
            for (int i = 0; i < 40; i++)
            {
                BigInteger bd = randomBelow(rng, ten(96 - k)) * d;
                xs.AddRange(new[] { bd, bd + half, bd + half - 1, bd + half + 1, bd + d - 1 });
            }
            for (int i = 0; i < 200; i++)
            {
                xs.Add(randomBelow(rng, POW10_96));
            }
            foreach (BigInteger x in xs)
            {
                if ((x.Sign >= 0) && (x <= xHi))
                {
                    checkDivPow10(e, x, k);
                }
            }
        }
        e.done();
    }

    [Fact]
    public void divPow10Wrappers()
    {
        var e = new Expect("divPow10Wrappers", output);
        U320 x = u320(POW10_96 - 1);
        quot320Residue k0 = DivPow10RecipMul320.divPow10_q320res(x, 0);
        e.expect(k0.quot == x, () => "k=0 quot");
        e.expect(k0.residue == Residue.EXACT, () => "k=0 residue");
        quot320Residue far = DivPow10RecipMul320.divPow10_checked_q320res(x, 200);
        e.expect(far.quot.isZero && (far.residue == Residue.LT_HALF), () => "k=200");
        e.expect(DivPow10RecipMul320.divPow10_checked_q320res(U320.zero, 200).residue == Residue.EXACT, () => "0, k=200");
        e.expect(DivPow10RecipMul320.divPow10_checked_q320res(x, 96).residue == Residue.GT_HALF, () => "k=96");
        e.expect(DivPow10RecipMul320.divPow10_q320res(new U320(1250L), 2).residue == Residue.HALF, () => "1250, k=2");
        e.done();
    }

    // ----- 320 / 160 MG divide -----

    private static void checkDiv(Expect e, BigInteger x, BigInteger y)
    {
        quot320Rem160 g = U320DivMG.divRem_320_160_mg(u320(x), u192(y));
        e.expect(bi(g.quot) == x / y, () => $"quot x={x} y={y}");
        e.expect(bi(g.rem) == x % y, () => $"rem x={x} y={y}");
    }

    [Fact]
    public void divRem320_160Random()
    {
        var e = new Expect("divRem320_160Random", output);
        var rng = new SplitMix(160);
        ulong[] ones = { 0UL, 1UL, ulong.MaxValue, ulong.MaxValue - 1, 1UL << 63 };
        for (int it = 0; it < 6000; it++)
        {
            int bits = rng.mod(160) + 1;
            // randomBits sets the top bit, so every y is exactly `bits` wide; bits that
            // are multiples of 64 give a top limb with its top bit set.
            BigInteger y = randomBits(rng, bits);
            // Quotients with all-ones / boundary limbs drive the add-back and the
            // n2:n1 == d1:d0 paths.
            BigInteger qv = BigInteger.Zero;
            for (int i = 0; i < 5; i++)
            {
                ulong l = ((rng.next() & 1UL) == 0UL) ? ones[rng.mod((ulong)ones.Length)] : rng.next();
                qv = (qv << 64) + u64(l);
            }
            BigInteger r = randomBelow(rng, y);
            BigInteger prod = qv * y + r;
            if (prod < TWO320)
            {
                checkDiv(e, prod, y);
            }
            checkDiv(e, randomBits(rng, rng.mod(320) + 1), y);
            BigInteger exact = y * randomBits(rng, rng.mod(160) + 1);
            if (exact < TWO320)
            {
                checkDiv(e, exact, y);
            }
        }
        checkDiv(e, TWO320 - 1, (BigInteger.One << 160) - 1);
        checkDiv(e, TWO320 - 1, BigInteger.One);
        checkDiv(e, BigInteger.Zero, new BigInteger(7));
        e.done();
    }

    // The add-back and the n2:n1 == d1:d0 paths need a three-limb divisor (129-160 bits)
    // and numerators random inputs reach with probability ~2^-63, so build them in
    // normalized space: yn has its top bit set and `shift` zero low bits (ported from
    // Zig u320_div_mg.zig, via Swift and Java).
    [Fact]
    public void divRem320_160AddBackAndAllOnesLimb()
    {
        var e = new Expect("divRem320_160AddBackAndAllOnesLimb", output);
        var rng = new SplitMix(3);
        BigInteger two64 = BigInteger.One << 64;
        int addBack = 0;
        int allOnes = 0;
        for (int t = 0; t < 20000; t++)
        {
            int bits = 129 + rng.mod(32);
            int shift = 192 - bits;                                    // 32..63
            BigInteger yn = randomBits(rng, 192);                      // top bit set
            yn -= yn % (BigInteger.One << shift);                      // clear the low `shift` bits
            BigInteger y = yn >> shift;
            BigInteger top = yn - (yn % two64);                        // the two limbs DIV3BY2 sees
            BigInteger xn;
            if (t % 2 == 0)
            {
                // Exact multiple of the top limbs + a small tail: the estimate is one too
                // large once the low limb is subtracted.
                BigInteger q = randomBits(rng, 128) >> rng.mod(64);
                xn = q * top + u64(rng.next());
                addBack += 1;
            }
            else
            {
                // Remainder = yn - eps (eps below the low limb) brought down one limb: its
                // top two limbs equal the divisor's.
                BigInteger lowLimb = yn % two64;
                BigInteger epsRange = lowLimb >> shift;
                BigInteger eps = ((epsRange.Sign > 0) ? randomBelow(rng, epsRange) : BigInteger.Zero) << shift;
                BigInteger a = ((yn - eps) << 64) + u64(rng.next());
                xn = a + u64(rng.next() & 0xFFUL) * (yn << 128);
                allOnes += 1;
            }
            xn -= xn % (BigInteger.One << shift);                      // clear the low `shift` bits
            BigInteger xs = xn >> shift;
            if (xs >= TWO320)
            {
                continue;
            }
            checkDiv(e, xs, y);
        }
        int ab = addBack;
        int ao = allOnes;
        e.expect((ab > 0) && (ao > 0), () => $"addBack {ab} allOnes {ao}");
        e.done();
    }

    // ----- isqrt_320 -----

    private static void checkSqrt(Expect e, BigInteger r)
    {
        BigInteger s = bi(U320Isqrt.isqrt_320(u320(r)));
        e.expect(s * s <= r, () => $"s^2 > r for r={r}");
        BigInteger s1 = s + 1;
        e.expect(s1 * s1 > r, () => $"(s+1)^2 <= r for r={r}");
    }

    [Fact]
    public void isqrt320()
    {
        var e = new Expect("isqrt320", output);
        var rng = new SplitMix(96);
        for (int i = 0; i < 5000; i++)
        {
            checkSqrt(e, randomBits(rng, rng.mod(320) + 1));
            // Perfect squares and their neighbours.
            BigInteger s = randomBits(rng, 160) >> (i % 160);
            BigInteger sq = s * s;
            e.expect(bi(U320Isqrt.isqrt_320(u320(sq))) == s, () => $"isqrt({s}^2)");
            if (sq.Sign > 0)
            {
                e.expect(bi(U320Isqrt.isqrt_320(u320(sq - 1))) == s - 1, () => $"isqrt({s}^2-1)");
            }
            e.expect(bi(U320Isqrt.isqrt_320(u320(sq + (s << 1)))) == s, () => $"isqrt({s}^2+2s)");
        }
        foreach (BigInteger r in new[] { BigInteger.Zero, BigInteger.One, Two, new BigInteger(3), new BigInteger(4),
                                         POW10_96 - 1, TWO320 - 1, (BigInteger.One << 128) - 1, BigInteger.One << 128 })
        {
            checkSqrt(e, r);
        }
        e.done();
    }

    // ----- Go's addition -----

    // The stripped low bits alone decide stickiness: x = c*10^k + 2^j with j < k-1 has
    // every bit of x >> (k-1) a multiple of 5^k, so only the stickyAlfa test sees the
    // remainder. Swift's random and boundary draws never reach this; deterministic (no
    // draws), every k and j, the general kernel and the fixed-k entries.
    [Fact]
    public void recipmulStrippedBitsSticky()
    {
        var e = new Expect("recipmulStrippedBitsSticky", output);
        for (int k = 2; k <= 96; k++)
        {
            BigInteger d = ten(k);
            foreach (long cf in new[] { 0L, 1L, 7L, 12345L })
            {
                BigInteger @base = new BigInteger(cf) * d;
                for (int j = 0; j < k - 1; j++)
                {
                    BigInteger x = @base + (BigInteger.One << j);
                    if (x >= POW10_96)
                    {
                        continue;
                    }
                    checkDivPow10(e, x, k);
                }
            }
        }
        e.done();
    }
}

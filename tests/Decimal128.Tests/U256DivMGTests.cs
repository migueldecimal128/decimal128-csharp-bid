// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
//
// Correctness sweep for the Möller–Granlund reciprocal divides that replaced
// Knuth Algorithm D. The oracle is the independent round-trip identity
// `q*y + r == x` with `0 <= r < y`, which uniquely determines (q, r) — so these
// checks need no reference divider. Covers all three production entry points:
//   - div_256_128_q128r128_mg   (≤128-bit-quotient divide hot path, Alg. 5 ×2)
//   - div_256_128_q256r128_mg   (full-quotient sqrt/D38 path, Alg. 5 loop)
//   - divRem_q256r64_256x64     (33–64-bit divisor arm, Alg. 4 ×4)

using Decimal128.Internal;
using System.Numerics;
using Xunit;
using static Decimal128.Internal.U256AddSub;
using static Decimal128.Internal.U256DivMG;
using static Decimal128.Internal.U256DivRem64;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

public class U256DivMGTests
{
    // 10^34 — the divFnzFnz numerator scale for equal-length operands.
    private static readonly BigInteger P10_34 = BigInteger.Pow(new BigInteger(10), 34);
    private static readonly BigInteger LO33 = BigInteger.Pow(new BigInteger(10), 33);

    private Random rng = new Random();

    private static U256 u256(BigInteger v)
    {
        return new U256(lo64(v), lo64((v >> 64)),
                lo64((v >> 128)), lo64((v >> 192)));
    }

    private static U128 u128(BigInteger v)
    {
        return u128Of(lo64(v), lo64((v >> 64)));
    }

    private BigInteger random128()
    {
        return ((u(nextLong(rng)) << 64) | u(nextLong(rng)));
    }

    /// Deterministic class-N divide input: scaledNumerator = cx * 10^34 (U256),
    /// divisor = cy (U128), cx, cy ∈ [10^33, 10^34) → ~34-digit quotient (< 2^128)
    /// and cy > 2^96 (the common D128 divide shape).
    private BigInteger[] makeCase()
    {
        BigInteger span = (P10_34 - LO33);
        BigInteger cx = (LO33 + mod(random128(), span));
        BigInteger cy = (LO33 + mod(random128(), span));
        return new BigInteger[] {(cx * P10_34), cy};
    }

    /// Round-trip oracle: q*y + r == x and r < y (y is 128-bit).
    private static void checkRoundTrip(U256 x, U128 y, U256 q, U128 r, string label)
    {
        Assert.True(((ulong)r.dw1).CompareTo((ulong)y.dw1) < 0
                || (r.dw1 == y.dw1 && ((ulong)r.dw0).CompareTo((ulong)y.dw0) < 0),
                "remainder >= divisor (" + label + ")");
        U256 prod = mul_256_256x128(q.dw0, q.dw1, q.dw2, q.dw3, y.dw0, y.dw1);
        U256 recon = add_256_256x128(prod.dw0, prod.dw1, prod.dw2, prod.dw3, r.dw0, r.dw1);
        Check.Equal(x, recon, "round-trip q*y+r != x (" + label + ")");
    }

    // MARK: - 2-step divide hot path (q ≤ 128 bits)

    [Fact]
    public void divHotPath_classN_randomized()
    {
        for (int i = 0; i < 50_000; i++)
        {
            BigInteger[] c = makeCase();
            U256 x = u256(c[0]);
            U128 y = u128(c[1]);
            quot128Rem128 mg = div_256_128_q128r128_mg(x, y);
            U256 q = new U256(mg.quotDw0, mg.quotDw1, 0L, 0L);
            U128 r = u128Of(mg.remDw0, mg.remDw1);
            checkRoundTrip(x, y, q, r, "classN");
        }
    }

    [Fact]
    public void divHotPath_broadSweep()
    {
        int checkedN = 0;
        for (int i = 0; i < 200_000; i++)
        {
            // Divisor: random, forced > 2^64, varied top-limb bit-length.
            int yShift = rng.Next(64);
            long yHi = ((nextLong(rng) | 1L) >>> yShift) | 1L;
            BigInteger y = ((u(yHi) << 64) | u(nextLong(rng)));
            // Dividend: random 256-bit, varied size.
            int xShift = rng.Next(128);
            BigInteger xLo = random128();
            BigInteger xHi = (random128() >> xShift);
            // In-contract for the 2-step wrapper: x > 2^128 and quotient ≤ 128 bits (xHi < y).
            if (xHi.Sign == 0)
            {
                continue;
            }
            if (xHi.CompareTo(y) >= 0)
            {
                continue;
            }
            U256 x = u256(((xHi << 128) | xLo));
            U128 yy = u128(y);
            quot128Rem128 mg = div_256_128_q128r128_mg(x, yy);
            U256 q = new U256(mg.quotDw0, mg.quotDw1, 0L, 0L);
            U128 r = u128Of(mg.remDw0, mg.remDw1);
            checkRoundTrip(x, yy, q, r, "broad2step");
            checkedN++;
        }
        Assert.True(checkedN > 50_000, "too few in-contract cases (" + checkedN + ")");
    }

    // MARK: - Full-quotient path (q up to ~192 bits; sqrt / D38)

    [Fact]
    public void divFullQuotient_broadSweep()
    {
        int checkedN = 0;
        for (int i = 0; i < 200_000; i++)
        {
            int yShift = rng.Next(64);
            long yHi = ((nextLong(rng) | 1L) >>> yShift) | 1L;
            BigInteger y = ((u(yHi) << 64) | u(nextLong(rng)));
            BigInteger xLo = random128();
            BigInteger xHi = random128();
            // General path contract: x > 2^128 and y > 2^64. Quotient may exceed 128 bits.
            if (xHi.Sign == 0)
            {
                continue;
            }
            U256 x = u256(((xHi << 128) | xLo));
            U128 yy = u128(y);
            quot256Rem128 mg = div_256_128_q256r128_mg(x, yy);
            U256 q = new U256(mg.quotDw0, mg.quotDw1, mg.quotDw2, mg.quotDw3);
            U128 r = u128Of(mg.remDw0, mg.remDw1);
            checkRoundTrip(x, yy, q, r, "fullQuot");
            checkedN++;
        }
        Assert.True(checkedN > 50_000, "too few in-contract cases (" + checkedN + ")");
    }

    // MARK: - 33–64-bit divisor arm (Alg. 4 ×4, via the canonical dispatcher)

    [Fact]
    public void div256by64_arm_broadSweep()
    {
        int checkedN = 0;
        for (int i = 0; i < 200_000; i++)
        {
            // 33–64-bit divisor, not a power of two (so it reaches the M&G arm).
            long d0 = nextLong(rng) | 1L;
            d0 |= 1L << 32;                          // ensure > 2^32
            if ((d0 & (d0 - 1)) == 0)
            {
                d0 |= 3;                             // avoid power of two
            }
            U256 x = u256(((random128() << 128) | random128()));
            quot256Rem64 qr = divRem_q256r64_256x64(x.dw0, x.dw1, x.dw2, x.dw3, d0);
            U256 q = new U256(qr.quotDw0, qr.quotDw1, qr.quotDw2, qr.quotDw3);
            U128 r = u128Of(qr.remDw0, 0L);
            checkRoundTrip(x, u128Of(d0, 0L), q, r, "arm256by64");
            checkedN++;
        }
        Assert.True(checkedN > 100_000, "too few cases (" + checkedN + ")");
    }
}

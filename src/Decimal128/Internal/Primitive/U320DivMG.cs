// 320 / 160 division for the D48 divide and isqrt (D48CsharpWorkOrder.md Phase 1; Swift
// U320DivMG.swift, Java U320DivMG.java). Schoolbook over 64-bit limbs in the shape of
// GMP's mpn_sbpi1_div_qr: normalize, then per quotient limb one Möller–Granlund DIV3BY2
// estimate on the top three remainder limbs (ReciprocalDivMg), a multiply-subtract of
// the divisor's remaining low limb, and at most one add-back. A one-limb divisor takes
// the DIV2BY1 loop instead. When the top two remainder limbs equal the divisor's,
// DIV3BY2's precondition fails and the quotient limb is 2^64 - 1.
//
// The limb buffers are stackalloc'd spans, so a call allocates nothing on the heap.

using System;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.ReciprocalDivMg;

namespace Decimal128.Internal;

internal static class U320DivMG
{
    // x / y and x mod y for a nonzero y < 2^160 (as a U192) and any x < 2^320.
    public static quot320Rem160 divRem_320_160_mg(U320 x, U192 y)
    {
        int i;
        demand("division by zero", !y.isZero);
        int yBits = U320.bitLen_int_320(new U320(y));
        verify("divisor wider than 160 bits", yBits <= 160);
        int yLimbs = (yBits + 63) >> 6;            // 1..3
        int shift = 64 * yLimbs - yBits;           // leading zeros of the top limb
        ulong y0 = (ulong)y.dw0, y1 = (ulong)y.dw1, y2 = (ulong)y.dw2;
        Span<ulong> xa = stackalloc ulong[5] { (ulong)x.dw0, (ulong)x.dw1, (ulong)x.dw2, (ulong)x.dw3, (ulong)x.dw4 };

        // Normalized divisor d[0..2] (top bit of d[yLimbs-1] set) and dividend u[0..5];
        // u[6] = 0 guards the first step.
        Span<ulong> d = stackalloc ulong[3];
        Span<ulong> u = stackalloc ulong[7];
        u.Clear();
        if (shift == 0)
        {
            d[0] = y0;
            d[1] = y1;
            d[2] = y2;
            i = 0;
            while (i < 5)
            {
                u[i] = xa[i];
                i += 1;
            }
        }
        else
        {
            int rs = 64 - shift;
            d[0] = y0 << shift;
            d[1] = (y1 << shift) | (y0 >> rs);
            d[2] = (y2 << shift) | (y1 >> rs);
            u[0] = xa[0] << shift;
            i = 1;
            while (i < 5)
            {
                u[i] = (xa[i] << shift) | (xa[i - 1] >> rs);
                i += 1;
            }
            u[5] = xa[4] >> rs;
        }
        Span<ulong> q = stackalloc ulong[6];
        q.Clear();

        if (yLimbs == 1)
        {
            ulong dd = d[0];
            long v1 = vReciprocal_64_64_mg((long)dd);
            ulong r = 0UL;
            i = 5;
            while (i >= 0)
            {
                quot64Rem64 s1 = divRem_q64r64_128x64x64_v_mg((long)r, (long)u[i], (long)dd, v1);
                q[i] = (ulong)s1.quotDw0;
                r = (ulong)s1.remDw0;
                i -= 1;
            }
            return assemble_320(q, r >> shift, 0UL, 0UL);
        }

        int n = yLimbs;                             // 2 or 3
        ulong d1 = d[n - 1];
        ulong d0 = d[n - 2];
        long v = vReciprocal_64_128_mg((long)d1, (long)d0);

        int j = 6 - n;
        while (j >= 0) // quotient limbs q[0 .. 6-n]
        {
            ulong n2 = u[j + n];
            ulong n1 = u[j + n - 1];
            ulong qj;
            if ((n2 == d1) && (n1 == d0))
            {
                // DIV3BY2's precondition fails; the quotient limb is 2^64 - 1.
                qj = ulong.MaxValue;
                ulong cy = 0UL;
                i = 0;
                while (i < n)
                {
                    ulong pHi = Math.BigMul(qj, d[i], out ulong pLo);
                    ulong lo = pLo + cy;
                    cy = pHi + ((lo < pLo) ? 1UL : 0UL);
                    if (u[j + i] < lo)
                    {
                        cy += 1UL;
                    }
                    u[j + i] = u[j + i] - lo;
                    i += 1;
                }
                u[j + n] = u[j + n] - cy;
                verify("", u[j + n] == 0UL);
            }
            else
            {
                quot64Rem128 s = divRem_q64r128_192x128x64_v_mg((long)n2, (long)n1, (long)u[j + n - 2],
                                                                (long)d1, (long)d0, v);
                qj = (ulong)s.quotDw0;
                ulong r0 = (ulong)s.remDw0;
                ulong r1 = (ulong)s.remDw1;
                // Subtract qj * d[0 .. n-3] (one limb when n == 3) below the estimate.
                ulong cy = 0UL;
                i = 0;
                while (i < n - 2)
                {
                    ulong pHi = Math.BigMul(qj, d[i], out ulong pLo);
                    ulong lo = pLo + cy;
                    cy = pHi + ((lo < pLo) ? 1UL : 0UL);
                    if (u[j + i] < lo)
                    {
                        cy += 1UL;
                    }
                    u[j + i] = u[j + i] - lo;
                    i += 1;
                }
                ulong b0 = (r0 < cy) ? 1UL : 0UL;
                r0 = r0 - cy;
                ulong b1 = (r1 < b0) ? 1UL : 0UL;
                r1 = r1 - b0;
                u[j + n - 2] = r0;
                if (b1 != 0UL)
                {
                    // qj was one too large: add the divisor back.
                    ulong c = 0UL;
                    i = 0;
                    while (i < n - 1)
                    {
                        ulong t1 = u[j + i] + d[i];
                        ulong t2 = t1 + c;
                        c = ((t1 < d[i]) ? 1UL : 0UL) + ((t2 < t1) ? 1UL : 0UL);
                        u[j + i] = t2;
                        i += 1;
                    }
                    r1 = r1 + d1 + c;
                    qj = qj - 1UL;
                }
                u[j + n - 1] = r1;
                u[j + n] = 0UL;
            }
            q[j] = qj;
            j -= 1;
        }

        // Remainder: u[0 .. n-1] >> shift.
        Span<ulong> rem = stackalloc ulong[3];
        rem.Clear();
        i = 0;
        while (i < n)
        {
            ulong w = u[i] >> shift;
            if ((shift != 0) && (i + 1 < n))
            {
                w |= u[i + 1] << (64 - shift);
            }
            rem[i] = w;
            i += 1;
        }
        return assemble_320(q, rem[0], rem[1], rem[2]);
    }

    private static quot320Rem160 assemble_320(Span<ulong> q, ulong rem0, ulong rem1, ulong rem2)
    {
        verify("quotient wider than 320 bits", q[5] == 0UL);
        return new quot320Rem160((long)q[0], (long)q[1], (long)q[2], (long)q[3], (long)q[4],
                                 (long)rem0, (long)rem1, (long)rem2);
    }
}

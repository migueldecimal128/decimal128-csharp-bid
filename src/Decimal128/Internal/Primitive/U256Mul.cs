// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The U256 mul family (PrimitiveLayer.md Section 4.2), in the D9 full segment grammar.
// The limb forms (operand-major, ascending per D23) are the uniform-API
// implementations; ops trap where the result must fit. mul_256_128x64 has no core
// consumer (the D21 test), so it is Primitive-interior only (PrimitiveLayer.md Section
// 3.4), consumed by mulPow10_256_256.
//
// In C#: the wide products are synthesized from 64-bit limbs.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class U256Mul
{
    // Returns `x * y`; the result fits in 192 bits by construction.
    //
    // Primitive-interior helper (Section 3.4, D21 test): no core consumes it, so it
    // has no limb form and is `internal` -- invisible outside the module.
    internal static U256 mul_256_128x64(U128 x, ulong y)
    {
        ulong xLo = (ulong)x.dw0;
        ulong xHi = (ulong)x.dw1;
        ulong p0Hi = Math.BigMul(xLo, y, out ulong p0Lo);
        ulong p1Hi = Math.BigMul(xHi, y, out ulong p1Lo);
        
        // mid, carry := bits.Add64(p0Hi, p1Lo, 0)
        ulong mid = p0Hi + p1Lo;
        ulong carry = (mid < p0Hi) ? 1UL : 0UL;
        
        ulong hi = p1Hi + carry;
        return new U256((long)p0Lo, (long)mid, (long)hi, 0);
    }

    // Returns the full-width 128*128->256 product.
    internal static U256 mul_256_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        ulong a0 = (ulong)xDw0;
        ulong a1 = (ulong)xDw1;
        ulong b0 = (ulong)yDw0;
        ulong b1 = (ulong)yDw1;

        ulong h00 = Math.BigMul(a0, b0, out ulong l00);
        ulong h01 = Math.BigMul(a0, b1, out ulong l01);
        ulong h10 = Math.BigMul(a1, b0, out ulong l10);
        ulong h11 = Math.BigMul(a1, b1, out ulong l11);

        ulong r0 = l00;

        // r1, c1 := bits.Add64(h00, l01, 0)
        ulong r1 = h00 + l01;
        ulong c1 = (r1 < h00) ? 1UL : 0UL;

        // r1, c2 := bits.Add64(r1, l10, 0)
        ulong nextR1 = r1 + l10;
        ulong c2 = (nextR1 < r1) ? 1UL : 0UL;
        r1 = nextR1;

        // r2, c3 := bits.Add64(h01, h10, 0)
        ulong r2 = h01 + h10;
        ulong c3 = (r2 < h01) ? 1UL : 0UL;

        // r2, c4 := bits.Add64(r2, l11, 0)
        ulong nextR2 = r2 + l11;
        ulong c4 = (nextR2 < r2) ? 1UL : 0UL;
        r2 = nextR2;

        // r2, c5 := bits.Add64(r2, c1+c2, 0)
        ulong addends = c1 + c2;
        ulong finalR2 = r2 + addends;
        ulong c5 = (finalR2 < r2) ? 1UL : 0UL;
        r2 = finalR2;

        ulong r3 = h11 + c3 + c4 + c5;

        return new U256((long)r0, (long)r1, (long)r2, (long)r3);
    }

    // Returns `x * y`, trapping if the result exceeds 2^256.
    internal static U256 mul_256_256x64(long xDw0, long xDw1, long xDw2, long xDw3, long y)
    {
        ulong a0 = (ulong)xDw0;
        ulong a1 = (ulong)xDw1;
        ulong a2 = (ulong)xDw2;
        ulong a3 = (ulong)xDw3;
        ulong d = (ulong)y;

        ulong p0Hi = Math.BigMul(a0, d, out ulong p0Lo);
        ulong r0 = p0Lo;

        ulong p1Hi = Math.BigMul(a1, d, out ulong p1Lo);
        // r1, c1 := bits.Add64(p1Lo, p0Hi, 0)
        ulong r1 = p1Lo + p0Hi;
        ulong c1 = (r1 < p1Lo) ? 1UL : 0UL;
        ulong p1HiC = p1Hi + c1;

        ulong p2Hi = Math.BigMul(a2, d, out ulong p2Lo);
        // r2, c2 := bits.Add64(p2Lo, p1HiC, 0)
        ulong r2 = p2Lo + p1HiC;
        ulong c2 = (r2 < p2Lo) ? 1UL : 0UL;
        ulong p2HiC = p2Hi + c2;

        ulong p3Hi = Math.BigMul(a3, d, out ulong p3Lo);
        // r3, c3 := bits.Add64(p3Lo, p2HiC, 0)
        ulong r3 = p3Lo + p2HiC;
        ulong c3 = (r3 < p3Lo) ? 1UL : 0UL;

        if (p3Hi != 0 || c3 != 0)
        {
            impossible("mul_256_256x64 overflow");
        }
        return new U256((long)r0, (long)r1, (long)r2, (long)r3);
    }

    // Returns `x * y`, trapping if the result exceeds 2^256.
    internal static U256 mul_256_256x128(long xDw0, long xDw1, long xDw2, long xDw3, long yDw0, long yDw1)
    {
        U256 prodLo = mul_256_128x128(xDw0, xDw1, yDw0, yDw1);
        U256 prodHi = mul_256_128x128(xDw2, xDw3, yDw0, yDw1);
        if (prodHi.dw2 != 0 || prodHi.dw3 != 0)
        {
            impossible("mul_256_256x128 overflow");
        }

        // sumLo, c := bits.Add64(uint64(prodLo.dw2), uint64(prodHi.dw0), 0)
        ulong sumLo = (ulong)prodLo.dw2 + (ulong)prodHi.dw0;
        ulong c = (sumLo < (ulong)prodLo.dw2) ? 1UL : 0UL;

        // sumHi, c2 := bits.Add64(uint64(prodLo.dw3), uint64(prodHi.dw1), c)
        ulong sumHi = (ulong)prodLo.dw3 + (ulong)prodHi.dw1;
        ulong carryVal = (sumHi < (ulong)prodLo.dw3) ? 1UL : 0UL;
        ulong nextSumHi = sumHi + c;
        ulong c2 = carryVal + ((nextSumHi < sumHi) ? 1UL : 0UL);
        sumHi = nextSumHi;

        if (c2 != 0)
        {
            impossible("mul_256_256x128 overflow");
        }
        return new U256(prodLo.dw0, prodLo.dw1, (long)sumLo, (long)sumHi);
    }

    // Returns `x * y`, trapping if the result exceeds 2^256.
    internal static U256 mul_256_256x256(
        long xDw0, long xDw1, long xDw2, long xDw3,
        long yDw0, long yDw1, long yDw2, long yDw3)
    {
        ulong a0 = (ulong)xDw0;
        ulong a1 = (ulong)xDw1;
        ulong a2 = (ulong)xDw2;
        ulong a3 = (ulong)xDw3;
        ulong b0 = (ulong)yDw0;
        ulong b1 = (ulong)yDw1;
        ulong b2 = (ulong)yDw2;
        ulong b3 = (ulong)yDw3;

        ulong colLo = 0;
        ulong colHi = 0;
        bool didOverflow = false;

        addProduct(a0, b0, ref colLo, ref colHi, ref didOverflow);
        ulong r0 = colLo;
        colLo = colHi;
        colHi = 0;

        addProduct(a1, b0, ref colLo, ref colHi, ref didOverflow);
        addProduct(a0, b1, ref colLo, ref colHi, ref didOverflow);
        ulong r1 = colLo;
        colLo = colHi;
        colHi = 0;

        addProduct(a2, b0, ref colLo, ref colHi, ref didOverflow);
        addProduct(a1, b1, ref colLo, ref colHi, ref didOverflow);
        addProduct(a0, b2, ref colLo, ref colHi, ref didOverflow);
        ulong r2 = colLo;
        colLo = colHi;
        colHi = 0;

        addProduct(a3, b0, ref colLo, ref colHi, ref didOverflow);
        addProduct(a2, b1, ref colLo, ref colHi, ref didOverflow);
        addProduct(a1, b2, ref colLo, ref colHi, ref didOverflow);
        addProduct(a0, b3, ref colLo, ref colHi, ref didOverflow);
        ulong r3 = colLo;
        colLo = colHi;
        colHi = 0;

        // Columns 4+: any non-zero contribution here is overflow.
        addProduct(a3, b1, ref colLo, ref colHi, ref didOverflow);
        addProduct(a2, b2, ref colLo, ref colHi, ref didOverflow);
        addProduct(a1, b3, ref colLo, ref colHi, ref didOverflow);
        addProduct(a3, b2, ref colLo, ref colHi, ref didOverflow);
        addProduct(a2, b3, ref colLo, ref colHi, ref didOverflow);
        addProduct(a3, b3, ref colLo, ref colHi, ref didOverflow);

        if (didOverflow || colLo != 0 || colHi != 0)
        {
            impossible("mul_256_256x256 overflow");
        }
        return new U256((long)r0, (long)r1, (long)r2, (long)r3);
    }

    // acc += a*b in a 128-bit running column; didOverflow records a carry out of
    // the column.
    private static void addProduct(ulong a, ulong b, ref ulong colLo, ref ulong colHi, ref bool didOverflow)
    {
        ulong pHi = Math.BigMul(a, b, out ulong pLo);
        
        // sumLo, c := bits.Add64(*colLo, pLo, 0)
        ulong sumLo = colLo + pLo;
        ulong c = (sumLo < colLo) ? 1UL : 0UL;
        
        // sumHi, c2 := bits.Add64(*colHi, pHi, c)
        ulong sumHi = colHi + pHi;
        ulong carry = (sumHi < colHi) ? 1UL : 0UL;
        ulong nextSumHi = sumHi + c;
        ulong c2 = carry + ((nextSumHi < sumHi) ? 1UL : 0UL);
        
        colLo = sumLo;
        colHi = nextSumHi;
        if (c2 != 0)
        {
            didOverflow = true;
        }
    }
}

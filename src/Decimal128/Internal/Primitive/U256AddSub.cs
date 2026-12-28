// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The U256 add/sub/subAbs family (PrimitiveLayer.md Section 4.2), in the D9 full
// segment grammar op_result_operands. The limb forms (operand-major, ascending per D23)
// are the uniform-API implementations. Unlike the wrapping U128 vocabulary, the add/sub
// forms trap where the result must fit: overflow on add, underflow on sub.
//
// In C#: native UInt128 arithmetic implements the carry/borrow chains.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal static class U256AddSub
{
    // Returns `x + y` as a U256; cannot overflow.
    internal static U256 add_256_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        UInt128 x = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 y = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        UInt128 sum = x + y;
        ulong carry = (sum < x) ? 1UL : 0UL;
        return new U256((long)(ulong)sum, (long)(ulong)(sum >> 64), (long)carry, 0);
    }

    // Returns `x + y`, trapping on 256-bit overflow.
    internal static U256 add_256_256x64(long xDw0, long xDw1, long xDw2, long xDw3, long y)
    {
        UInt128 xLo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 xHi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 sumLo = xLo + (ulong)y;
        ulong carry = (sumLo < xLo) ? 1UL : 0UL;
        UInt128 sumHi = xHi + carry;
        if (sumHi < xHi)
        {
            impossible("add_256_256x64 overflow");
        }
        return new U256((long)(ulong)sumLo, (long)(ulong)(sumLo >> 64), (long)(ulong)sumHi, (long)(ulong)(sumHi >> 64));
    }

    // Returns `x + y`, trapping on 256-bit overflow.
    internal static U256 add_256_256x128(long xDw0, long xDw1, long xDw2, long xDw3, long yDw0, long yDw1)
    {
        UInt128 xLo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 xHi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 yLo = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        UInt128 sumLo = xLo + yLo;
        ulong carry = (sumLo < xLo) ? 1UL : 0UL;
        UInt128 sumHi = xHi + carry;
        if (sumHi < xHi)
        {
            impossible("add_256_256x128 overflow");
        }
        return new U256((long)(ulong)sumLo, (long)(ulong)(sumLo >> 64), (long)(ulong)sumHi, (long)(ulong)(sumHi >> 64));
    }

    // Returns `x + y`, trapping on 256-bit overflow.
    internal static U256 add_256_256x256(
        long xDw0, long xDw1, long xDw2, long xDw3,
        long yDw0, long yDw1, long yDw2, long yDw3)
    {
        UInt128 xLo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 xHi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 yLo = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        UInt128 yHi = U128Arith.fromLoHi_128_64x64(yDw2, yDw3).Value;

        UInt128 sumLo = xLo + yLo;
        ulong carry = (sumLo < xLo) ? 1UL : 0UL;

        UInt128 sumHiWithoutCarry = xHi + yHi;
        bool overflow1 = sumHiWithoutCarry < xHi;
        UInt128 sumHiWithCarry = sumHiWithoutCarry + carry;
        bool overflow2 = sumHiWithCarry < sumHiWithoutCarry;

        if (overflow1 || overflow2)
        {
            impossible("add_256_256x256 overflow");
        }
        return new U256((long)(ulong)sumLo, (long)(ulong)(sumLo >> 64), (long)(ulong)sumHiWithCarry, (long)(ulong)(sumHiWithCarry >> 64));
    }

    // Returns `x - y`, trapping on underflow.
    internal static U256 sub_256_256x256(
        long xDw0, long xDw1, long xDw2, long xDw3,
        long yDw0, long yDw1, long yDw2, long yDw3)
    {
        var (d, b) = sub256Borrow(
            new U256(xDw0, xDw1, xDw2, xDw3),
            new U256(yDw0, yDw1, yDw2, yDw3)
        );
        if (b != 0)
        {
            impossible("sub_256_256x256 underflow");
        }
        return d;
    }

    // Returns `|x - y|` and whether the operands were swapped (y > x).
    // Branch-free conditional negate; the borrow flag is the swap flag (D14).
    internal static diff128Swap subAbs_d128swap_128x128(long xDw0, long xDw1, long yDw0, long yDw1)
    {
        var (diff, borrow) = sub128Borrow(U128Arith.fromLoHi_128_64x64(xDw0, xDw1), U128Arith.fromLoHi_128_64x64(yDw0, yDw1));
        bool swap = borrow != 0;
        if (swap)
        {
            (diff, _) = sub128Borrow(U128Arith.fromLoHi_128_64x64(0, 0), diff);
        }
        return new diff128Swap(diff.dw0, diff.dw1, swap);
    }

    // Returns `|x - y|` and whether the operands were swapped (y > x).
    // Single-pass borrow chain + branch-free conditional negate (D2).
    internal static diff256Swap subAbs_d256swap_256x128(long xDw0, long xDw1, long xDw2, long xDw3, long yDw0, long yDw1)
    {
        var (diff, borrow) = sub256Borrow(
            new U256(xDw0, xDw1, xDw2, xDw3),
            new U256(yDw0, yDw1, 0, 0)
        );
        return absDiff256(diff, borrow);
    }

    // Returns `|x - y|` and whether the operands were swapped (y > x).
    // Single-pass borrow chain + branch-free conditional negate (D2).
    internal static diff256Swap subAbs_d256swap_256x256(
        long xDw0, long xDw1, long xDw2, long xDw3,
        long yDw0, long yDw1, long yDw2, long yDw3)
    {
        var (diff, borrow) = sub256Borrow(
            new U256(xDw0, xDw1, xDw2, xDw3),
            new U256(yDw0, yDw1, yDw2, yDw3)
        );
        return absDiff256(diff, borrow);
    }

    // sub256Borrow returns x - y and the borrow-out (1 if y > x).
    internal static (U256, ulong) sub256Borrow(U256 x, U256 y)
    {
        UInt128 xLo = U128Arith.fromLoHi_128_64x64(x.dw0, x.dw1).Value;
        UInt128 xHi = U128Arith.fromLoHi_128_64x64(x.dw2, x.dw3).Value;
        UInt128 yLo = U128Arith.fromLoHi_128_64x64(y.dw0, y.dw1).Value;
        UInt128 yHi = U128Arith.fromLoHi_128_64x64(y.dw2, y.dw3).Value;

        UInt128 diffLo = xLo - yLo;
        ulong borrow = (xLo < yLo) ? 1UL : 0UL;

        UInt128 diffHi = xHi - yHi - borrow;
        bool overflow1 = xHi < yHi;
        bool overflow2 = (xHi - yHi) < borrow;
        ulong finalBorrow = (overflow1 || overflow2) ? 1UL : 0UL;

        return (new U256((long)(ulong)diffLo, (long)(ulong)(diffLo >> 64), (long)(ulong)diffHi, (long)(ulong)(diffHi >> 64)), finalBorrow);
    }

    // absDiff256 packages a 256-bit difference and its borrow into a diff256Swap.
    private static diff256Swap absDiff256(U256 diff, ulong borrow)
    {
        bool swap = borrow != 0;
        if (swap)
        {
            (diff, _) = sub256Borrow(new U256(0, 0, 0, 0), diff);
        }
        return new diff256Swap(diff.dw0, diff.dw1, diff.dw2, diff.dw3, swap);
    }

    // cmp_int_256x256 compares two 256-bit values as unsigned magnitudes, returning -1, 0, or 1.
    internal static int cmp_int_256x256(
        long xDw0, long xDw1, long xDw2, long xDw3,
        long yDw0, long yDw1, long yDw2, long yDw3)
    {
        UInt128 xHi = U128Arith.fromLoHi_128_64x64(xDw2, xDw3).Value;
        UInt128 yHi = U128Arith.fromLoHi_128_64x64(yDw2, yDw3).Value;
        int cmpHi = xHi.CompareTo(yHi);
        if (cmpHi != 0)
        {
            return cmpHi;
        }

        UInt128 xLo = U128Arith.fromLoHi_128_64x64(xDw0, xDw1).Value;
        UInt128 yLo = U128Arith.fromLoHi_128_64x64(yDw0, yDw1).Value;
        return xLo.CompareTo(yLo);
    }
}

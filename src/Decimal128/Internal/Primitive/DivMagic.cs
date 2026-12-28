// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The magic divide-by-10 (D19): a fixed-reciprocal high-word multiply (the barrettStep
// pattern with a hardcoded constant), returning the quotient and the residue of the
// single discarded digit.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.U128Arith;
using static Decimal128.Internal.U256Mul;
using static Decimal128.Internal.ResidueClassify;

namespace Decimal128.Internal;

internal static class DivMagic
{
    // Divides by 10 via a fixed-reciprocal multiply (the barrettStep pattern with a
    // hardcoded constant), returning quotient and the residue of the single
    // discarded digit.
    internal static quot128Residue div1e1_q128res_128_magic(long xDw0, long xDw1)
    {
        U128 magic = U128.u128FromU64(0xCCCC_CCCC_CCCC_CCCDUL, 0xCCCC_CCCC_CCCC_CCCCUL);
        int shift = 3;
        U256 product = mul_256_128x128(xDw0, xDw1, magic.dw0, magic.dw1);
        U128 high = new U128(product.hi);
        U128 quot = shr_128_128(high.dw0, high.dw1, shift);
        U128 prod10 = mul_128_128x128(quot.dw0, quot.dw1, 10, 0);
        long rem = sub_128_128x128(xDw0, xDw1, prod10.dw0, prod10.dw1).dw0;
        Residue res = residueFromDecimalDigit((int)rem);
        return new quot128Residue(quot.dw0, quot.dw1, res);
    }
}

// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Trap probe: `Decimal128.TrapProbe <kernel> <arg>...` makes one primitive kernel call
// with the given 64-bit limbs (decimal, two's complement). A kernel that traps aborts the
// process through Verify.impossible (Environment.FailFast); one that returns exits 0.
// TestSupport.expectTrap launches it.

using Decimal128.Internal;

long[] a = args.Skip(1).Select(long.Parse).ToArray();
int p = (a.Length > 0) ? (int)a[^1] : 0;
switch (args[0])
{
    case "divRem_q128r64_128x64":
        U128DivRem.divRem_q128r64_128x64(a[0], a[1], a[2]);
        break;
    case "divRem_q128r128_128x128":
        U128DivRem.divRem_q128r128_128x128(a[0], a[1], a[2], a[3]);
        break;
    case "divRem_q256r64_256x64":
        U256DivRem64.divRem_q256r64_256x64(a[0], a[1], a[2], a[3], a[4]);
        break;
    case "add_256_256x64":
        U256AddSub.add_256_256x64(a[0], a[1], a[2], a[3], a[4]);
        break;
    case "add_256_256x128":
        U256AddSub.add_256_256x128(a[0], a[1], a[2], a[3], a[4], a[5]);
        break;
    case "add_256_256x256":
        U256AddSub.add_256_256x256(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]);
        break;
    case "sub_256_256x256":
        U256AddSub.sub_256_256x256(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]);
        break;
    case "mul_256_256x64":
        U256Mul.mul_256_256x64(a[0], a[1], a[2], a[3], a[4]);
        break;
    case "mul_256_256x128":
        U256Mul.mul_256_256x128(a[0], a[1], a[2], a[3], a[4], a[5]);
        break;
    case "mul_256_256x256":
        U256Mul.mul_256_256x256(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]);
        break;
    case "mulPow10_256_128":
        MulPow10.mulPow10_256_128(a[0], a[1], p);
        break;
    case "mulPow10_256_256":
        MulPow10.mulPow10_256_256(a[0], a[1], a[2], a[3], p);
        break;
    default:
        Console.Error.WriteLine("unknown kernel " + args[0]);
        return 2;
}
return 0;

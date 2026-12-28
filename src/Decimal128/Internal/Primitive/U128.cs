// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// U128 -- a pure 128-bit arithmetic magnitude (PrimitiveLayer.md Section 4.2). No
// role-specific meaning: coefficient, quotient and intermediate are roles layered on by
// usage, not subtypes. Core sees only the signed dword surface dw0/dw1, dw0 least
// significant (D23); the arithmetic vocabulary over this type lives in U128Arith.
//
// In C#: wraps the native System.UInt128, confining the native operations while
// exposing the signed dword surface.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal readonly struct U128 : IEquatable<U128>
{
    internal readonly UInt128 Value;

    internal U128(UInt128 value)
    {
        Value = value;
    }

    internal long dw0
    {
        get => (long)(ulong)Value;
    }

    internal long dw1
    {
        get => (long)(ulong)(Value >> 64);
    }

    internal static U128 u128FromU64(ulong dw0, ulong dw1)
    {
        return new U128(((UInt128)dw1 << 64) | dw0);
    }

    public bool Equals(U128 other)
    {
        return Value == other.Value;
    }

    public override bool Equals(object? obj)
    {
        return obj is U128 other && Equals(other);
    }

    public override int GetHashCode()
    {
        return Value.GetHashCode();
    }

    public static bool operator ==(U128 left, U128 right)
    {
        return left.Value == right.Value;
    }

    public static bool operator !=(U128 left, U128 right)
    {
        return left.Value != right.Value;
    }
}

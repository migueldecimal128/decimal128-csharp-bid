// The U128 magnitude type (CrossPlatformArchitecture.md §4.2).
// In C# we wrap the native System.UInt128 type to confine the native operations
// while exposing the signed dword surface (dw0, dw1) for the core layer.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal readonly struct U128 : IEquatable<U128>
{
    public readonly UInt128 Value;

    public U128(UInt128 value)
    {
        Value = value;
    }

    public long dw0
    {
        get => (long)(ulong)Value;
    }

    public long dw1
    {
        get => (long)(ulong)(Value >> 64);
    }

    public static U128 u128FromU64(ulong dw0, ulong dw1)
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

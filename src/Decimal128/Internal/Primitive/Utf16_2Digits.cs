// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
// UTF16_2_DIGIT_TABLE[n] is the two UTF-16 digits of n < 100 with a leading zero, the
// tens in the low half, so that one 4-byte store writes both into a char span on a
// little-endian host. A .NET string is UTF-16, so the printer renders UTF-16 code units,
// not bytes: 100 entries of 4 bytes (400 bytes) in place of the ports'
// ASCII_4_DIGIT_TABLE. The table is static data (ReadOnlySpan over an array literal),
// so it is not allocated.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Decimal128.Internal.Verify;

namespace Decimal128.Internal;

internal static class Utf16_2Digits
{
    private static ReadOnlySpan<uint> UTF16_2_DIGIT_TABLE => new uint[100]
    {
        0x00300030, 0x00310030, 0x00320030, 0x00330030, 0x00340030, 0x00350030, 0x00360030, 0x00370030,
        0x00380030, 0x00390030, 0x00300031, 0x00310031, 0x00320031, 0x00330031, 0x00340031, 0x00350031,
        0x00360031, 0x00370031, 0x00380031, 0x00390031, 0x00300032, 0x00310032, 0x00320032, 0x00330032,
        0x00340032, 0x00350032, 0x00360032, 0x00370032, 0x00380032, 0x00390032, 0x00300033, 0x00310033,
        0x00320033, 0x00330033, 0x00340033, 0x00350033, 0x00360033, 0x00370033, 0x00380033, 0x00390033,
        0x00300034, 0x00310034, 0x00320034, 0x00330034, 0x00340034, 0x00350034, 0x00360034, 0x00370034,
        0x00380034, 0x00390034, 0x00300035, 0x00310035, 0x00320035, 0x00330035, 0x00340035, 0x00350035,
        0x00360035, 0x00370035, 0x00380035, 0x00390035, 0x00300036, 0x00310036, 0x00320036, 0x00330036,
        0x00340036, 0x00350036, 0x00360036, 0x00370036, 0x00380036, 0x00390036, 0x00300037, 0x00310037,
        0x00320037, 0x00330037, 0x00340037, 0x00350037, 0x00360037, 0x00370037, 0x00380037, 0x00390037,
        0x00300038, 0x00310038, 0x00320038, 0x00330038, 0x00340038, 0x00350038, 0x00360038, 0x00370038,
        0x00380038, 0x00390038, 0x00300039, 0x00310039, 0x00320039, 0x00330039, 0x00340039, 0x00350039,
        0x00360039, 0x00370039, 0x00380039, 0x00390039,
    };

    // The two UTF-16 digits of n < 100, as one uint (the tens in the low half).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint utf16_2Digits(uint n)
    {
        verify("", n < 100);
        return Unsafe.Add(ref MemoryMarshal.GetReference(UTF16_2_DIGIT_TABLE), (nint)n);
    }

    // The four UTF-16 digits of n < 10^4, as one ulong (the first in the low quarter).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong utf16_4Digits(uint n)
    {
        verify("", n < 10000);
        uint hi = n / 100;
        return utf16_2Digits(hi) | ((ulong)utf16_2Digits(n - hi * 100) << 32);
    }

    // Unchecked stores into a char span: every caller writes inside the room its
    // buffer was given (D128Print.FORMAT_INTO_ROOM).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void storeChars2(ref char p, int at, uint w)
    {
        Unsafe.WriteUnaligned(ref Unsafe.As<char, byte>(ref Unsafe.Add(ref p, at)), w);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void storeChars4(ref char p, int at, ulong w)
    {
        Unsafe.WriteUnaligned(ref Unsafe.As<char, byte>(ref Unsafe.Add(ref p, at)), w);
    }

    // Writes exactly `count` digits of v (v < 10^count, leading zeros written) to
    // p[end - count .. end - 1], right to left: eight digits per divide by 10^8, then
    // four, two and one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void renderU64(ref char p, int end, ulong v, int count)
    {
        while (count >= 8)
        {
            ulong q = v / 100000000UL;
            uint r = (uint)(v - q * 100000000UL);
            uint hi = r / 10000;
            storeChars4(ref p, end - 8, utf16_4Digits(hi));
            storeChars4(ref p, end - 4, utf16_4Digits(r - hi * 10000));
            v = q;
            end -= 8;
            count -= 8;
        }
        if (count >= 4)
        {
            ulong q = v / 10000;
            storeChars4(ref p, end - 4, utf16_4Digits((uint)(v - q * 10000)));
            v = q;
            end -= 4;
            count -= 4;
        }
        if (count >= 2)
        {
            ulong q = v / 100;
            storeChars2(ref p, end - 2, utf16_2Digits((uint)(v - q * 100)));
            v = q;
            end -= 2;
            count -= 2;
        }
        if (count == 1)
        {
            Unsafe.Add(ref p, end - 1) = (char)('0' + (int)v);
        }
    }

    // Writes exactly `count` digits of the 128-bit value (lo, hi) to p[end - count ..
    // end - 1]: eight digits at a time by schoolbook division by 10^8 while the high
    // word is nonzero, then renderU64 on the low word.
    internal static void renderU128(ref char p, int end, long lo, long hi, int count)
    {
        const ulong mask32 = 0xFFFF_FFFFUL;
        ulong h = (ulong)hi, l = (ulong)lo;
        while (h != 0)
        {
            ulong q2 = h / 100000000UL;
            ulong r2 = h - q2 * 100000000UL;
            ulong s2 = (r2 << 32) | (l >> 32);
            ulong q1 = s2 / 100000000UL;
            ulong r1 = s2 - q1 * 100000000UL;
            ulong s1 = (r1 << 32) | (l & mask32);
            ulong q0 = s1 / 100000000UL;
            uint r0 = (uint)(s1 - q0 * 100000000UL);
            l = (q1 << 32) + q0;
            h = q2;
            uint rh = r0 / 10000;
            storeChars4(ref p, end - 8, utf16_4Digits(rh));
            storeChars4(ref p, end - 4, utf16_4Digits(r0 - rh * 10000));
            end -= 8;
            count -= 8;
        }
        renderU64(ref p, end, l, count);
    }
}

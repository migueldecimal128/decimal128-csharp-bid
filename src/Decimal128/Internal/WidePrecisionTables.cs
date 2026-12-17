// Constants of the wide-precision kernel, 12 words, least significant first, the top bit of the
// last word set: decimal128-c (core/src/WidePrecisionTables.h), from decimal128-c-libbid 648b420
// src/bid_wide_tables.h (make_wide_tables.py).
//
// In C#: each table is a ReadOnlySpan over data in the assembly image, as in
// ElementaryTables.cs.

namespace Decimal128.Internal;

internal static class WidePrecisionTables
{
    // ln 2, 768 fraction bits
    internal static ReadOnlySpan<ulong> WIDE_LN2 => [
        0x256fa0ec7657f74bUL, 0xb9ea9bc3b136603bUL, 0x1acbda11317c387eUL, 0x3e96ca16224ae8c5UL,
        0x27573b291169b825UL, 0xed2eae35c1382144UL, 0x559552fb4afa1b10UL, 0xe7b876206debac98UL,
        0x8a0d175b8baafa2bUL, 0x40f343267298b62dUL, 0xc9e3b39803f2f6afUL, 0xb17217f7d1cf79abUL,
    ];
}

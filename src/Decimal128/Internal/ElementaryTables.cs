// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// The constants of the elementary functions, least significant word first: the fixed-point
// exp and ln of pow and the elementary functions (FixedPointExpLog.cs,
// FixedPointElementary.cs) and ln 2, ln 10 and the reciprocals of 10^k of the
// multiple-precision evaluation (MultiPrecisionElementary.cs).
//
// Copied by a script, not by hand, from decimal128-c 08ba2cd (core/include/FixedPointTables.h,
// which decimal128-c-libbid 7180e91's make_fixed_tables.py wrote, and
// core/src/MultiPrecisionElementary.c with PowerOfTenReciprocals192.inc), and
// FIXED_INVLN2_511 and FIXED_INVLN10_512 from the same FixedPointTables.h at decimal128-c
// 670cf10 -- do not hand-edit.
//
// In C#: each table is a ReadOnlySpan over data in the assembly image (no allocation, no
// copy); a two-dimensional C table is stored row after row, and its ROW_WORDS constant
// gives the length of a row.

namespace Decimal128.Internal;

internal static class ElementaryTables
{
    // ln 10 - 2 and ln 2, 256 fraction bits
    internal static ReadOnlySpan<ulong> FIXED_LN10 => [0x0f187a0807c0b5caUL, 0x8a3fb3e76977e43aUL, 0xa95b58ae0b4c28a3UL, 0x4d763776aaa2b05bUL];

    internal static ReadOnlySpan<ulong> FIXED_LN2 => [0x8a0d175b8baafa2cUL, 0x40f343267298b62dUL, 0xc9e3b39803f2f6afUL, 0xb17217f7d1cf79abUL];

    // 1 / ln 2, 511 fraction bits; 1 / ln 10, 512 fraction bits
    internal static ReadOnlySpan<ulong> FIXED_INVLN2_511 => [0xc4bfaf0353df39b3UL, 0xea90b9e60c4a909fUL, 0x24d92f75c16be0b3UL, 0xde1c43f755176cd6UL, 0x8b25166cd1a13247UL, 0xeb577aa8dd695a58UL, 0xbe87fed0691d3e88UL, 0xb8aa3b295c17f0bbUL];

    internal static ReadOnlySpan<ulong> FIXED_INVLN10_512 => [0x37d15c696466d3daUL, 0x8c671decfe9c6e5eUL, 0x4911aac96323250aUL, 0x3aa1277d0a0179f9UL, 0x1d1f96a27bc7529eUL, 0x1f71a30122e4d101UL, 0x9aadd557d699ee19UL, 0x6f2dec549b9438caUL];

    // 10^-(16 j) is the row / 2^the shift, rounded down
    internal const int FIXED_P10_ROW_U64_COUNT = 4; // 6 rows
    internal static ReadOnlySpan<ulong> FIXED_P10 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x8000000000000000UL,
        0x23ccd3484db670aaUL, 0xbf716c1add27f085UL, 0x4c2ebe687989a9b3UL, 0xe69594bec44de15bUL,
        0x59e338e387ad8e28UL, 0x0b5b1aa028ccd99eUL, 0x67de18eda5814af2UL, 0xcfb11ead453994baUL,
        0x2d7c5b2adc630227UL, 0x3a63263a538df733UL, 0x5560c018580d5d52UL, 0xbb127c53b17ec159UL,
        0x0e128b5d938cfb3fUL, 0x2a1fee40d90aab31UL, 0x3f2398d747b36224UL, 0xa87fea27a539e9a5UL,
        0x3ad57881e73ed978UL, 0x021da8c6f15375a1UL, 0xdccd879fc967d41aUL, 0x97c560ba6b0919a5UL,
    ];

    // the shifts
    internal static ReadOnlySpan<ushort> FIXED_P10_SHIFT => [255, 309, 362, 415, 468, 521];

    // e^(i/4), 188 fraction bits
    internal const int EXP_T1_ROW_WORDS = 3; // 10 rows
    internal static ReadOnlySpan<ulong> EXP_T1 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x1000000000000000UL,
        0xec43887164bbe2b1UL, 0x67bc3b69baabe534UL, 0x148b5e3c3e818667UL,
        0x1f651f16c130b476UL, 0x72dfefab6df33f9bUL, 0x1a61298e1e069bc9UL,
        0x56208d5aaa84203cUL, 0x986addc7dcee21f2UL, 0x21df3b68cfb9ef7aUL,
        0x762e7160f38b4da5UL, 0xabf7158809cf4f3cUL, 0x2b7e151628aed2a6UL,
        0xe2b1b9c96cec0a54UL, 0xea9e08a299ccb1e2UL, 0x37d871db61f5dfcaUL,
        0x063c9d08d6a2b332UL, 0x6e4658d43e9de43dUL, 0x47b4ff993f15055fUL,
        0x1715276012d709b2UL, 0xe8026f762a8662e9UL, 0x5c12da416eb2fab7UL,
        0x11eb9ebd93c887ebUL, 0xce8ee881ada2aeeaUL, 0x763992e35376b730UL,
        0x7ff6f0614a7c1cffUL, 0x5732b338b50f59f2UL, 0x97cdc417a3f405a6UL,
    ];

    // e^(i/32) - 1, 192 fraction bits
    internal const int EXP_T2_ROW_WORDS = 3; // 8 rows
    internal static ReadOnlySpan<ulong> EXP_T2 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0xaa5017852446806bUL, 0x0bd083aba80c97a6UL, 0x08205601127ec98eUL,
        0xba29557587c246f9UL, 0xb1a019e225c9a951UL, 0x1082b577d34ed7d5UL,
        0xe7b47b51d4d864e8UL, 0x3d18cdba80eabc29UL, 0x192937074e0cd689UL,
        0x78bf0c84a957057dUL, 0xed688384e06b8d42UL, 0x2216045b6f5ccf9cUL,
        0x6542ec4461ea8a1eUL, 0x3767c0c59d7d934aUL, 0x2b4b58b372c79501UL,
        0x08e6b0a713048f18UL, 0xe0c48cb7c6649345UL, 0x34cb8170b58352d4UL,
        0x577607602144b394UL, 0x77bdc040c05156d7UL, 0x3e98deaa11dcbaa3UL,
    ];

    // e^(i/256) - 1, 192 fraction bits
    internal const int EXP_T3_ROW_WORDS = 3; // 8 rows
    internal static ReadOnlySpan<ulong> EXP_T3 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0xbcf00c930cec0edeUL, 0x8a2a42d26aa9ee67UL, 0x0100802ab55777d2UL,
        0x6f63923ddae1f48dUL, 0x326382bc73689d32UL, 0x0202015600445b0cUL,
        0x65b11db81591418bUL, 0xd9411a1cee76ca2dUL, 0x0304848362076a08UL,
        0x6f21041f46276ecbUL, 0xb864b3e9044e6b45UL, 0x04080ab55de3917aUL,
        0x4ef6a65a3035e9a8UL, 0xda1f7b86de3f8e86UL, 0x050c94ef7a206dc2UL,
        0x857a4e668c209c14UL, 0x5659d75e95b76e1aUL, 0x06122436410dd14eUL,
        0x7ec98c18610614cdUL, 0xdb328b919e690984UL, 0x0718b98f42084efbUL,
    ];

    // 1/n!, 192 fraction bits
    internal const int FIXED_FACT_ROW_WORDS = 3; // 21 rows
    internal static ReadOnlySpan<ulong> FIXED_FACT => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x8000000000000000UL,
        0xaaaaaaaaaaaaaaabUL, 0xaaaaaaaaaaaaaaaaUL, 0x2aaaaaaaaaaaaaaaUL,
        0xaaaaaaaaaaaaaaabUL, 0xaaaaaaaaaaaaaaaaUL, 0x0aaaaaaaaaaaaaaaUL,
        0x2222222222222222UL, 0x2222222222222222UL, 0x0222222222222222UL,
        0x5b05b05b05b05b06UL, 0x05b05b05b05b05b0UL, 0x005b05b05b05b05bUL,
        0x0d00d00d00d00d01UL, 0x00d00d00d00d00d0UL, 0x000d00d00d00d00dUL,
        0x01a01a01a01a01a0UL, 0xa01a01a01a01a01aUL, 0x0001a01a01a01a01UL,
        0xe3bc74aad8e671f5UL, 0x671f5583911ca002UL, 0x00002e3bc74aad8eUL,
        0xe392d8777c170b65UL, 0xd71cbbc05b4fa999UL, 0x0000049f93edde27UL,
        0x71c7880adcbc46dbUL, 0x138e3f9d1f92e0dfUL, 0x0000006b99159fd5UL,
        0xf425f600e7ba5b3dUL, 0x6c4bdaa26d4c3d67UL, 0x00000008f76c77fcUL,
        0xd7b4269d9babdfa2UL, 0x43684be51c198e91UL, 0x00000000b092309dUL,
        0xfd1f2754668c46d5UL, 0x603e4e905d6f8a2eUL, 0x000000000c9cba54UL,
        0x774657f48f5eaf64UL, 0x399dc0f88ec32b58UL, 0x0000000000d73f9fUL,
        0x8774657f48f5eaf6UL, 0xf399dc0f88ec32b5UL, 0x00000000000d73f9UL,
        0xcbbb8d7ff53ba469UL, 0x3b81856a53593028UL, 0x000000000000ca96UL,
        0x4435161554bc33cdUL, 0x3c31dcbecbbdd802UL, 0x0000000000000b41UL,
        0xf61dbdcb3a5abf5cUL, 0xa4da340a0ab92650UL, 0x0000000000000097UL,
        0x72b4afe3c2eaeff8UL, 0x950ae900808941eaUL, 0x0000000000000007UL,
    ];

    // 1/n, 192 fraction bits
    internal const int FIXED_INV_ROW_WORDS = 3; // 26 rows
    internal static ReadOnlySpan<ulong> FIXED_INV => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x8000000000000000UL,
        0x5555555555555555UL, 0x5555555555555555UL, 0x5555555555555555UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x4000000000000000UL,
        0x3333333333333333UL, 0x3333333333333333UL, 0x3333333333333333UL,
        0xaaaaaaaaaaaaaaabUL, 0xaaaaaaaaaaaaaaaaUL, 0x2aaaaaaaaaaaaaaaUL,
        0x9249249249249249UL, 0x4924924924924924UL, 0x2492492492492492UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x2000000000000000UL,
        0x71c71c71c71c71c7UL, 0xc71c71c71c71c71cUL, 0x1c71c71c71c71c71UL,
        0x999999999999999aUL, 0x9999999999999999UL, 0x1999999999999999UL,
        0x45d1745d1745d174UL, 0x745d1745d1745d17UL, 0x1745d1745d1745d1UL,
        0x5555555555555555UL, 0x5555555555555555UL, 0x1555555555555555UL,
        0xb13b13b13b13b13bUL, 0x3b13b13b13b13b13UL, 0x13b13b13b13b13b1UL,
        0x4924924924924925UL, 0x2492492492492492UL, 0x1249249249249249UL,
        0x1111111111111111UL, 0x1111111111111111UL, 0x1111111111111111UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x1000000000000000UL,
        0x0f0f0f0f0f0f0f0fUL, 0x0f0f0f0f0f0f0f0fUL, 0x0f0f0f0f0f0f0f0fUL,
        0x38e38e38e38e38e4UL, 0xe38e38e38e38e38eUL, 0x0e38e38e38e38e38UL,
        0x35e50d79435e50d8UL, 0xe50d79435e50d794UL, 0x0d79435e50d79435UL,
        0xcccccccccccccccdUL, 0xccccccccccccccccUL, 0x0cccccccccccccccUL,
        0x30c30c30c30c30c3UL, 0xc30c30c30c30c30cUL, 0x0c30c30c30c30c30UL,
        0xa2e8ba2e8ba2e8baUL, 0xba2e8ba2e8ba2e8bUL, 0x0ba2e8ba2e8ba2e8UL,
        0x90b21642c8590b21UL, 0x42c8590b21642c85UL, 0x0b21642c8590b216UL,
        0xaaaaaaaaaaaaaaabUL, 0xaaaaaaaaaaaaaaaaUL, 0x0aaaaaaaaaaaaaaaUL,
        0x3d70a3d70a3d70a4UL, 0xa3d70a3d70a3d70aUL, 0x0a3d70a3d70a3d70UL,
    ];

    // a / 2^6, just above 1 / (1 + i/2^3)
    internal static ReadOnlySpan<ushort> LOG_A1 => [64, 57, 52, 47, 43, 40, 37, 35];

    // -ln(a / 2^6), 192 fraction bits
    internal const int LOG_T1_ROW_WORDS = 3; // 8 rows
    internal static ReadOnlySpan<ulong> LOG_T1 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0xee75d01d2f5cf839UL, 0x07e9c5ccc062faabUL, 0x1da727638446a250UL,
        0xdc622be3d3d16e7cUL, 0x57d4ef4b901b99b9UL, 0x3527da7915b3c6deUL,
        0x7ac0c1726d83130eUL, 0x2d81af57139d42afUL, 0x4f0949dcccc60ed5UL,
        0xc945d3744ba7641aUL, 0x16bf4983e3860333UL, 0x65ce8d0c4d5ab73bUL,
        0x798d58b260eaf47cUL, 0x7e3375b2047fb219UL, 0x785228689c9b3653UL,
        0x452a3c16f46eba80UL, 0xbe2ad19415fe25a5UL, 0x8c47720791e53313UL,
        0xf03153c16a18d70aUL, 0xe549f9aaea3cb5e0UL, 0x9a81456cec642e0fUL,
    ];

    // a / 2^9, just above 1 / (1 + i/2^6)
    internal static ReadOnlySpan<ushort> LOG_A2 => [512, 505, 497, 490, 482, 475, 469, 462, 456, 449, 443];

    // -ln(a / 2^9), 192 fraction bits
    internal const int LOG_T2_ROW_WORDS = 3; // 11 rows
    internal static ReadOnlySpan<ulong> LOG_T2 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0xc4ad62c28a05707dUL, 0x03104602610fe08eUL, 0x03862e7098ebe0ccUL,
        0xd73c18e035951270UL, 0x5b44595cab183c2cUL, 0x079cafca04f39457UL,
        0x25e20baa00ae036aUL, 0x827cca0bcc06c2f9UL, 0x0b3e4a796a5dac20UL,
        0x897e8027f5b25513UL, 0x3606d89093278a93UL, 0x0f7518e0035c3dd8UL,
        0xdccafae851494c99UL, 0x4abf23bdc2c4f786UL, 0x1333d7f8183f4b6aUL,
        0xdaacf95c609055ddUL, 0x4c9d3301c090ed8aUL, 0x1674f089365a7999UL,
        0xc7a919c22b3a87bcUL, 0x28d77f06f69a6418UL, 0x1a4e7640b1bc37a9UL,
        0xee75d01d2f5cf839UL, 0x07e9c5ccc062faabUL, 0x1da727638446a250UL,
        0x28ddbdcb82b20278UL, 0x6affd511b534b72aUL, 0x219cfd9b9985194bUL,
        0xf698d9c23c6ad0f7UL, 0x359302e667771d5aUL, 0x250ea7782357494eUL,
    ];

    // a / 2^12, just above 1 / (1 + i/2^9)
    internal static ReadOnlySpan<ushort> LOG_A3 => [4096, 4089, 4081, 4073, 4065, 4057, 4049, 4041, 4033, 4026, 4018];

    // -ln(a / 2^12), 192 fraction bits
    internal const int LOG_T3_ROW_WORDS = 3; // 11 rows
    internal static ReadOnlySpan<ulong> LOG_T3 => [
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x3322f1b219ba36e8UL, 0x70aa7986df79c540UL, 0x0070188727ae67b8UL,
        0xf93e8d293b96a6e0UL, 0x1fc26cccb7e4b5b0UL, 0x00f070c68195713fUL,
        0x2abc9c83836bd0bdUL, 0xf5b5cfc687f50b28UL, 0x0171097e8d2eab3fUL,
        0x987e8c12e6b62206UL, 0xb21b02c904939d9cUL, 0x01f1e2f030b45d7fUL,
        0xec10ca71f2661f23UL, 0xeff59b4e44065b64UL, 0x0272fd5cb490f8c2UL,
        0x5351020351ad996dUL, 0x71b546754badea96UL, 0x02f45905c4258c91UL,
        0x6f8f018b6abb0920UL, 0x8077d52fb696a1ccUL, 0x0375f62d6e923361UL,
        0xe14342867623d948UL, 0x9ec5f9384d383363UL, 0x03f7d51627807b24UL,
        0x2286d000e55d7417UL, 0x4daa716eb31a2592UL, 0x0469ae46b1cce187UL,
        0xacefb1c8602f43a1UL, 0x23a02f82a1d4737cUL, 0x04ec092de3159a5eUL,
    ];

    // ln 2 * 2^576, truncated to 9 words (MultiPrecisionElementary.c LN2_WORDS)
    internal static ReadOnlySpan<ulong> MULTI_PRECISION_LN2_WORDS => [0x3e96ca16224ae8c5UL, 0x27573b291169b825UL, 0xed2eae35c1382144UL, 0x559552fb4afa1b10UL, 0xe7b876206debac98UL, 0x8a0d175b8baafa2bUL, 0x40f343267298b62dUL, 0xc9e3b39803f2f6afUL, 0xb17217f7d1cf79abUL];

    // ln 10 * 2^574, truncated to 9 words (MultiPrecisionElementary.c LN10_WORDS)
    internal static ReadOnlySpan<ulong> MULTI_PRECISION_LN10_WORDS => [0x782cf8a28a8c911eUL, 0xfb8f788402e516d6UL, 0x2c622418410be2daUL, 0xcc70cbc02c5f0d68UL, 0x962f02d7b1a8105cUL, 0x83c61e8201f02d72UL, 0xe28fecf9da5df90eUL, 0xea56d62b82d30a28UL, 0x935d8dddaaa8ac16UL];

    // Row k-1 is the first 192 bits of 10^-k: the integer part of 2^(t+191) / 10^k, where
    // 10^k has t bits (PowerOfTenReciprocals192.inc)
    internal const int POWER_OF_TEN_RECIPROCALS_ROW_WORDS = 3; // 38 rows
    internal static ReadOnlySpan<ulong> POWER_OF_TEN_RECIPROCALS => [
        0xccccccccccccccccUL, 0xccccccccccccccccUL, 0xccccccccccccccccUL,
        0xd70a3d70a3d70a3dUL, 0x3d70a3d70a3d70a3UL, 0xa3d70a3d70a3d70aUL,
        0x78d4fdf3b645a1caUL, 0x645a1cac083126e9UL, 0x83126e978d4fdf3bUL,
        0xc154c985f06f6944UL, 0xd3c36113404ea4a8UL, 0xd1b71758e219652bUL,
        0xcddd6e04c0592103UL, 0x0fcf80dc33721d53UL, 0xa7c5ac471b478423UL,
        0xd7e45803cd141a69UL, 0xa63f9a49c2c1b10fUL, 0x8637bd05af6c69b5UL,
        0x8ca08cd2e1b9c3dbUL, 0x3d32907604691b4cUL, 0xd6bf94d5e57a42bcUL,
        0x3d4d3d758161697cUL, 0xfdc20d2b36ba7c3dUL, 0xabcc77118461cefcUL,
        0xfdd7645e011abac9UL, 0x31680a88f8953030UL, 0x89705f4136b4a597UL,
        0x2fbf06fcce912adcUL, 0xb573440e5a884d1bUL, 0xdbe6fecebdedd5beUL,
        0xf2ff38ca3eda88b0UL, 0xf78f69a51539d748UL, 0xafebff0bcb24aafeUL,
        0xf598fa3b657ba08dUL, 0xf93f87b7442e45d3UL, 0x8cbccc096f5088cbUL,
        0x88f4c3923bf900e2UL, 0x2865a5f206b06fb9UL, 0xe12e13424bb40e13UL,
        0x6d909c74fcc733e8UL, 0x538484c19ef38c94UL, 0xb424dc35095cd80fUL,
        0x57a6e390ca38f653UL, 0x0f9d37014bf60a10UL, 0x901d7cf73ab0acd9UL,
        0xbf716c1add27f085UL, 0x4c2ebe687989a9b3UL, 0xe69594bec44de15bUL,
        0xff8df0157db98d37UL, 0x09befeb9fad487c2UL, 0xb877aa3236a4b449UL,
        0x32d7f344649470f9UL, 0x3aff322e62439fcfUL, 0x9392ee8e921d5d07UL,
        0x1e2652070753e7f4UL, 0x2b31e9e3d06c32e5UL, 0xec1e4a7db69561a5UL,
        0x181ea8059f76532aUL, 0x88f4bb1ca6bcf584UL, 0xbce5086492111aeaUL,
        0x467eecd14c5ea8eeUL, 0xd3f6fc16ebca5e03UL, 0x971da05074da7beeUL,
        0x70cb148213caa7e4UL, 0x5324c68b12dd6338UL, 0xf1c90080baf72cb1UL,
        0x8d6f439b43088650UL, 0x75b7053c0f178293UL, 0xc16d9a0095928a27UL,
        0xd78c3615cf3a050cUL, 0xc4926a9672793542UL, 0x9abe14cd44753b52UL,
        0x8c1389bc7ec33b47UL, 0x3a83ddbd83f52204UL, 0xf79687aed3eec551UL,
        0x3cdc6e306568fc39UL, 0x95364afe032a819dUL, 0xc612062576589ddaUL,
        0xca49f1c05120c9c7UL, 0x775ea264cf55347dUL, 0x9e74d1b791e07e48UL,
        0x76dcb60081ce0fa5UL, 0x8bca9d6e188853fcUL, 0xfd87b5f28300ca0dUL,
        0x5f16f80067d80c84UL, 0x096ee45813a04330UL, 0xcad2f7f5359a3b3eUL,
        0x18df2ccd1fe00a03UL, 0xa1258379a94d028dUL, 0xa2425ff75e14fc31UL,
        0x4718f0a419800802UL, 0x80eacf948770ced7UL, 0x81ceb32c4b43fcf4UL,
        0x0b5b1aa028ccd99eUL, 0x67de18eda5814af2UL, 0xcfb11ead453994baUL,
        0x6f7c154ced70ae18UL, 0xecb1ad8aeacdd58eUL, 0xa6274bbdd0fadd61UL,
        0xbf967770bdf3be79UL, 0xbd5af13bef0b113eUL, 0x84ec3c97da624ab4UL,
        0x65bd8be79652ca5cUL, 0x955e4ec64b44e864UL, 0xd4ad2dbfc3d07787UL,
        0xeafe098611dbd516UL, 0xdde50bd1d5d0b9e9UL, 0xaa242499697392d2UL,
        0xbbfe6e04db164412UL, 0x7e50d64177da2e54UL, 0x881cea14545c7575UL,
        0x2cca49a15e8a0683UL, 0x96e7bd358c904a21UL, 0xd9c7dced53c72255UL,
    ];
}

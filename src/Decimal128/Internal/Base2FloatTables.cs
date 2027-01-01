// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
// Constants of the base-2 float kernel, 12 words, least significant first, the top bit of the
// last word set: decimal128-c (core/src/Base2FloatTables.h), from decimal128-c-libbid 648b420
// src/bid_wide_tables.h (make_wide_tables.py), transcribed by a script -- do not hand-edit.
// BASE2_FLOAT_INV_PI is not 12 words and its top bit is not set.

namespace Decimal128.Internal;

internal static class Base2FloatTables
{
    // ln 2, 768 fraction bits
    internal static ReadOnlySpan<ulong> BASE2_FLOAT_LN2 =>
    [
        0x256fa0ec7657f74bUL, 0xb9ea9bc3b136603bUL, 0x1acbda11317c387eUL, 0x3e96ca16224ae8c5UL,
        0x27573b291169b825UL, 0xed2eae35c1382144UL, 0x559552fb4afa1b10UL, 0xe7b876206debac98UL,
        0x8a0d175b8baafa2bUL, 0x40f343267298b62dUL, 0xc9e3b39803f2f6afUL, 0xb17217f7d1cf79abUL
    ];

    // pi / 4, 768 fraction bits (pi with the exponent 2)
    internal static ReadOnlySpan<ulong> BASE2_FLOAT_PI =>
    [
        0xee386bfb5a899fa6UL, 0x0bff5cb6f406b7edUL, 0xf44c42e9a637ed6bUL, 0xe485b576625e7ec6UL,
        0x4fe1356d6d51c245UL, 0x302b0a6df25f1437UL, 0xef9519b3cd3a431bUL, 0x514a08798e3404ddUL,
        0x020bbea63b139b22UL, 0x29024e088a67cc74UL, 0xc4c6628b80dc1cd1UL, 0xc90fdaa22168c234UL
    ];

    // 1/pi, 338 words (21,632 fraction bits), for the reduction of sin, cos and tan of any decimal128:
    // the multiply keeps the window of it that matters (turns), and the fixed-point path the top 8 words
    internal const int BASE2_FLOAT_INV_PI_WORDS = 338;
    internal static ReadOnlySpan<ulong> BASE2_FLOAT_INV_PI =>
    [
        0xb8f15baad4c53e00UL, 0xaa99f8531eda1cccUL, 0xc93a49a71c05497bUL, 0x3c71553b2867f0aaUL,
        0x7e4fd2fb951c4e34UL, 0x1361183878020a09UL, 0x42cb4bb595648fc5UL, 0x8f0de886da69c34fUL,
        0x405005b95188ae2fUL, 0x5325ee01615f09dfUL, 0xcac711a49bcc1afaUL, 0xb0f11bf8d1104f7fUL,
        0xe31a1ab3136ada18UL, 0x748ec903e8a25751UL, 0x6860e4b02b8c975bUL, 0x26a87e1afad76ad1UL,
        0xe518c10a5ab6f4ffUL, 0x6dcf3b7adcd78ae7UL, 0x64098a42fce95fddUL, 0xaf9a29f15ad564d7UL,
        0xeb21a7ec8e6fa2a1UL, 0x282debe40670ca35UL, 0x37ec8b18d8dfe5daUL, 0x67f3f83a01ea6b02UL,
        0x317d3d8b7a6cd315UL, 0x58994b2e7fa81b31UL, 0xd62cae2aef10961cUL, 0x9297a5e3dc52c8bfUL,
        0xba0ad0eab591b7fbUL, 0x98028d7810d04fe5UL, 0x73c9e7eab54796b9UL, 0x4372b546e1a1b118UL,
        0xe2b60198db9dc5fcUL, 0x0f6a82f4cc23a1cfUL, 0xf56458e564b59bf9UL, 0xb51cfc7518cf1c0eUL,
        0x0526ef7f2b880841UL, 0x533b424ab28f55cfUL, 0x77061097f9aeb6c4UL, 0xb02b56d5eb17b24bUL,
        0xb88e8a2434c8a406UL, 0x135e22aaf3ac2e5aUL, 0x9a392333bd0d09cfUL, 0x0586d2e73fac560cUL,
        0xf404d7c8a486b9efUL, 0xf35906aadda89bbcUL, 0xfb0cec41c60e330cUL, 0xfcd9b892d39116fdUL,
        0x706017077e20505dUL, 0xecb76173ebaab182UL, 0x2428ae9697a74aaaUL, 0x2bf100cb78f41cdfUL,
        0x5e2f2e6753844a6eUL, 0x20d377518c3bad13UL, 0xb9edb0da7f119f36UL, 0x97d4d82879eefcfaUL,
        0x995d7c243396468dUL, 0xea2cbdc6152241f9UL, 0x75b20ee85dd1f2acUL, 0x3945dee770b070a1UL,
        0x48cc167d988d8d04UL, 0x5564973274432b98UL, 0x789a9de3520d2568UL, 0x92a4b6d97132592fUL,
        0xc84a6fc988e85a15UL, 0x23e06a968f8cd6e9UL, 0xdf85e11a913a3f51UL, 0xfc31739df9479cdaUL,
        0x9d4ea009e8660df2UL, 0x470b19da9dd8c40eUL, 0x1c9ec75291d51983UL, 0xd4a7ec5700f330daUL,
        0x128f3f9f6c4ba75dUL, 0xa3fbd4ca61d569c9UL, 0xbf4518dd9b2c4adbUL, 0x30296e9a7c2b1d75UL,
        0xa39385d5e1d39a5dUL, 0x53a59c7e2675595dUL, 0xc4d94af9b25478d7UL, 0x26ac80c038f0709fUL,
        0x9a003b80692afa7eUL, 0x412e1935ad93a376UL, 0xb6f6b93d469cd4dcUL, 0x1b0b4f9d6250d141UL,
        0xdaeb6fc130eecb01UL, 0xa6bf37a88cd2d5fcUL, 0xab0a047890954edaUL, 0x3f195c87c77ad3f3UL,
        0x654c2731c13811beUL, 0x67345a7684904fa2UL, 0xb48cca4d4a94d414UL, 0xee28d231ee93eef0UL,
        0xd1b2d8c99e85be5eUL, 0x134533fbdfc90695UL, 0x3dedf2e11d62757aUL, 0x1344449e3c726254UL,
        0x150d1640095fa1c8UL, 0xca3c9643b0883da6UL, 0x62a3b121c29dc310UL, 0xe9e7e287d72d6dc3UL,
        0x452ce295fd4a62e0UL, 0x7da4f4ab7fe5078eUL, 0x9cf371c4ea4f72a0UL, 0x84372cc31510c1a3UL,
        0x7b2a91c415aadd20UL, 0x2f5233bdbd565d51UL, 0xa175b3efceff2feaUL, 0x4fa02aa3ee1d3a70UL,
        0x10a5413d90e7cc6eUL, 0xcba6441b68fcd9c9UL, 0x02b4f85932d3c43fUL, 0xa8d899cc876bd4a4UL,
        0x9c13414df3e55206UL, 0x569c6e49b3d5742aUL, 0x2b573cf29b114491UL, 0xe02a4f7d4327fe03UL,
        0x1610ebf9accc3d6cUL, 0xeeee8e16d08c57a3UL, 0xe341a8881f6c2438UL, 0x0be4cdac30de2bf0UL,
        0x6ecdc733f799c95cUL, 0x775e1a662ef4302fUL, 0xdafa7ae5fe16de1aUL, 0x1377291f8788bf88UL,
        0xdc380d324ab4b02dUL, 0x2a956b63604b0c85UL, 0x29c64ca766112a6eUL, 0xb5257dec0e17c25aUL,
        0x109c646c8d857e40UL, 0x77e49a97309c97a2UL, 0x426a74d4da7e68f7UL, 0xfa70b69dc7164371UL,
        0x1f662f88a505fefdUL, 0xdc906b552f35ce15UL, 0x2bb7c4ab1671e74cUL, 0x5a07666796c4891aUL,
        0x9b62ca2b546c5ad4UL, 0x4be213d418e1b778UL, 0x6c89ecf65cdd45feUL, 0xdf7efef7a2ab1b3fUL,
        0x333f0b1480bb3d4fUL, 0x3a160a86860c40caUL, 0x125d3a303ef2c56cUL, 0x64daa8805b86d971UL,
        0xe354e7fbefb994ddUL, 0xceb766bdb91f3508UL, 0x8449ba2ebe5956b5UL, 0xfff13537637ed860UL,
        0x1ac8b7e2f00446ebUL, 0xfe94f9eb73e53e11UL, 0x07211f0e43e230f4UL, 0x6349372e975676a2UL,
        0x0c232fbaaafadee9UL, 0xb489ed781e1d5d23UL, 0xe1cbd26a2c3be2f1UL, 0x323e6c324d98df6cUL,
        0xa764656b20f9f46fUL, 0x3dee036622f07d14UL, 0xb94a9d83519aa060UL, 0x59242aa8877d8f61UL,
        0xb58380d658466860UL, 0x6f64fab05f88b2a6UL, 0x40009066436eb8dbUL, 0x2fabd2589f8a4a9cUL,
        0xe3fa46a686d31d10UL, 0x27de7c16cc2d6bcaUL, 0xa7b5345415252d62UL, 0x44bdff7982cf5fdcUL,
        0x43957eed5b12b59aUL, 0xb2058a46a0cb6f5fUL, 0x8013f80a3fc303f0UL, 0x652e35040baa972aUL,
        0xe0edcdde8bd5c0d1UL, 0x7cda65ed08e85f3eUL, 0x9069d159852e97a1UL, 0x16a046d066a7ccd2UL,
        0x34c7bbff93c00186UL, 0x846a58f510fb8b72UL, 0xe1d90e9b1950d25bUL, 0xb709f2182ed49742UL,
        0xa85bea8f627899afUL, 0x702b3580a94c9baaUL, 0x0931422e5ca4b0b8UL, 0x02d06ead23b790e9UL,
        0x7eb65fd100527236UL, 0xb092e73864dc6598UL, 0xc20b6f982196e39aUL, 0x9cb3caaddf98a46bUL,
        0x5ea6d7f3d9b736c7UL, 0x1419b3b0c30c1575UL, 0x0ab742ffc3fe839fUL, 0x3b727e548338401fUL,
        0xfd7f6dc4fedf44b6UL, 0x95090b16dbee7ef2UL, 0x83ed07553b50acbdUL, 0xdb5a1694bf4025d3UL,
        0xcd578049a9d6822bUL, 0xe3c85b6d951d12d1UL, 0x6ede2e1fb6ef680fUL, 0xfa406317f8564d76UL,
        0xd6e1ed2443502efbUL, 0x6896f8d8e0ccc63bUL, 0x5d335567e7bb0e81UL, 0x75f7ac254ddbed62UL,
        0xc4a9d36371373780UL, 0xbb7c918245bdb90bUL, 0xe0e9079f85e6bc2dUL, 0x998d55785432a7d2UL,
        0x74a127525f09da91UL, 0x599ec78dab84e69bUL, 0x8203117d0ef26cd2UL, 0x184055fb46330ae5UL,
        0xfcb579df3aefc994UL, 0x94dfab2b9d7fa3dcUL, 0x3326b25b82f69832UL, 0x8aefd0d7006d7d86UL,
        0xb41bedfe55d0d718UL, 0xef318cf7c63b2945UL, 0x54f34a4955b4216eUL, 0xe352e527669bd39bUL,
        0x2de1ec62497aa5d6UL, 0x98b683da1c8a9006UL, 0x81fb7804c62015ccUL, 0xce3d16cbab60419fUL,
        0x76d789132e26e136UL, 0x07551d28e1518ed7UL, 0xbb41b2199d848d4aUL, 0x916dd50a05179344UL,
        0x6913baa4fb5b75ddUL, 0xdcc4e3dea0080279UL, 0x0c2c8ad2b15de5b0UL, 0x3625ffed87c81c3bUL,
        0x4908886c7407d7c0UL, 0x9b8ad0402e49c02dUL, 0x6ef3db8b9def8415UL, 0xef2098ce9cc94638UL,
        0x9fd1feca21c64306UL, 0x331ef03241eecbcbUL, 0x93fe005438f524e1UL, 0x52024a03bbb81879UL,
        0x4844ecc42839165fUL, 0x5666632a0a56b571UL, 0xb5a4dd138e94b4cbUL, 0xda62bb750bfcc3beUL,
        0x4e8393a8022eed9dUL, 0x8485b4fa956ab30aUL, 0x2dea38a7372a22e0UL, 0x886c369924193aa6UL,
        0xc4c294a92ae0321bUL, 0xd92f9f6e81aea03fUL, 0x99cc103f25fab431UL, 0x48da28a9e8f90567UL,
        0x37778b4fd34a477bUL, 0x126b5ed33efbb924UL, 0x77164855238173baUL, 0x98008606b40425acUL,
        0x1298c69cba7b8e02UL, 0x2ec6dc0acf84f2deUL, 0x24365233a1393899UL, 0x1b2faf877eddda4dUL,
        0x73714b98ccb5f6c4UL, 0xa0c4effa4bca7442UL, 0xcb6598a50b3cf13cUL, 0xaa864853b90ff3b5UL,
        0x9761492397993db6UL, 0xce09443d9055cfdaUL, 0x38e0d9849779a285UL, 0xd9947c63ca02c99fUL,
        0x7a9f09c078f661f3UL, 0x5f00664a0f776738UL, 0xea72a494886afefeUL, 0x48d926f98b8056a1UL,
        0xa309622ce22262e4UL, 0xe13be4890a13024dUL, 0x9b6ce569541446b0UL, 0xc0c6b3e09322e52aUL,
        0xb7b1d316e5dffa77UL, 0xbc39c52d4657deebUL, 0xbbae41e151c41e30UL, 0x055a4ce9f953033fUL,
        0x212fd76730b55214UL, 0xa52469b3886c6ed5UL, 0x7abfd856f9748f21UL, 0x31094180a441adc7UL,
        0x8ef9adf00c1a0997UL, 0x8465bef028600bd3UL, 0x26ac711965630b71UL, 0x4def141169744314UL,
        0xaeebef0b6f1dac49UL, 0x66e277849b366a1fUL, 0xb29144f419305ff3UL, 0xcca3fdd66c3fbf5bUL,
        0xff98cfb50f3330abUL, 0x8f800d8578efe70cUL, 0x923bc56b11aa2d5cUL, 0x6ceb1d9c4253e591UL,
        0xd83d738a8bab24e0UL, 0xb255ebb87c3e31abUL, 0x8c0851fe3b26954eUL, 0xd3da6aaa9bfb1f6bUL,
        0x4d803119be695a4bUL, 0x233ec316b8f1cd63UL, 0x6256a0a6962e8006UL, 0x8ae30a5ace8ce1e1UL,
        0x7d376abb9698219dUL, 0xc3f890c83e3e1235UL, 0x4f9d0f9ae5793f8eUL, 0xe19e9377b58f2f7cUL,
        0x19616f27cc193eddUL, 0x52ff83829fbf19f4UL, 0x6ed7a268ab8c829fUL, 0x41ace23b45cb0e53UL,
        0x0ce1b3e6ee740495UL, 0xb0713de04635a3e2UL, 0x83030aab6539d464UL, 0x46ffec4026b99398UL,
        0x32ccc2af8a503420UL, 0xd4f1c8b0af730d84UL, 0xf867de104d7a1b0eUL, 0x2b0198237e3db5d5UL,
        0x35fdafd88fc6ae84UL, 0x9e839cfbc5294975UL, 0xba93dd63f5f2f8bdUL, 0xa7a31fb34f2ff516UL,
        0xb69b3f6793e584dbUL, 0xf79788c5ad05368fUL, 0x8ffc4bffef02cc07UL, 0x4e422fc5defc941dUL,
        0x9cc8eb1cc1a99cfaUL, 0x74ce38135a2fbf20UL, 0x74411afa975da242UL, 0x7f0ef58e5894d39fUL,
        0x0324977504e8c90eUL, 0xdb92371d2126e970UL, 0xff28b1d5ef5de2b0UL, 0x6db14acc9e21c820UL,
        0xfe13abe8fa9a6ee0UL, 0x517cc1b727220a94UL
    ];
}

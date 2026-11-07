// D38 constants for the exp / exp10 Padé kernels. Compile-time D38 literals (raw
// limbs + pre-packed qExpAndSignBit), transliterated byte-for-byte from the Swift
// Core D128ExpConstants.swift (itself from the C port's gen_pade.c output). The Q
// (denominator) weights are P(-z): the odd-index weights negated.

namespace Decimal128.Internal;

internal static class D128ExpConstants
{
    public static readonly D38 D38_EIGHT = new D38(0, 0x8, 0);  // 8

    // ln(10) to 50 significant digits, as a U256 coefficient * 10^-49 (LN10_50).
    public static readonly U256 U256_LN10_50_COEFF = new U256(
        unchecked((long)15733924570658476943UL),   // dw0
        unchecked((long)10197472284333201977UL),   // dw1
        67666894227L,                               // dw2
        0L);                                        // dw3
    public const int LN10_50_QEXP = -49;

    // [9,9] Padé numerator weights for exp(z).
    public static readonly D38[] padeExpPWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(-2, 0x5, 0),
        new D38(-76, 0x3d5b8b8f0f0f0f0f, 0x08d9ccc8831ee9f0),
        new D38(-78, 0x597ad630a0a0a0a1, 0x0ce84aa469e26a7e),
        new D38(-80, 0x597ad630a0a0a0a1, 0x0ce84aa469e26a7e),
        new D38(-82, 0x3fea06b505050505, 0x09383550ddeade5a),
        new D38(-86, 0x3aa301932d6f132d, 0x2f47a1d336f6185f),
        new D38(-88, unchecked((long)0xb9835bfdb4cc3db5UL), 0x10e2b9cb6f0ebf8f),
        new D38(-92, unchecked((long)0xbce4b9cc3dd02f27UL), 0x266060714238caa3),
        new D38(-96, 0x0ac5403844ae6d47, 0x2aa3f9616606367d),
    };
    // Q(z) = P(-z): odd-index weights negated.
    public static readonly D38[] padeExpQWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(-1, 0x5, 0),
        new D38(-76, 0x3d5b8b8f0f0f0f0f, 0x08d9ccc8831ee9f0),
        new D38(-77, 0x597ad630a0a0a0a1, 0x0ce84aa469e26a7e),
        new D38(-80, 0x597ad630a0a0a0a1, 0x0ce84aa469e26a7e),
        new D38(-81, 0x3fea06b505050505, 0x09383550ddeade5a),
        new D38(-86, 0x3aa301932d6f132d, 0x2f47a1d336f6185f),
        new D38(-87, unchecked((long)0xb9835bfdb4cc3db5UL), 0x10e2b9cb6f0ebf8f),
        new D38(-92, unchecked((long)0xbce4b9cc3dd02f27UL), 0x266060714238caa3),
        new D38(-95, 0x0ac5403844ae6d47, 0x2aa3f9616606367d),
    };

    // [9,9] Padé numerator weights for 10^z.
    public static readonly D38[] padeExp10PWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(-74, unchecked((long)0x807c96848fd5346eUL), 0x08a94f0cdd576cac),
        new D38(-76, 0x21cc2113a7fd8d45, 0x2eed0a571e8de5b0),
        new D38(-76, unchecked((long)0xf4e9363a62617bf3UL), 0x0fc1e71d7bcd64d7),
        new D38(-78, 0x537b20eabe312f13, 0x2448678953f745ea),
        new D38(-80, 0x560b758714d33fc3, 0x3bacac2d9d34d9d1),
        new D38(-82, unchecked((long)0xfd639a8b96c97b33UL), 0x4676e43cf59484ef),
        new D38(-84, unchecked((long)0xf0199ba9f1621e42UL), 0x39f250b64ef98cc1),
        new D38(-86, unchecked((long)0x966b9d1214d97312UL), 0x1e530442c4685593),
        new D38(-88, 0x53324cc0c47f6de9, 0x07c21ca062c8cf5b),
    };
    public static readonly D38[] padeExp10QWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(-73, unchecked((long)0x807c96848fd5346eUL), 0x08a94f0cdd576cac),
        new D38(-76, 0x21cc2113a7fd8d45, 0x2eed0a571e8de5b0),
        new D38(-75, unchecked((long)0xf4e9363a62617bf3UL), 0x0fc1e71d7bcd64d7),
        new D38(-78, 0x537b20eabe312f13, 0x2448678953f745ea),
        new D38(-79, 0x560b758714d33fc3, 0x3bacac2d9d34d9d1),
        new D38(-82, unchecked((long)0xfd639a8b96c97b33UL), 0x4676e43cf59484ef),
        new D38(-83, unchecked((long)0xf0199ba9f1621e42UL), 0x39f250b64ef98cc1),
        new D38(-86, unchecked((long)0x966b9d1214d97312UL), 0x1e530442c4685593),
        new D38(-87, 0x53324cc0c47f6de9, 0x07c21ca062c8cf5b),
    };
}

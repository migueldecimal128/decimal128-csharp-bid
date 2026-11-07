// D38 constants for the ln / log10 Padé kernels. Compile-time D38 literals,
// transliterated byte-for-byte from the Swift Core D128LogConstants.swift.

using static Decimal128.Internal.D38;

namespace Decimal128.Internal;

internal static class D128LogConstants
{
    public static readonly D38 D38_ONE = new D38(0, 0x1, 0);  // 1

    /// The square-root reduction stops once |c' - 1| < this (0.02).
    public static readonly D38 D38_Z_THRESHOLD = new D38(-4, 0x2, 0);

    /// D38 from a signed integer (exact, qExp 0).
    public static D38 d38_fromInt32(int n)
    {
        ulong mag = (ulong)System.Math.Abs((long)n);
        return new D38(n < 0, 0, unchecked((long)mag), 0);
    }

    /// Scientific exponent: the power of ten of the leading digit.
    public static int d38_sciExp(D38 x) => d38_qExp(x) + d38_digitLen(x) - 1;

    // ln(10), 38 significant digits.
    public static readonly D38 D38_LN10 = new D38(-74, 0x00f92d091faa68dc, 0x11529e19baaed959);

    // [9,9] Padé numerator weights for ln(1+z).
    public static readonly D38[] padeLnPWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(0, 0x4, 0),
        new D38(-74, unchecked((long)0xbc36842028282828UL), 0x314e64d038518c90),
        new D38(-74, 0x27488fa078787878, 0x2a982984f704c5d4),
        new D38(-74, 0x1a5a896387878788, 0x14c9cc2f45e3cf10),
        new D38(-76, 0x5788ac7ebebebebf, 0x38f0a5705c9c3656),
        new D38(-76, unchecked((long)0xebef05ad2fd2fd30UL), 0x0824a912390f6e71),
        new D38(-80, 0x7d4672b3db9813dc, 0x32f0cc901cdcd34f),
        new D38(-82, 0x5fa4c0d2d5a88fed, 0x08c137256360cf1e),
    };

    // [9,9] Padé numerator weights for log10(1+z).
    public static readonly D38[] padeLog10PWeights = new D38[]
    {
        new D38(-76, 0x28178c5edd064c45, 0x20ac351d00b129f6),
        new D38(-74, 0x10096b592535b81c, 0x0d11aed866ad43fc),
        new D38(-74, unchecked((long)0xa591f174e2edaa35UL), 0x1569d60291a54dd2),
        new D38(-74, unchecked((long)0xb894dca6a68cfa3eUL), 0x127f9e124d917b85),
        new D38(-74, unchecked((long)0x95fefa404fd2918aUL), 0x09073a324ab1dbab),
        new D38(-76, unchecked((long)0xc3fdbe9216b877f8UL), 0x18ba8e9976fc8d2f),
        new D38(-78, 0x0132cecbf4de069b, 0x235d90b315d91582),
        new D38(-80, 0x29dff48f5573e1bb, 0x161f8c0d446616b4),
        new D38(-84, 0x731975963a3039ef, 0x2605799130309d63),
    };

    // Shared [9,9] Padé denominator weights (ln and log10).
    public static readonly D38[] padeLogQWeights = new D38[]
    {
        new D38(0, 0x1, 0),
        new D38(-2, 0x2d, 0),
        new D38(-74, 0x535fecd2d2d2d2d3, 0x3fb9c2707cde945b),
        new D38(-74, unchecked((long)0x8fc741c1e1e1e1e2UL), 0x410da1282a233772),
        new D38(-74, 0x56445aa787878788, 0x27082d7e7faebade),
        new D38(-74, unchecked((long)0xfa3cfbce1e1e1e1eUL), 0x0df0a2889b50b073),
        new D38(-76, 0x63c54cba7f6bba7f, 0x1c9846d693edb8b9),
        new D38(-78, 0x0f77f6c7d1aa47d2, 0x1ea327539e7eb3a2),
        new D38(-80, unchecked((long)0xefc22a5ad3aa7dbcUL), 0x0ded11e030c53a60),
        new D38(-84, unchecked((long)0xedf42f0f95d9e10aUL), 0x0f79304e6f1407f9),
    };

    // ln(k) for the leading digit k in [1,9]; indices 0 and 1 are zero.
    public static readonly D38[] D38_LN_TABLE = new D38[]
    {
        new D38(0, 0, 0),
        new D38(0, 0, 0),
        new D38(-76, 0x43d4c3f714899de8, 0x34258773b151f6b7),
        new D38(-74, unchecked((long)0xf965bf005dca9056UL), 0x0843d9ad862bb4d5),
        new D38(-74, 0x40c427316a81ec62, 0x0a6de7e3f04397be),
        new D38(-74, unchecked((long)0xe09719706a6972abUL), 0x0c1baa27c28d0d79),
        new D38(-74, 0x19c7d299130b8687, 0x0d7acd9f7e4d80b5),
        new D38(-74, unchecked((long)0x8a84e0f01e179830UL), 0x0ea3afc6aa7f4643),
        new D38(-74, 0x61263aca1fc2e292, 0x0fa4dbd5e865639d),
        new D38(-74, unchecked((long)0xf2cb7e00bb9520adUL), 0x1087b35b0c5769ab),
    };

    // log10(k) for the leading digit k in [1,9]; indices 0 and 1 are zero.
    public static readonly D38[] D38_LOG10_TABLE = new D38[]
    {
        new D38(0, 0, 0),
        new D38(0, 0, 0),
        new D38(-76, 0x68f5642dab7d5095, 0x16a5a077ce18b916),
        new D38(-76, unchecked((long)0xbd07496ab84229a8UL), 0x23e50567d65bf3bf),
        new D38(-76, unchecked((long)0xd1eac85b56faa12aUL), 0x2d4b40ef9c31722c),
        new D38(-76, unchecked((long)0xa094be125482af6bUL), 0x3495ac308c6e0b63),
        new D38(-76, 0x25fcad9863bf7a3d, 0x3a8aa5dfa474acd6),
        new D38(-76, 0x1c18c8d8090ee114, 0x3f93ff07c0fb9b16),
        new D38(-76, 0x3ae02c890277f1be, 0x43f0e1676a4a2b43),
        new D38(-76, 0x7a0e92d570845350, 0x47ca0acfacb7e77f),
    };
}

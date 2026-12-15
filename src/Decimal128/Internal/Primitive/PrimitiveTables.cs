// Shared read-only power-of-ten tables (PrimitiveLayer.md Section 4.5, D16):
// 10^0..10^38 as 128-bit entries, 10^39..10^77 as 256-bit entries, the 320-bit powers
// 10^78..10^96 the U320 helpers read, and 5^0..5^13. Core reads only the dword surface
// (pow10_128_dw0/_dw1, pow10_256_dw0..3, pow10_320_dw0..4, pow5_64); Primitive composes
// whole values from those accessors. Every index is masked (POW10_BCE and its
// siblings), so each read is provably in bounds. The values are the same in every
// port; the storage layout is platform-local.
//
// In C#: POW10 is a UInt128[128] (10^0..10^38 at index p, 10^39..10^77 as
// (lo128, hi128) pairs from POW10_QUAD_BASE), masked by & 0x7F (POW10_BCE); the
// 320-bit powers and 5^0..5^13 are long[] stores.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U128Arith;

namespace Decimal128.Internal;

internal static class PrimitiveTables
{
    // --- Masks from primitive_tables.go ---
    public const long mask16L = 0xFFFFL;
    public const long mask32L = 0xFFFF_FFFFL;
    public const long mask48L = 0xFFFF_FFFF_FFFFL;
    public const long mask54L = 0x003F_FFFF_FFFF_FFFFL;

    public const int POW10_BCE = 0x7F;
    public const int POW10_QUAD_BASE = 39;
    public const int POW5_BCE = 0xF;

    // --- Pow10 tables from primitive_pow10_tables.go ---
    private static readonly UInt128[] POW10 = new UInt128[128]
    {
        new UInt128(0, 1), // index 0
        new UInt128(0, 10), // index 1
        new UInt128(0, 100), // index 2
        new UInt128(0, 1000), // index 3
        new UInt128(0, 10000), // index 4
        new UInt128(0, 100000), // index 5
        new UInt128(0, 1000000), // index 6
        new UInt128(0, 10000000), // index 7
        new UInt128(0, 100000000), // index 8
        new UInt128(0, 1000000000), // index 9
        new UInt128(0, 10000000000), // index 10
        new UInt128(0, 100000000000), // index 11
        new UInt128(0, 1000000000000), // index 12
        new UInt128(0, 10000000000000), // index 13
        new UInt128(0, 100000000000000), // index 14
        new UInt128(0, 1000000000000000), // index 15
        new UInt128(0, 10000000000000000), // index 16
        new UInt128(0, 100000000000000000), // index 17
        new UInt128(0, 1000000000000000000), // index 18
        new UInt128(0, unchecked((ulong)-8446744073709551616L)), // index 19
        new UInt128(5, 7766279631452241920L), // index 20
        new UInt128(54, 3875820019684212736L), // index 21
        new UInt128(542, 1864712049423024128L), // index 22
        new UInt128(5421, 200376420520689664L), // index 23
        new UInt128(54210, 2003764205206896640L), // index 24
        new UInt128(542101, 1590897978359414784L), // index 25
        new UInt128(5421010, unchecked((ulong)-2537764290115403776L)), // index 26
        new UInt128(54210108, unchecked((ulong)-6930898827444486144L)), // index 27
        new UInt128(542101086, 4477988020393345024L), // index 28
        new UInt128(5421010862, 7886392056514347008L), // index 29
        new UInt128(54210108624, 5076944270305263616L), // index 30
        new UInt128(542101086242, unchecked((ulong)-4570789518076018688L)), // index 31
        new UInt128(5421010862427, unchecked((ulong)-8814407033341083648L)), // index 32
        new UInt128(54210108624275, 4089650035136921600L), // index 33
        new UInt128(542101086242752, 4003012203950112768L), // index 34
        new UInt128(5421010862427522, 3136633892082024448L), // index 35
        new UInt128(54210108624275221, unchecked((ulong)-5527149226598858752L)), // index 36
        new UInt128(542101086242752217, 68739955140067328L), // index 37
        new UInt128(5421010862427522170, 687399551400673280L), // index 38
        new UInt128(unchecked((ulong)-1130123596853433148L), 6873995514006732800L), // index 39
        new UInt128(0, 2), // index 40
        new UInt128(7145508105175220139L, unchecked((ulong)-5047021154770878464L)), // index 41
        new UInt128(0, 29), // index 42
        new UInt128(unchecked((ulong)-2331895243086005067L), 4870020673419870208L), // index 43
        new UInt128(0, 293), // index 44
        new UInt128(unchecked((ulong)-4872208357150499052L), unchecked((ulong)-6640025486929952768L)), // index 45
        new UInt128(0, 2938), // index 46
        new UInt128(6618148649623664334L, 7386721425538678784L), // index 47
        new UInt128(0, 29387), // index 48
        new UInt128(unchecked((ulong)-7605489798601563120L), 80237960548581376L), // index 49
        new UInt128(0, 293873), // index 50
        new UInt128(unchecked((ulong)-2267921691177424736L), 802379605485813760L), // index 51
        new UInt128(0, 2938735), // index 52
        new UInt128(unchecked((ulong)-4232472838064695744L), 8023796054858137600L), // index 53
        new UInt128(0, 29387358), // index 54
        new UInt128(unchecked((ulong)-5431240233227854204L), 6450984253743169536L), // index 55
        new UInt128(0, 293873587), // index 56
        new UInt128(1027829888850112811L, 9169610316303040512L), // index 57
        new UInt128(0, 2938735877), // index 58
        new UInt128(unchecked((ulong)-8168445185208423502L), unchecked((ulong)-537617205517352960L)), // index 59
        new UInt128(0, 29387358770), // index 60
        new UInt128(unchecked((ulong)-7897475557246028547L), unchecked((ulong)-5376172055173529600L)), // index 61
        new UInt128(0, 293873587705), // index 62
        new UInt128(unchecked((ulong)-5187779277622078999L), 1578511669393358848L), // index 63
        new UInt128(0, 2938735877055), // index 64
        new UInt128(3462439444907864858L, unchecked((ulong)-2661627379775963136L)), // index 65
        new UInt128(0, 29387358770557), // index 66
        new UInt128(unchecked((ulong)-2269093698340454644L), unchecked((ulong)-8169529724050079744L)), // index 67
        new UInt128(0, 293873587705571), // index 68
        new UInt128(unchecked((ulong)-4244192909694994819L), unchecked((ulong)-7908320945662590976L)), // index 69
        new UInt128(0, 2938735877055718), // index 70
        new UInt128(unchecked((ulong)-5548440949530844953L), unchecked((ulong)-5296233161787703296L)), // index 71
        new UInt128(0, 29387358770557187), // index 72
        new UInt128(unchecked((ulong)-144177274179794675L), 2377900603251621888L), // index 73
        new UInt128(0, 293873587705571876), // index 74
        new UInt128(unchecked((ulong)-1441772741797946749L), 5332261958806667264L), // index 75
        new UInt128(0, 2938735877055718769), // index 76
        new UInt128(4029016655730084128L, unchecked((ulong)-2017612633061982208L)), // index 77
        new UInt128(1, unchecked((ulong)-7506129376861915533L)), // index 78
        new UInt128(3396678409881738056L, unchecked((ulong)-1729382256910270464L)), // index 79
        new UInt128(15, unchecked((ulong)-1274317473780948864L)), // index 80
        new UInt128(unchecked((ulong)-2926704048601722663L), 1152921504606846976L), // index 81
        new UInt128(159, 5703569335900062977L), // index 82
        new UInt128(7626447661401876602L, unchecked((ulong)-6917529027641081856L)), // index 83
        new UInt128(1593, 1695461137871974930L), // index 84
        new UInt128(2477500319180559562L, 4611686018427387904L), // index 85
        new UInt128(15930, unchecked((ulong)-1492132694989802312L)), // index 86
        new UInt128(6328259118096044006L, unchecked((ulong)-9223372036854775808L)), // index 87
        new UInt128(159309, 3525417123811528497L), // index 88
        new UInt128(7942358959831785217L, 0), // index 89
        new UInt128(1593091, unchecked((ulong)-1639316909303818259L)), // index 90
        new UInt128(5636613303479645706L, 0), // index 91
        new UInt128(15930919, 2053574980671369030L), // index 92
        new UInt128(1025900813667802212L, 0), // index 93
        new UInt128(159309191, 2089005733004138687L), // index 94
        new UInt128(unchecked((ulong)-8187735937031529496L), 0), // index 95
        new UInt128(1593091911, 2443313256331835254L), // index 96
        new UInt128(unchecked((ulong)-8090383075477088496L), 0), // index 97
        new UInt128(15930919111, 5986388489608800929L), // index 98
        new UInt128(unchecked((ulong)-7116854459932678496L), 0), // index 99
        new UInt128(159309191113, 4523652674959354447L), // index 100
        new UInt128(2618431695511421504L, 0), // index 101
        new UInt128(1593091911132, 8343038602174441244L), // index 102
        new UInt128(7737572881404663424L, 0), // index 103
        new UInt128(15930919111324, unchecked((ulong)-8803334346803345639L)), // index 104
        new UInt128(3588752519208427776L, 0), // index 105
        new UInt128(159309191113245, 4200376900514301694L), // index 106
        new UInt128(unchecked((ulong)-1005962955334825472L), 0), // index 107
        new UInt128(1593091911132452, 5110280857723913709L), // index 108
        new UInt128(8387114520361296896L, 0), // index 109
        new UInt128(15930919111324522, unchecked((ulong)-4237423643889517749L)), // index 110
        new UInt128(unchecked((ulong)-8362575164934789120L), 0), // index 111
        new UInt128(159309191113245227, unchecked((ulong)-5480748291476074254L)), // index 112
        new UInt128(8607968719199866880L, 0), // index 113
        new UInt128(1593091911132452277, 532749306367912313L), // index 114
        new UInt128(unchecked((ulong)-6154033176549089280L), 0), // index 115
        new UInt128(unchecked((ulong)-2515824962385028846L), 5327493063679123134L), // index 116
        new UInt128(0, 0), // index 117
        new UInt128(0, 0), // index 118
        new UInt128(0, 0), // index 119
        new UInt128(0, 0), // index 120
        new UInt128(0, 0), // index 121
        new UInt128(0, 0), // index 122
        new UInt128(0, 0), // index 123
        new UInt128(0, 0), // index 124
        new UInt128(0, 0), // index 125
        new UInt128(0, 0), // index 126
        new UInt128(0, 0)  // index 127
    };

    private static readonly long[] POW5_64 = new long[16]
    {
        1, 5, 25, 125, 625, 3125, 15625, 78125, 390625, 1953125, 9765625, 48828125,
        244140625, 1220703125, 0, 0
    };

    // --- read surface ---

    // Region A -- 10^p (p <= 38), read as its (lo, hi) long dwords for the
    // core-facing surface. The index is masked with POW10_BCE so the read is
    // provably in-bounds (BCE); for in-contract p the mask is a no-op.
    public static long pow10_128_dw0(int p)
    {
        verify("", p <= 38);
        return (long)(ulong)POW10[p & POW10_BCE];
    }

    public static long pow10_128_dw1(int p)
    {
        verify("", p <= 38);
        return (long)(ulong)(POW10[p & POW10_BCE] >> 64);
    }

    // Region B -- 10^(39+i) as its four dwords dw0..dw3, ascending. `i` is the
    // 0-based index into the region (i = p - 39), so core call sites need no edits.
    public static long pow10_256_dw0(int i)
    {
        // Storage: a (lo128, hi128) UInt128 pair at POW10_QUAD_BASE + (i << 1); dw0/dw1
        // are the lo128 halves, dw2/dw3 the hi128 halves.
        return (long)(ulong)POW10[(POW10_QUAD_BASE + (i << 1)) & POW10_BCE];
    }

    public static long pow10_256_dw1(int i)
    {
        return (long)(ulong)(POW10[(POW10_QUAD_BASE + (i << 1)) & POW10_BCE] >> 64);
    }

    public static long pow10_256_dw2(int i)
    {
        return (long)(ulong)POW10[(POW10_QUAD_BASE + (i << 1) + 1) & POW10_BCE];
    }

    public static long pow10_256_dw3(int i)
    {
        return (long)(ulong)(POW10[(POW10_QUAD_BASE + (i << 1) + 1) & POW10_BCE] >> 64);
    }

    // Region C (D48CsharpWorkOrder.md CS-4; Swift D128_POW10_320_DW, Java POW10_320):
    // 10^78..10^96 as five ascending dwords per entry, at [5i .. 5i+4] for i = p - 78,
    // read only at their own width (U320Pow10, U320Mul). A separate store from POW10,
    // whose UInt128 entries can't hold a five-dword value; padded to 32 entries so
    // `i & POW10_320_BCE` keeps every read in bounds. Computed from exact integers;
    // equal to the other ports' region C.
    public const int POW10_320_BCE = 0x1F;

    private static readonly long[] POW10_320 = new long[160]
    {
        unchecked((long)0x0000000000000000UL), unchecked((long)0xA9F4D2505E3A4000UL), unchecked((long)0xE3569326C7843372UL), unchecked((long)0xA2DBF142DFCC7AB6UL), unchecked((long)0x0000000000000008UL), // 10^78
        unchecked((long)0x0000000000000000UL), unchecked((long)0xA3903723AE468000UL), unchecked((long)0xE161BF83CB2A027AUL), unchecked((long)0x5C976C9CBDFCCB24UL), unchecked((long)0x0000000000000056UL), // 10^79
        unchecked((long)0x0000000000000000UL), unchecked((long)0x63A22764CEC10000UL), unchecked((long)0xCDD17B25EFA418CAUL), unchecked((long)0x9DEA3E1F6BDFEF70UL), unchecked((long)0x000000000000035FUL), // 10^80
        unchecked((long)0x0000000000000000UL), unchecked((long)0xE45589F0138A0000UL), unchecked((long)0x0A2ECF7B5C68F7E7UL), unchecked((long)0x2B266D3A36BF5A68UL), unchecked((long)0x00000000000021BCUL), // 10^81
        unchecked((long)0x0000000000000000UL), unchecked((long)0xEB576360C3640000UL), unchecked((long)0x65D41AD19C19AF0EUL), unchecked((long)0xAF80444623798810UL), unchecked((long)0x0000000000015159UL), // 10^82
        unchecked((long)0x0000000000000000UL), unchecked((long)0x3169E1C7A1E80000UL), unchecked((long)0xFA490C301900D695UL), unchecked((long)0xDB02AABD62BF50A3UL), unchecked((long)0x00000000000D2D80UL), // 10^83
        unchecked((long)0x0000000000000000UL), unchecked((long)0xEE22D1CC53100000UL), unchecked((long)0xC6DA79E0FA0861D3UL), unchecked((long)0x8E1AAB65DB792667UL), unchecked((long)0x000000000083C708UL), // 10^84
        unchecked((long)0x0000000000000000UL), unchecked((long)0x4D5C31FB3EA00000UL), unchecked((long)0xC488C2C9C453D247UL), unchecked((long)0x8D0AB1FA92BB800DUL), unchecked((long)0x000000000525C655UL), // 10^85
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0599F3D072400000UL), unchecked((long)0xAD579BE1AB4636C9UL), unchecked((long)0x826AF3C9BB530089UL), unchecked((long)0x000000003379BF57UL), // 10^86
        unchecked((long)0x0000000000000000UL), unchecked((long)0x3803862476800000UL), unchecked((long)0xC56C16D0B0BE23DAUL), unchecked((long)0x182D85E1513E0560UL), unchecked((long)0x0000000202C1796BUL), // 10^87
        unchecked((long)0x0000000000000000UL), unchecked((long)0x30233D6CA1000000UL), unchecked((long)0xB638E426E76D6686UL), unchecked((long)0xF1C73ACD2C6C35C7UL), unchecked((long)0x000000141B8EBE2EUL), // 10^88
        unchecked((long)0x0000000000000000UL), unchecked((long)0xE160663E4A000000UL), unchecked((long)0x1E38E9850A46013DUL), unchecked((long)0x71C84C03BC3A19CDUL), unchecked((long)0x000000C913936DD5UL), // 10^89
        unchecked((long)0x0000000000000000UL), unchecked((long)0xCDC3FE6EE4000000UL), unchecked((long)0x2E391F3266BC0C6AUL), unchecked((long)0x71D2F8255A450203UL), unchecked((long)0x000007DAC3C24A56UL), // 10^90
        unchecked((long)0x0000000000000000UL), unchecked((long)0x09A7F054E8000000UL), unchecked((long)0xCE3B37F803587C2CUL), unchecked((long)0x723DB17586B2141FUL), unchecked((long)0x00004E8BA596E760UL), // 10^91
        unchecked((long)0x0000000000000000UL), unchecked((long)0x608F635110000000UL), unchecked((long)0x0E502FB02174D9B8UL), unchecked((long)0x7668EE9742F4C93EUL), unchecked((long)0x0003117477E509C4UL), // 10^92
        unchecked((long)0x0000000000000000UL), unchecked((long)0xC599E12AA0000000UL), unchecked((long)0x8F21DCE14E908133UL), unchecked((long)0xA01951E89D8FDC6CUL), unchecked((long)0x001EAE8CAEF261ACUL), // 10^93
        unchecked((long)0x0000000000000000UL), unchecked((long)0xB802CBAA40000000UL), unchecked((long)0x9752A0CD11A50C05UL), unchecked((long)0x40FD3316279E9C3DUL), unchecked((long)0x0132D17ED577D0BEUL), // 10^94
        unchecked((long)0x0000000000000000UL), unchecked((long)0x301BF4A680000000UL), unchecked((long)0xE93A4802B0727839UL), unchecked((long)0x89E3FEDD8C321A67UL), unchecked((long)0x0BFC2EF456AE276EUL), // 10^95
        unchecked((long)0x0000000000000000UL), unchecked((long)0xE1178E8100000000UL), unchecked((long)0x1C46D01AE478B23BUL), unchecked((long)0x62E7F4A779F5080FUL), unchecked((long)0x77D9D58B62CD8A51UL), // 10^96
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
        unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), unchecked((long)0x0000000000000000UL), // padding
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long pow10_320_dw0(int i)
    {
        return POW10_320[(i & POW10_320_BCE) * 5];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long pow10_320_dw1(int i)
    {
        return POW10_320[(i & POW10_320_BCE) * 5 + 1];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long pow10_320_dw2(int i)
    {
        return POW10_320[(i & POW10_320_BCE) * 5 + 2];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long pow10_320_dw3(int i)
    {
        return POW10_320[(i & POW10_320_BCE) * 5 + 3];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long pow10_320_dw4(int i)
    {
        return POW10_320[(i & POW10_320_BCE) * 5 + 4];
    }

    // POW5_64 region -- 5^p (p <= 13) as a single long limb (5^13 < 2^31, so the
    // sign bit is always clear).
    public static long pow5_64(int p)
    {
        verify("", p <= 13);
        return POW5_64[p & POW5_BCE];
    }

    // Whole-value read of table ENTRY e as a U128. Region-A entries are 10^e;
    // Region-B entries are the lo128/hi128 halves of 10^(39 + (e - 39)/2).
    public static U128 pow10U128(int p)
    {
        return new U128(POW10[p & POW10_BCE]);
    }

    // The FNZ/canonical coefficient bound predicates over 10^34, the seam form of
    // Core's `coeff < 10^34` / `coeff >= 10^34`. Naming follows isZero_bool_128. Non-verify Core reads the dword
    // surface, so the body does too. No fixed _38 pair was added: the general
    // cmp_int_128x128_pow10 (below) serves the 10^38 and variable-power compares (D40).
    public static bool isLt_pow10_34_bool_128(long dw0, long dw1)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(34), pow10_128_dw1(34)) < 0;
    }

    public static bool isGe_pow10_34_bool_128(long dw0, long dw1)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(34), pow10_128_dw1(34)) >= 0;
    }

    // Core's `cmp(coeff, 10^p)` against the POW10 table, with both dword lookups
    // folded into the Primitive layer so Core carries no table reads. Returns the
    // cmp_int_128x128 sign code (<0 / 0 / >0); Core applies the relational test.
    public static int cmp_int_128x128_pow10(long dw0, long dw1, int p)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(p), pow10_128_dw1(p));
    }

    // The ties-to-even kernels' reciprocals of 10^j (FinalizeTte): RECIP10_128_M[(j<<1)+0..1] is m = floor(2^(128+s) / 10^j), lo/hi dwords, for j in
    // [1, 76]; RECIP10_128_S[j] is its s. Index 0 and the padding are unused; every index
    // is masked, so each read is provably in bounds.
    private static readonly ulong[] RECIP10_128_M = new ulong[256]
    {
        0x0000000000000000UL, 0x0000000000000000UL, 0x9999999999999999UL, 0x1999999999999999UL,
        0x28F5C28F5C28F5C2UL, 0x028F5C28F5C28F5CUL, 0xED916872B020C49BUL, 0x020C49BA5E353F7CUL,
        0xAF4F0D844D013A92UL, 0x0346DC5D63886594UL, 0x8C3F3E0370CDC875UL, 0x029F16B11C6D1E10UL,
        0xD698FE69270B06C4UL, 0x0218DEF416BDB1A6UL, 0xF0F4CA41D811A46DUL, 0x035AFE535795E90AUL,
        0xF3F70834ACDAE9F0UL, 0x02AF31DC4611873BUL, 0x5CC5A02A23E254C0UL, 0x0225C17D04DAD296UL,
        0xFAD5CD10396A2134UL, 0x036F9BFB3AF7B756UL, 0xFBDE3DA69454E75DUL, 0x02BFAFFC2F2C92ABUL,
        0x2FE4FE1EDD10B917UL, 0x0232F33025BD4223UL, 0x4CA19697C81AC1BEUL, 0x0384B84D092ED038UL,
        0x3D4E1213067BCE32UL, 0x02D09370D4257360UL, 0x643E74DC052FD828UL, 0x024075F3DCEAC2B3UL,
        0x6D30BAF9A1E626A6UL, 0x039A5652FB113785UL, 0x2426FBFAE7EB521FUL, 0x02E1DEA8C8DA92D1UL,
        0x1CEBFCC8B9890E7FUL, 0x024E4BBA3A487574UL, 0x94ACC7A78F41B0CBUL, 0x03B07929F6DA5586UL,
        0xAA23D2EC729AF3D6UL, 0x02F394219248446BUL, 0xBB4FDBF05BAF2978UL, 0x025C768141D369EFUL,
        0xC54C931A2C4B758CUL, 0x03C7240202EBDCB2UL, 0x9DD6DC14F03C5E0AUL, 0x0305B66802564A28UL,
        0x4B1249AA59C9E4D5UL, 0x026AF8533511D4EDUL, 0x44EA0F76F60FD488UL, 0x03DE5A1EBB4FBB15UL,
        0x6A54D92BF80CAA06UL, 0x0318481895D96277UL, 0x21DD7A89933D54D1UL, 0x0279D346DE4781F9UL,
        0x362F2A75B862214FUL, 0x03F61ED7CA0C0328UL, 0xF825BB91604E810CUL, 0x032B4BDFD4D668ECUL,
        0xC684960DE6A5340AUL, 0x0289097FDD7853F0UL, 0xD203AB3E521DC33BUL, 0x02073ACCB12D0FF3UL,
        0xE99F7863B696052BUL, 0x033EC47AB514E652UL, 0x87B2C6B62BAB3756UL, 0x02989D2EF743EB75UL,
        0xD2F56BC4EFBC2C44UL, 0x0213B0F25F69892AUL, 0x1E55793B192D13A1UL, 0x0352B4B6FF0F41DEUL,
        0x4B77942F475742E7UL, 0x02A8909265A5CE4BUL, 0xD5F9435905DF68B9UL, 0x022073A8515171D5UL,
        0x565B9EF4D6324128UL, 0x03671F73B54F1C89UL, 0xDEAFB25D78283420UL, 0x02B8E5F62AA5B06DUL,
        0x188C8EB12CECF680UL, 0x022D84C4EEEAF38BUL, 0x8DADB11B7B14BD9AUL, 0x037C07A17E44B8DEUL,
        0x7157C0E2C8DD647BUL, 0x02C99FB46503C718UL, 0x8DDFCD823A4AB6C9UL, 0x023AE629EA696C13UL,
        0x1632E269F6DDF141UL, 0x0391704310A8ACECUL, 0x44F581EE5F17F434UL, 0x02DAC035A6ED5723UL,
        0x372ACE584C1329C3UL, 0x024899C4858AAC1CUL, 0xBEAAE3C079B842D2UL, 0x03A75C6DA27779C6UL,
        0x6555830061603575UL, 0x02EC49F14EC5FB05UL, 0xB7779C004DE6912AUL, 0x0256A18DD89E626AUL,
        0xF258F99A163DB511UL, 0x03BDCF495A9703DDUL, 0x5B7A614811CAF740UL, 0x02FE3F6DE212697EUL,
        0xAF951AA00E3BF900UL, 0x0264FF8B1B41EDFEUL, 0x7F54F7667D2CC19AUL, 0x03D4CC11C5364997UL,
        0x32AA5F8530F09AE2UL, 0x0310A3416A91D479UL, 0xF55519375A5A1581UL, 0x0273B5CDEEDB1060UL,
        0xBBBB5B8BC3C3559CUL, 0x03EC56164AF81A34UL, 0x2FC9160969691149UL, 0x03237811D593482AUL,
        0x596DAB3ABABA743BUL, 0x0282C674AADC39BBUL, 0x478AEF622EFB902FUL, 0x0202385D557CFAFCUL,
        0xD8DE4BD04B2C19E5UL, 0x0336C0955594C4C6UL, 0xAD7EA30D08F014B7UL, 0x029233AAAADD6A38UL,
        0x24654F3DA0C01092UL, 0x020E8FBBBBE454FAUL, 0x3A3BB1FC346680EAUL, 0x034A7F92C63A2190UL,
        0x94FC8E635D1ECD88UL, 0x02A1FFA89E94E7A6UL, 0xAA63A51C4A7F0AD3UL, 0x021B32ED4BAA52EBUL,
        0xDD6C3B607731AAECUL, 0x035EB7E212AA1E45UL, 0x1789C919F8F488BCUL, 0x02B22CB4DBBB4B6BUL,
        0xAC6E3A7B2D906D63UL, 0x022823C3E2FC3C55UL, 0x13E390C515B3E239UL, 0x03736C6C9E606089UL,
        0xDCB60D6A77C31B61UL, 0x02C2BD23B1E6B3A0UL, 0x7D5E7121F968E2B4UL, 0x0235641C8E52294DUL,
        0xC8971B698F0E3786UL, 0x0388A02DB0837548UL, 0xA078E2BAD8D82C6BUL, 0x02D3B357C0692AA0UL,
        0xE6C71BC8AD79BD23UL, 0x0242F5DFCD20EEE6UL, 0x0AD82C7448C2C838UL, 0x039E5632E1CE4B0BUL,
        0x3BE023903A356CF9UL, 0x02E511C24E3EA26FUL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
    };

    private static readonly byte[] RECIP10_128_S = new byte[128]
    {
        0, 0, 0, 3, 7, 10, 13, 17, 20, 23, 27, 30, 33, 37, 40, 43,
        47, 50, 53, 57, 60, 63, 67, 70, 73, 77, 80, 83, 87, 90, 93, 96,
        100, 103, 106, 110, 113, 116, 120, 123, 126, 130, 133, 136, 140, 143, 146, 150,
        153, 156, 160, 163, 166, 170, 173, 176, 180, 183, 186, 189, 193, 196, 199, 203,
        206, 209, 213, 216, 219, 223, 226, 229, 233, 236, 239, 243, 246, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    };

    /// <summary>The reciprocal m = floor(2^(128+s) / 10^j) as dwords: index (j&lt;&lt;1) is the low dword,
    /// (j&lt;&lt;1)|1 the high, for j in [1, 76].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong recip10_128_m(int i)
    {
        return RECIP10_128_M[i & 255];
    }

    /// <summary>The shift s of recip10_128_m's entry j.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int recip10_128_s(int j)
    {
        return RECIP10_128_S[j & 127];
    }

    // INV5POW_128[(s<<1)+0..1] is the inverse of 5^s modulo 2^128, lo/hi dwords, for s in
    // [0, 34]; the rest is padding for the index mask.
    private static readonly ulong[] INV5POW_128 = new ulong[128]
    {
        0x0000000000000001UL, 0x0000000000000000UL, 0xCCCCCCCCCCCCCCCDUL, 0xCCCCCCCCCCCCCCCCUL,
        0x8F5C28F5C28F5C29UL, 0x28F5C28F5C28F5C2UL, 0x1CAC083126E978D5UL, 0x6E978D4FDF3B645AUL,
        0xD288CE703AFB7E91UL, 0x495182A9930BE0DEUL, 0x5D4E8FB00BCBE61DUL, 0xDB76B3BB83CF2CF9UL,
        0x790FB65668C26139UL, 0xC57E23F24D8FD5CBUL, 0xE5032477AE8D46A5UL, 0xC1193A63A91CC45BUL,
        0xC767074B22E90E21UL, 0xF36B7213EE9F5A78UL, 0x8E47CE423A2E9C6DUL, 0x97157D372FB9787EUL,
        0x4FA7F60D3ED61F49UL, 0x516AB2A4A3251819UL, 0x0FEE64690C913975UL, 0x76AEF08753D43805UL,
        0x3662E0E1CF503EB1UL, 0xB156301B10C40B34UL, 0xA47A2CF9F6433FBDUL, 0x2377A3389CF4023DUL,
        0x54186F653140A659UL, 0x0717ED71B8FD9A0CUL, 0x7738164770402145UL, 0xCE37FC49F1CC5202UL,
        0xE4A4D1417CD9A041UL, 0xF60B3275305C1066UL, 0xC75429D9E5C5200DUL, 0x6468A3B109AC0347UL,
        0xC1773B91FAC10669UL, 0xE0E1BA569B88CD74UL, 0x26B172506559CE15UL, 0x93605877B8B4F5E4UL,
        0xD489E3A9ADDEC2D1UL, 0x83E011B18B576460UL, 0x90E860BB892C8D5DUL, 0x4D9336BD1BDE4746UL,
        0x502E79BF1B6F4F79UL, 0xDC50A48C38C60E41UL, 0xDCD618596BE30FE5UL, 0x9276874F3E8E02D9UL,
        0x2C2AD1AB7BFA3661UL, 0xEA17B4A972E933C5UL, 0x08D55D224BFED7ADUL, 0xFB9E575516FB70C1UL,
        0x01C445D3A8CC9189UL, 0x658611776AFF168DUL, 0xCD27412A54F5B6B5UL, 0xE11AD04B156637B5UL,
        0x8F6E403BAA978AF1UL, 0xF9D229A89DE13E57UL, 0xE97C733F221E4EFDUL, 0x31F6D521B92D0C77UL,
        0x2EB27D7306D2DC99UL, 0xA397C439F1D5CF4BUL, 0x6FBD4C4A34909285UL, 0xED84C0D863912975UL,
        0x16590F420A835081UL, 0x62B42691AD836EB1UL, 0x9E11CFDA021A434DUL, 0x46F0D483891A4956UL,
        0xB936C32B9A0540A9UL, 0xA7C9C41A4E9EDB77UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
        0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
    };

    // RECIP_V0[i] = floor((2^19 - 3*2^8) / (256 + i)): the 11-bit first approximation of
    // Moller & Granlund Alg. 2, indexed by the top nine bits of a normalized divisor less
    // 256.
    private static readonly ushort[] RECIP_V0 = new ushort[256]
    {
        2045, 2037, 2029, 2021, 2013, 2005, 1998, 1990, 1983, 1975, 1968, 1960, 1953, 1946, 1938, 1931,
        1924, 1917, 1910, 1903, 1896, 1889, 1883, 1876, 1869, 1863, 1856, 1849, 1843, 1836, 1830, 1824,
        1817, 1811, 1805, 1799, 1792, 1786, 1780, 1774, 1768, 1762, 1756, 1750, 1745, 1739, 1733, 1727,
        1722, 1716, 1710, 1705, 1699, 1694, 1688, 1683, 1677, 1672, 1667, 1661, 1656, 1651, 1646, 1641,
        1636, 1630, 1625, 1620, 1615, 1610, 1605, 1600, 1596, 1591, 1586, 1581, 1576, 1572, 1567, 1562,
        1558, 1553, 1548, 1544, 1539, 1535, 1530, 1526, 1521, 1517, 1513, 1508, 1504, 1500, 1495, 1491,
        1487, 1483, 1478, 1474, 1470, 1466, 1462, 1458, 1454, 1450, 1446, 1442, 1438, 1434, 1430, 1426,
        1422, 1418, 1414, 1411, 1407, 1403, 1399, 1396, 1392, 1388, 1384, 1381, 1377, 1374, 1370, 1366,
        1363, 1359, 1356, 1352, 1349, 1345, 1342, 1338, 1335, 1332, 1328, 1325, 1322, 1318, 1315, 1312,
        1308, 1305, 1302, 1299, 1295, 1292, 1289, 1286, 1283, 1280, 1276, 1273, 1270, 1267, 1264, 1261,
        1258, 1255, 1252, 1249, 1246, 1243, 1240, 1237, 1234, 1231, 1228, 1226, 1223, 1220, 1217, 1214,
        1211, 1209, 1206, 1203, 1200, 1197, 1195, 1192, 1189, 1187, 1184, 1181, 1179, 1176, 1173, 1171,
        1168, 1165, 1163, 1160, 1158, 1155, 1153, 1150, 1148, 1145, 1143, 1140, 1138, 1135, 1133, 1130,
        1128, 1125, 1123, 1121, 1118, 1116, 1113, 1111, 1109, 1106, 1104, 1102, 1099, 1097, 1095, 1092,
        1090, 1088, 1086, 1083, 1081, 1079, 1077, 1074, 1072, 1070, 1068, 1066, 1064, 1061, 1059, 1057,
        1055, 1053, 1051, 1049, 1047, 1044, 1042, 1040, 1038, 1036, 1034, 1032, 1030, 1028, 1026, 1024,
    };

    /// <summary>The inverse of 5^s modulo 2^128 as dwords: index (s<<1) low, (s<<1)|1 high, s in [0, 34].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong inv5pow_128(int i)
    {
        return INV5POW_128[i & 127];
    }

    /// <summary>The Moller &amp; Granlund Alg. 2 seed floor((2^19 - 3*2^8) / (256 + i)), i in [0, 255].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong recip_v0(int i)
    {
        return RECIP_V0[i & 255];
    }
}

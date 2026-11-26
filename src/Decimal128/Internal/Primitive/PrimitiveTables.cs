// Shared read-only power-of-ten tables (PrimitiveLayer.md Section 4.5, D16):
// 10^0..10^38 as 128-bit entries, 10^39..10^77 as 256-bit entries, the 320-bit powers
// the D48 domain reads, and 5^0..5^13. Core reads only the dword surface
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
}

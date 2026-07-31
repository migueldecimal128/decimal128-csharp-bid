// Shared read-only power-of-ten tables (PrimitiveLayer.md §4.5, D16): 10^0..10^77
// and 5^0..5^13, plus low-bit masks.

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

    public static long pow10_256_dw0(int i)
    {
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

    public static long pow5_64(int p)
    {
        verify("", p <= 13);
        return POW5_64[p & POW5_BCE];
    }

    // pow10U128 is the whole 10^p value as a U128 (p <= 38).
    public static U128 pow10U128(int p)
    {
        return new U128(POW10[p & POW10_BCE]);
    }

    public static readonly U128 POW10_34 = pow10U128(34);
    public static readonly U128 POW10_38 = pow10U128(38);

    public static bool isLt_pow10_34_bool_128(long dw0, long dw1)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(34), pow10_128_dw1(34)) < 0;
    }

    public static bool isGe_pow10_34_bool_128(long dw0, long dw1)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(34), pow10_128_dw1(34)) >= 0;
    }

    public static int cmp_int_128x128_pow10(long dw0, long dw1, int p)
    {
        return cmp_int_128x128(dw0, dw1, pow10_128_dw0(p), pow10_128_dw1(p));
    }
}

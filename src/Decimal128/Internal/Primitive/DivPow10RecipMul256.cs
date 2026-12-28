// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// 256-bit-dividend recipmul divPow10 kernel (PrimitiveLayer.md D47), pow10 1..77,
// returning the 128-bit quotient and a classified residue: divPow10_q128res_128_recipmul
// (D45) one tier up. Strip k-1 low bits (the 2^(k-1) factor of 10^k), multiply the U256
// dividend by the 5^k reciprocal M (<= 256 bits) into a 512-bit product, shift right by
// S = s256 + 256, classify the residue. M = ceil(2^S / 5^k); stripping one bit short of
// 2^k keeps the half-ulp bit as the product LSB. Backs the Core div_256_pow10_q128res
// dispatch for coefficients wider than 128 bits; the tables are in
// DivPow10RecipMul256Tables.

using System;
using System.Runtime.CompilerServices;
using static Decimal128.Internal.Verify;
using static Decimal128.Internal.U256;
using static Decimal128.Internal.U256AddSub;

namespace Decimal128.Internal;

internal static class DivPow10RecipMul256
{
    private static readonly UInt128[] rmp10_256_m = new UInt128[156]
    {
        new UInt128(0, 0), new UInt128(0, 0), // index 0 unused (pow10 is 1-based)
        new UInt128(3689348814741910323L, 3689348814741910324L), new UInt128(3689348814741910323L, 3689348814741910323L), // 1/5^1
        new UInt128(4427218577690292387L, unchecked((ulong)-2951479051793528258L)), new UInt128(737869762948382064L, unchecked((ulong)-6640827866535438582L)), // 1/5^2
        new UInt128(unchecked((ulong)-6493253913945762169L), 3099053004383204672L), new UInt128(147573952589676412L, unchecked((ulong)-1328165573307087717L)), // 1/5^3
        new UInt128(6080046846694668212L, unchecked((ulong)-6758887028607179712L)), new UInt128(29514790517935282L, unchecked((ulong)-7644330744145238190L)), // 1/5^4
        new UInt128(unchecked((ulong)-6162688260144887004L), 2337571409020474381L), new UInt128(5902958103587056L, unchecked((ulong)-8907563778312868285L)), // 1/5^5
        new UInt128(unchecked((ulong)-8611235281512798048L), unchecked((ulong)-3221834532937815447L)), new UInt128(1180591620717411L, 5597184873821246989L), // 1/5^6
        new UInt128(1967101758439350713L, unchecked((ulong)-4333715721329473412L)), new UInt128(236118324143482L, 4808785789506159721L), // 1/5^7
        new UInt128(unchecked((ulong)-6985277277795950504L), 6511954485217925964L), new UInt128(47223664828696L, 8340454787385052590L), // 1/5^8
        new UInt128(5981642173924630545L, unchecked((ulong)-6076306732440235453L)), new UInt128(9444732965739L, 5357439772218920841L), // 1/5^9
        new UInt128(1196328434784926109L, 2474087468253863233L), new UInt128(1888946593147L, unchecked((ulong)-2617860860298126155L)), // 1/5^10
        new UInt128(unchecked((ulong)-7139431942526835425L), 7873515123134593293L), new UInt128(377789318629L, unchecked((ulong)-7902269801543445878L)), // 1/5^11
        new UInt128(unchecked((ulong)-8806584017989187732L), unchecked((ulong)-5803994604856901987L)), new UInt128(75557863725L, unchecked((ulong)-1580453960308689176L)), // 1/5^12
        new UInt128(1928032011144072776L, unchecked((ulong)-1160798920971380397L)), new UInt128(15111572745L, 3373258022680172488L), // 1/5^13
        new UInt128(unchecked((ulong)-6993091227255006092L), unchecked((ulong)-232159784194276079L)), new UInt128(3022314549L, 674651604536034497L), // 1/5^14
        new UInt128(5980079384032819428L, 3642916857903055108L), new UInt128(604462909L, unchecked((ulong)-3554418493834703424L)), // 1/5^15
        new UInt128(4885364691548474208L, unchecked((ulong)-2960765443161299301L)), new UInt128(120892581L, unchecked((ulong)-710883698766940685L)), // 1/5^16
        new UInt128(8355770567793515488L, 3097195726109650463L), new UInt128(24178516L, 7236520889730432509L), // 1/5^17
        new UInt128(1671154113558703097L, unchecked((ulong)-6759258484261890553L)), new UInt128(4835703L, 5136652992687996825L), // 1/5^18
        new UInt128(unchecked((ulong)-7044466806772080027L), 2337497117889532213L), new UInt128(967140L, unchecked((ulong)-6351367030946221282L)), // 1/5^19
        new UInt128(unchecked((ulong)-1408893361354416006L), unchecked((ulong)-6911198205905914203L)), new UInt128(193428L, 2419075408552666066L), // 1/5^20
        new UInt128(unchecked((ulong)-281778672270883202L), unchecked((ulong)-1382239641181182840L)), new UInt128(38685L, unchecked((ulong)-6894882547773287434L)), // 1/5^21
        new UInt128(unchecked((ulong)-7435053363937997287L), 7102249701247584079L), new UInt128(7737L, 2310372305187252836L), // 1/5^22
        new UInt128(unchecked((ulong)-5176359487529509781L), 8799147569733337463L), new UInt128(1547L, 7840772090521271213L), // 1/5^23
        new UInt128(2654076917236008367L, 1759829513946667493L), new UInt128(309L, 8946852047588074889L), // 1/5^24
        new UInt128(unchecked((ulong)-6847882246036618973L), 351965902789333499L), new UInt128(61L, unchecked((ulong)-1899978405224295346L)), // 1/5^25
        new UInt128(6009121180276496851L, unchecked((ulong)-3618955634184043623L)), new UInt128(12L, 6998701948438961577L), // 1/5^26
        new UInt128(unchecked((ulong)-2487524578686610953L), 2965557687905101599L), new UInt128(2L, 8778438019171612961L), // 1/5^27
        new UInt128(unchecked((ulong)-4852110859368579129L), 7911522758366919261L), new UInt128(15L, unchecked((ulong)-2847577713172242216L)), // 1/5^28
        new UInt128(6609338138472008727L, unchecked((ulong)-4197917691161140951L)), new UInt128(50L, unchecked((ulong)-5422899867409264766L)), // 1/5^29
        new UInt128(2703137969400876312L, unchecked((ulong)-2365290167489920073L)), new UInt128(162L, 4782813312741814689L), // 1/5^30
        new UInt128(unchecked((ulong)-6107353756884837092L), 7188466722999897057L), new UInt128(519L, 4236956156548076035L), // 1/5^31
        new UInt128(unchecked((ulong)-4387151793287708309L), 7157351315334744893L), new UInt128(6646L, 2582155397428628731L), // 1/5^32
        new UInt128(unchecked((ulong)-2970839294294935618L), 767431320619721717L), new UInt128(21267L, unchecked((ulong)-6494497987196029352L)), // 1/5^33
        new UInt128(unchecked((ulong)-2127988112259973332L), unchecked((ulong)-1233568588758800830L)), new UInt128(68056L, 8732396958907988661L), // 1/5^34
        new UInt128(unchecked((ulong)-1412806133734286376L), unchecked((ulong)-4721631491886919659L)), new UInt128(871122L, unchecked((ulong)-2595132182976965148L)), // 1/5^35
        new UInt128(unchecked((ulong)-831630813207806078L), 7026872114413319028L), new UInt128(2787593L, 2763623458699442498L), // 1/5^36
        new UInt128(4717479027218841198L, 349897877671158949L), new UInt128(8920298L, 1464897438354395350L), // 1/5^37
        new UInt128(unchecked((ulong)-6024547116953218483L), 789344019448924213L), new UInt128(114179815L, 7682640766710529513L), // 1/5^38
        new UInt128(unchecked((ulong)-1130288878820664464L), unchecked((ulong)-3057873599182770953L)), new UInt128(91343852L, 6146112613368423610L), // 1/5^39
        new UInt128(3237233263213644537L, unchecked((ulong)-1223149439673108381L)), new UInt128(36537540L, unchecked((ulong)-1230903769394540879L)), // 1/5^40
        new UInt128(unchecked((ulong)-4788911018912905017L), unchecked((ulong)-978519551738486705L)), new UInt128(29230032L, unchecked((ulong)-4674071830257543027L)), // 1/5^41
        new UInt128(unchecked((ulong)-5604913222307072330L), 6987289808788425965L), new UInt128(11692013L, 1819720082638893112L), // 1/5^42
        new UInt128(5136732340560991714L, unchecked((ulong)-8273130520710360583L)), new UInt128(4676805L, 4417236847797467568L), // 1/5^43
        new UInt128(unchecked((ulong)-6958660571776937598L), 760193212915532180L), new UInt128(3741444L, 3533789478237974054L), // 1/5^44
        new UInt128(8284582215514955930L, 7682774914650033519L), new UInt128(1496577L, unchecked((ulong)-5965181838188631025L)), // 1/5^45
        new UInt128(7003181700947892695L, 6762458780601923731L), new UInt128(598631L, 1303276079466457913L), // 1/5^46
        new UInt128(unchecked((ulong)-9154849898209327137L), 9099315839223449308L), new UInt128(478904L, unchecked((ulong)-2646727951168743993L)), // 1/5^47
        new UInt128(27408855458179468L, unchecked((ulong)-7428320108536351246L)), new UInt128(191561L, unchecked((ulong)-1058691180467497597L)), // 1/5^48
        new UInt128(10963542183271787L, 8096718400811190471L), new UInt128(76624L, unchecked((ulong)-4112825286928909362L)), // 1/5^49
        new UInt128(7387468463230438076L, 6477374720648952377L), new UInt128(61299L, unchecked((ulong)-3290260229543127490L)), // 1/5^50
        new UInt128(2954987385292175230L, unchecked((ulong)-8477096555966150018L)), new UInt128(24519L, unchecked((ulong)-1316104091817250996L)), // 1/5^51
        new UInt128(unchecked((ulong)-6196702675366950555L), unchecked((ulong)-3390838622386460007L)), new UInt128(9807L, unchecked((ulong)-526441636726900399L)), // 1/5^52
        new UInt128(unchecked((ulong)-4957362140293560444L), unchecked((ulong)-6402019712651078329L)), new UInt128(7846L, 6957544320102300327L), // 1/5^53
        new UInt128(9085101588108306792L, 4817889744423389315L), new UInt128(3138L, unchecked((ulong)-8285028716184810839L)), // 1/5^54
        new UInt128(3634040635243322716L, unchecked((ulong)-1762192916972554597L)), new UInt128(1255L, 7754034957751806634L), // 1/5^55
        new UInt128(6596581322936568496L, unchecked((ulong)-5099103148319954001L)), new UInt128(1004L, 6203227966201445307L), // 1/5^56
        new UInt128(unchecked((ulong)-8429413915051103571L), 1649707555413928723L), new UInt128(401L, unchecked((ulong)-4897406443003242524L)), // 1/5^57
        new UInt128(7696280878205289541L, 4349231836907481813L), new UInt128(160L, unchecked((ulong)-5648311391943207333L)), // 1/5^58
        new UInt128(6767861166024026139L, unchecked((ulong)-5639004894720827921L)), new UInt128(64L, 5119373072706537713L), // 1/5^59
        new UInt128(unchecked((ulong)-1964408696664599735L), 6556842528449068633L), new UInt128(51L, 7784847272907140493L), // 1/5^60
        new UInt128(unchecked((ulong)-785763478665839894L), 2622737011379627453L), new UInt128(20L, unchecked((ulong)-7954107535062874773L)), // 1/5^61
        new UInt128(unchecked((ulong)-7693003020950156604L), 1049094804551850982L), new UInt128(8L, 4197054615458670737L), // 1/5^62
        new UInt128(8602992842207516009L, unchecked((ulong)-6539421785842339861L)), new UInt128(6L, unchecked((ulong)-7710402751858794380L)), // 1/5^63
        new UInt128(unchecked((ulong)-248151677858903920L), unchecked((ulong)-6305117529078846267L)), new UInt128(2L, unchecked((ulong)-6773509915485428076L)), // 1/5^64
        new UInt128(3590088143598348755L, 8545999432594192463L), new UInt128(1L, 979944848547739093L), // 1/5^65
        new UInt128(6561419329620589327L, unchecked((ulong)-7920595712892287322L)), new UInt128(0L, unchecked((ulong)-2905392935903719049L)), // 1/5^66
        new UInt128(unchecked((ulong)-1064781082893674593L), unchecked((ulong)-3168238285156914929L)), new UInt128(0L, 6216540455122333026L), // 1/5^67
        new UInt128(unchecked((ulong)-4115261247899380161L), unchecked((ulong)-1267295314062765971L)), new UInt128(0L, 2486616182048933210L), // 1/5^68
        new UInt128(unchecked((ulong)-6981557813061414452L), unchecked((ulong)-4703185065992123100L)), new UInt128(0L, 1989292945639146568L), // 1/5^69
        new UInt128(8275423319001165189L, 1808074788345061083L), new UInt128(0L, 795717178255658627L), // 1/5^70
        new UInt128(unchecked((ulong)-379179487141444248L), 8101927544821845080L), new UInt128(0L, 318286871302263450L), // 1/5^71
        new UInt128(unchecked((ulong)-3992692404455065722L), unchecked((ulong)-4586504408368254905L)), new UInt128(0L, 254629497041810760L), // 1/5^72
        new UInt128(5781620667701794357L, unchecked((ulong)-1834601763347301962L)), new UInt128(0L, 101851798816724304L), // 1/5^73
        new UInt128(unchecked((ulong)-5066049362403102904L), unchecked((ulong)-4423189520080831108L)), new UInt128(0L, 40740719526689721L), // 1/5^74
        new UInt128(7015206954303248647L, 150797198677245437L), new UInt128(0L, 32592575621351777L), // 1/5^75
        new UInt128(unchecked((ulong)-883266033020610865L), unchecked((ulong)-7318378750012922471L)), new UInt128(0L, 13037030248540710L), // 1/5^76
        new UInt128(7025391216275576300L, unchecked((ulong)-6616700314747079311L)), new UInt128(0L, 5214812099416284L), // 1/5^77
    };

    private static readonly int[] rmp10_256_s256 = new int[78]
    {
        0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        5, 9, 13, 17, 23, 27, 31, 37, 41, 45, 51, 53, 54, 56, 57, 58, 60, 61, 62, 64, 65,
        66, 68, 69, 70, 72, 73, 74, 76, 77, 78, 79, 81, 82, 83, 85, 86, 87, 89, 90, 91,
        93, 94, 95, 97, 98, 99, 101, 102, 103
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void macCol512(ulong a, ulong b, ref ulong acc0, ref ulong acc1, ref ulong acc2)
    {
        ulong hi = Math.BigMul(a, b, out ulong lo);
        ulong sum0 = acc0 + lo;
        ulong c = (sum0 < acc0) ? 1UL : 0UL;
        ulong sum1 = acc1 + hi;
        ulong carry1 = (sum1 < acc1) ? 1UL : 0UL;
        ulong nextSum1 = sum1 + c;
        ulong cOut = carry1 + ((nextSum1 < sum1) ? 1UL : 0UL);
        acc0 = sum0;
        acc1 = nextSum1;
        acc2 += cOut;
    }

    // Full 256x256 -> 512 product, M supplied as its two 128-bit limbs. A comba
    // whose column accumulator never loses the carry of up to four 64x64 products:
    // columns 0..3 of a 4-limb M = A*Mlo, columns 4..7 = A*Mhi, summed in place.
    internal static (U256, U256) mul512_256x256(
        ulong a0, ulong a1, ulong a2, ulong a3,
        ulong m0, ulong m1, ulong m2, ulong m3)
    {
        ulong acc0 = 0;
        ulong acc1 = 0;
        ulong acc2 = 0;

        macCol512(a0, m0, ref acc0, ref acc1, ref acc2);
        ulong r0 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a1, m0, ref acc0, ref acc1, ref acc2);
        macCol512(a0, m1, ref acc0, ref acc1, ref acc2);
        ulong r1 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a2, m0, ref acc0, ref acc1, ref acc2);
        macCol512(a1, m1, ref acc0, ref acc1, ref acc2);
        macCol512(a0, m2, ref acc0, ref acc1, ref acc2);
        ulong r2 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a3, m0, ref acc0, ref acc1, ref acc2);
        macCol512(a2, m1, ref acc0, ref acc1, ref acc2);
        macCol512(a1, m2, ref acc0, ref acc1, ref acc2);
        macCol512(a0, m3, ref acc0, ref acc1, ref acc2);
        ulong r3 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a3, m1, ref acc0, ref acc1, ref acc2);
        macCol512(a2, m2, ref acc0, ref acc1, ref acc2);
        macCol512(a1, m3, ref acc0, ref acc1, ref acc2);
        ulong r4 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a3, m2, ref acc0, ref acc1, ref acc2);
        macCol512(a2, m3, ref acc0, ref acc1, ref acc2);
        ulong r5 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        macCol512(a3, m3, ref acc0, ref acc1, ref acc2);
        ulong r6 = acc0;
        acc0 = acc1; acc1 = acc2; acc2 = 0;

        ulong r7 = acc0;

        U256 pLo = new U256((long)r0, (long)r1, (long)r2, (long)r3);
        U256 pHi = new U256((long)r4, (long)r5, (long)r6, (long)r7);
        return (pLo, pHi);
    }

    // Dword accessors over the single interleaved RMP10_256_M table (D50); dw0..dw3
    // are the four 64-bit dwords of M in ascending significance. Mirrors
    // pow10_256_dw*.
    private static long rmp10_256_dw0(int k)
    {
        return (long)(ulong)rmp10_256_m[k << 1];
    }
    private static long rmp10_256_dw1(int k)
    {
        return (long)(ulong)(rmp10_256_m[k << 1] >> 64);
    }
    private static long rmp10_256_dw2(int k)
    {
        return (long)(ulong)rmp10_256_m[(k << 1) | 1];
    }
    private static long rmp10_256_dw3(int k)
    {
        return (long)(ulong)(rmp10_256_m[(k << 1) | 1] >> 64);
    }

    // True iff any of the low `n` bits (0 <= n < 256) of x are set.
    internal static bool lowBitsNonZero_256(long d0, long d1, long d2, long d3, int n)
    {
        if (n <= 0)
        {
            return false;
        }
        ulong u0 = (ulong)d0;
        ulong u1 = (ulong)d1;
        ulong u2 = (ulong)d2;
        ulong u3 = (ulong)d3;
        if (n < 64)
        {
            return (u0 & ((1UL << n) - 1UL)) != 0;
        }
        if (n == 64)
        {
            return u0 != 0;
        }
        if (n < 128)
        {
            return u0 != 0 || (u1 & ((1UL << (n - 64)) - 1UL)) != 0;
        }
        if (n == 128)
        {
            return (u0 | u1) != 0;
        }
        if (n < 192)
        {
            return (u0 | u1) != 0 || (u2 & ((1UL << (n - 128)) - 1UL)) != 0;
        }
        if (n == 192)
        {
            return (u0 | u1 | u2) != 0;
        }
        return (u0 | u1 | u2) != 0 || (u3 & ((1UL << (n - 192)) - 1UL)) != 0;
    }

    // Single reciprocal-multiply kernel for x / 10^pow10 (256-bit dividend,
    // coefficient above 128 bits), pow10 1..77, returning the 128-bit quotient and
    // the classified residue. One 256*256->512 multiply plus a shift, uniform
    // across the whole range (PrimitiveLayer.md D47). Backs Core's
    // div_256_pow10_q128res dispatch when the high half is nonzero.
    internal static quot128Residue divPow10_q128res_256_recipmul(U256 x, int pow10)
    {
        demand("recipmul256: pow10 outside [1, 77]", pow10 > 0 && pow10 <= 77);
        int k = pow10;
        long m0 = rmp10_256_dw0(k);
        long m1 = rmp10_256_dw1(k);
        long m2 = rmp10_256_dw2(k);
        long m3 = rmp10_256_dw3(k);
        int s256 = rmp10_256_s256[k]; // = S - 256
        int sh = k - 1;               // 0..76

        // Strip k-1 low bits (the 2^(k-1) factor of 10^k); track them as sticky.
        U256 a = U256.shr_256_256(x.dw0, x.dw1, x.dw2, x.dw3, sh);
        bool stickyAlfa = lowBitsNonZero_256(x.dw0, x.dw1, x.dw2, x.dw3, sh);

        // P = A * M  (512-bit), M = m3:m2:m1:m0.
        var (pLo, pHi) = mul512_256x256(
            (ulong)a.dw0, (ulong)a.dw1, (ulong)a.dw2, (ulong)a.dw3,
            (ulong)m0, (ulong)m1, (ulong)m2, (ulong)m3);

        // quotPlusRound = P >> S = pHi >> s256.
        U256 quotPlusRound = U256.shr_256_256(pHi.dw0, pHi.dw1, pHi.dw2, pHi.dw3, s256);
        U256 q = U256.shr_256_256(quotPlusRound.dw0, quotPlusRound.dw1, quotPlusRound.dw2, quotPlusRound.dw3, 1);
        bool roundBit = (quotPlusRound.dw0 & 1) != 0;

        // stickyBeta = (P mod 2^S) >= M.
        bool highFrac = lowBitsNonZero_256(pHi.dw0, pHi.dw1, pHi.dw2, pHi.dw3, s256);
        bool pLoGeM = U256AddSub.cmp_int_256x256(pLo.dw0, pLo.dw1, pLo.dw2, pLo.dw3, m0, m1, m2, m3) >= 0;
        bool sticky = stickyAlfa || highFrac || pLoGeM;

        Residue res = Residue.RESIDUE_EXACT;
        if (roundBit && sticky)
        {
            res = Residue.RESIDUE_GT_HALF;
        }
        else if (roundBit)
        {
            res = Residue.RESIDUE_HALF;
        }
        else if (sticky)
        {
            res = Residue.RESIDUE_LT_HALF;
        }
        return new quot128Residue(q.dw0, q.dw1, res);
    }
}

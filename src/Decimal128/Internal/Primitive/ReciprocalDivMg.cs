// Moller & Granlund 2011 ("Improved division by invariant integers") reciprocal
// division primitives (tier-1, like barrettStep). Each division STEP estimates a
// quotient word by multiplying the numerator by a precomputed reciprocal v, then
// applies <= 2 compare-subtract corrections -- no hardware divide in the step. One
// 128/64 divide remains in the reciprocal build (vReciprocal_*); a table+Newton build
// would remove even that (MgDivideProductionMigrationWorkOrder.md Section 9).
// Algorithm numbering (M&G): Alg. 3 = single-word reciprocal; Alg. 4 = DIV2BY1 (2-word
// / 1-word); Alg. 5 = DIV3BY2 (3-word / 2-word). GMP symbols: invert_limb, invert_pi1,
// udiv_qrnnd_preinv, udiv_qr_3by2.

using System;
using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class ReciprocalDivMg
{
    // Single-word reciprocal `v` of a normalized 1-word divisor `d` (top bit set):
    // `v = floor((2^128 - 1) / d) - 2^64`. The value DIV2BY1 (Alg. 4) consumes.
    // One 128/64 divide. Precondition: `d` normalized (`d >= 2^63`).
    public static long vReciprocal_64_64_mg(long d)
    {
        ulong dd = (ulong)d;
        ulong x = (0UL - dd) - 1UL;
        
        // bits.Div64(x, ^uint64(0), dd)
        UInt128 num = ((UInt128)x << 64) | ~0UL;
        ulong qLo = (ulong)(num / dd);
        
        return (long)qLo;
    }

    // Single-word reciprocal `v` of the normalized 2-word divisor `(d1:d0)` (d1's
    // top bit set): extends the Alg. 3 single-word reciprocal of `d1` to the
    // two-word divisor. Returns the value DIV3BY2 (Alg. 5) consumes. One 128/64
    // divide. Precondition: `d1 >= 2^63`.
    public static long vReciprocal_64_128_mg(long d1, long d0)
    {
        ulong D1 = (ulong)d1;
        ulong D0 = (ulong)d0;
        ulong v = (ulong)vReciprocal_64_64_mg((long)D1);
        ulong p = D1 * v + D0;
        if (p < D0)
        {
            v = v - 1;
            if (p >= D1)
            {
                v = v - 1;
                p = p - D1;
            }
            p = p - D1;
        }
        // t1, t0 := bits.Mul64(D0, v)
        ulong t1 = Math.BigMul(D0, v, out ulong t0);
        p = p + t1;
        if (p < t1)
        {
            v = v - 1;
            if ((p >= D1) && ((p > D1) || (t0 >= D0)))
            {
                v = v - 1;
            }
        }
        return (long)v;
    }

    // Divide the 2-word numerator `(u1:u0)` by the normalized 1-word divisor `d`
    // (top bit set) using the precomputed reciprocal `v`. Requires `u1 < d`.
    // Returns the 64-bit quotient and the `< d` remainder. No hardware divide.
    public static quot64Rem64 divRem_q64r64_128x64x64_v_mg(long u1, long u0, long d, long v)
    {
        ulong U1 = (ulong)u1;
        ulong U0 = (ulong)u0;
        ulong D = (ulong)d;
        ulong V = (ulong)v;

        // (q : q0) = v*u1 + (u1 : u0); then q += 1.
        ulong pHi = Math.BigMul(U1, V, out ulong pLo);
        // qLo, c := bits.Add64(pLo, U0, 0)
        ulong qLo = pLo + U0;
        ulong c = (qLo < pLo) ? 1UL : 0UL;
        
        ulong qHi = pHi + U1 + c;
        ulong q = qHi;
        ulong q0 = qLo;
        q = q + 1;
        ulong r = U0 - q * D;

        if (r > q0)
        {
            q = q - 1;
            r = r + D;
        }
        if (r >= D)
        {
            q = q + 1;
            r = r - D;
        }
        return new quot64Rem64((long)q, (long)r);
    }

    // Divide the 3-word numerator `(n2:n1:n0)` by the normalized 2-word divisor
    // `(d1:d0)` using the precomputed reciprocal `v`. Requires `(n2:n1) < (d1:d0)`.
    // Returns the 64-bit quotient and the `< d` 128-bit remainder. No hardware divide.
    public static quot64Rem128 divRem_q64r128_192x128x64_v_mg(long n2, long n1, long n0, long d1, long d0, long v)
    {
        ulong N2 = (ulong)n2;
        ulong N1 = (ulong)n1;
        ulong N0 = (ulong)n0;
        ulong D1 = (ulong)d1;
        ulong D0 = (ulong)d0;
        ulong V = (ulong)v;

        // (q : q0) = n2*v + (n2 : n1)
        ulong pHi = Math.BigMul(N2, V, out ulong pLo);
        // qLo, c := bits.Add64(pLo, N1, 0)
        ulong qLo = pLo + N1;
        ulong c = (qLo < pLo) ? 1UL : 0UL;
        ulong qHi = pHi + N2 + c;
        ulong q = qHi;
        ulong q0 = qLo;

        // rem = (n1 : n0) - q*d - d
        ulong pdHi = Math.BigMul(q, D0, out ulong pdLo);
        pdHi = pdHi + q * D1;
        
        // remLo, b := bits.Sub64(N0, pdLo, 0)
        ulong remLo = N0 - pdLo;
        ulong b = (N0 < pdLo) ? 1UL : 0UL;
        // remHi, _ := bits.Sub64(N1, pdHi, b)
        ulong remHi = N1 - pdHi - b;
        ulong borrow1 = (N1 < pdHi) ? 1UL : 0UL;
        ulong borrow2 = ((N1 - pdHi) < b) ? 1UL : 0UL;
        
        // remLo, b = bits.Sub64(remLo, D0, 0)
        ulong nextRemLo = remLo - D0;
        b = (remLo < D0) ? 1UL : 0UL;
        remLo = nextRemLo;
        
        // remHi, _ = bits.Sub64(remHi, D1, b)
        remHi = remHi - D1 - b;
        
        q = q + 1;

        // Correction 1: estimate was one too large.
        if (remHi >= q0)
        {
            q = q - 1;
            // remLo, c = bits.Add64(remLo, D0, 0)
            ulong nextLo = remLo + D0;
            c = (nextLo < remLo) ? 1UL : 0UL;
            remLo = nextLo;
            
            // remHi, _ = bits.Add64(remHi, D1, c)
            remHi = remHi + D1 + c;
        }
        // Correction 2: still one short (rare). rem >= d (128-bit compare).
        if (remHi > D1 || (remHi == D1 && remLo >= D0))
        {
            q = q + 1;
            // remLo, b = bits.Sub64(remLo, D0, 0)
            ulong nextLo = remLo - D0;
            b = (remLo < D0) ? 1UL : 0UL;
            remLo = nextLo;
            
            // remHi, _ = bits.Sub64(remHi, D1, b)
            remHi = remHi - D1 - b;
        }
        return new quot64Rem128((long)q, (long)remLo, (long)remHi);
    }

    // --- Divide-free reciprocals (M&G Alg. 2: a table seed and Newton steps) ---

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

    // Single-word reciprocal `v = floor((2^128 - 1) / d) - 2^64` of a normalized 1-word
    // divisor `d` (top bit set), without a divide: Moller & Granlund 2011, Alg. 2 (a table
    // seed and three Newton steps, then one adjustment). The same value as
    // vReciprocal_64_64_mg, whose 128/64 divide is a software routine on arm64.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong vReciprocal_64_64_mgNewton(ulong d)
    {
        ulong d0 = d & 1;
        ulong d40 = (d >> 24) + 1;
        ulong d63 = (d >> 1) + d0;
        ulong v0 = RECIP_V0[(int)(d >> 55) & 255];
        ulong v1 = (v0 << 11) - ((v0 * v0 * d40) >> 40) - 1;
        ulong v2 = (v1 << 13) + ((v1 * ((1UL << 60) - v1 * d40)) >> 47);
        ulong e = ((v2 >> 1) & (0 - d0)) - v2 * d63; // modulo 2^64
        ulong h = Math.BigMul(v2, e, out _);
        ulong v3 = (v2 << 31) + (h >> 1);
        h = Math.BigMul(v3, d, out ulong l);
        ulong c = (l + d < l) ? 1UL : 0UL;
        return v3 - (h + d + c);
    }

    // vReciprocal_64_128_mg for the normalized 2-word divisor (d1:d0), started from the
    // divide-free vReciprocal_64_64_mgNewton: the same value, no 128/64 divide.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong vReciprocal_64_128_mgNewton(ulong d1, ulong d0)
    {
        ulong v = vReciprocal_64_64_mgNewton(d1);
        ulong p = d1 * v + d0;
        if (p < d0)
        {
            v = v - 1;
            if (p >= d1)
            {
                v = v - 1;
                p = p - d1;
            }
            p = p - d1;
        }
        ulong t1 = Math.BigMul(d0, v, out ulong t0);
        p = p + t1;
        if (p < t1)
        {
            v = v - 1;
            if ((p >= d1) && ((p > d1) || (t0 >= d0)))
            {
                v = v - 1;
            }
        }
        return v;
    }
}

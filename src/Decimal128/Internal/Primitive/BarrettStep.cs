// Single Barrett-reduction step for a 64-bit dividend chunk (D10).

using System.Runtime.CompilerServices;

namespace Decimal128.Internal;

internal static class BarrettStep
{
    public static quot64Rem64 divRem_q64r64_64x64x64_mu_barrettStep(long dw, long denom, long mu)
    {
        ulong qHat = (ulong)Tier0.umulHi_64_64x64(dw, mu);
        ulong d = (ulong)denom;
        ulong rHat = (ulong)dw - qHat * d;
        ulong rMinusDenom = rHat - d;
        if (rHat < d)
        {
            return new quot64Rem64((long)qHat, (long)rHat);
        }
        return new quot64Rem64((long)(qHat + 1), (long)rMinusDenom);
    }
}

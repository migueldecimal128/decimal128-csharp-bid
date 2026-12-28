// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using Decimal128.Internal;
using Xunit;
using static Decimal128.Internal.d128;
using static Decimal128.Tests.TestSupport;

namespace Decimal128.Tests;

// The one genuinely-structural remnant of the former TestNonFiniteProperties{,2,3}
// suite: the NaN-payload getter. d128_nanPayload returns a 128-bit payload, not
// an (op, operands, result) tuple, so it stays bespoke — the predicate
// assertions those tests carried are now native cases (Resources/native/
// nonfinite.txt), and payload round-tripping through formatting is covered by
// nanpayload.txt / printnan.txt.
public class NonFinitePayloadTests
{
    [Fact]
    public void payloadGetter()
    {
        Assert.Equal(u128Of(0L, 0L), d128_nanPayload(d128_infinity(false)));
        Assert.Equal(u128Of(1234L, 0L), d128_nanPayload(d128_nan_64x64(false, true, 1234, 0)));
        Assert.Equal(u128Of(999L, 0L), d128_nanPayload(d128_nan_64x64(true, false, 999, 0)));
    }
}

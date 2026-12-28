// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Ported from the reference TestFinance. Tolerance-based
// (the legacy compared |actual - expected| <= tol); the Core finance ops are
// byte-identical compositions of d128 arithmetic, so the results match the
// reference expected values across all ports.

using System.Collections.Generic;
using Xunit;
using Decimal128.Internal;
using static Decimal128.Internal.D128Parse;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.D128ArithCompare;

namespace Decimal128.Tests;

// Core-level: exercises the internal `BasicFinance` (`d128_*_tte`) directly.
public class FinanceTests
{
    private static d128 Dec(string s) => d128_parseOrNaN(s);

    private static void Check(string label, string expected, d128 actual, string tol = "1e-15")
    {
        d128 diff = D128NonComputational.d128_abs(d128_subtract_tte(actual, Dec(expected)));
        Assert.True(d128_isLessEqual(diff, Dec(tol)), $"{label}: expected {expected}");
    }

    [Fact]
    public void finance()
    {
        d128[] flows = { Dec("-1000"), Dec("400"), Dec("500"), Dec("400") };

        // simple & compound interest
        Check("simpleInterest", "150",
            BasicFinance.d128_simpleInterest_tte(Dec("1000"), Dec("0.05"), Dec("3")));
        Check("compoundInterest", "1628.894626777441406250",
            BasicFinance.d128_compoundInterest_tte(Dec("1000"), Dec("0.05"), 10));
        Check("effectiveAnnualRate", "0.12682503013196972066",
            BasicFinance.d128_effectiveAnnualRate_tte(Dec("0.12"), 12));

        // mortgage payment
        Check("mortgagePayment", "1199.10105030550478918292",
            BasicFinance.d128_mortgagePayment_tte(Dec("200000"), Dec("0.005"), 360));
        Check("mortgagePayment zero-rate", "1000",
            BasicFinance.d128_mortgagePayment_tte(Dec("12000"), Dec("0"), 12));

        // amortization schedule
        amortizationRow[] sched = BasicFinance.d128_amortizationSchedule_tte(Dec("200000"), Dec("0.005"), 360);
        Check("amort row1 interest", "1000", sched[0].interest, "1e-10");
        Check("amort final balance", "0", sched[sched.Length - 1].balance, "0.01");

        // annuity PV / FV
        Check("presentValueAnnuity", "10621.6936288139243718",
            BasicFinance.d128_presentValueAnnuity_tte(Dec("500"), Dec("0.01"), 24));
        Check("futureValueAnnuity", "7867.2209929367732338",
            BasicFinance.d128_futureValueAnnuity_tte(Dec("200"), Dec("0.005"), 36));

        // NPV
        Check("npv r=0.10", "77.38542449286250939143", BasicFinance.d128_npv_tte(Dec("0.10"), flows));
        Check("npv r=0.20", "-87.96296296296296296296", BasicFinance.d128_npv_tte(Dec("0.20"), flows));

        // IRR + NPV-at-IRR ~ 0
        d128 irrResult = BasicFinance.d128_irr_tte(flows, Dec("0.1"), Dec("1e-10"), 200);
        Assert.False(d128.d128_isNaN(irrResult), "IRR did not converge");
        Check("irr", "0.14332259275356270085", irrResult);
        Check("npv at irr", "0", BasicFinance.d128_npv_tte(irrResult, flows), "1e-8");

        // MIRR
        Check("mirr", "0.13490286191516542854",
            BasicFinance.d128_mirr_tte(flows, Dec("0.10"), Dec("0.12")));

        // single PV / FV / CAGR
        Check("presentValue", "680.58319703375316322003",
            BasicFinance.d128_presentValue_tte(Dec("1000"), Dec("0.08"), 5));
        Check("futureValue", "751.8151294956800000",
            BasicFinance.d128_futureValue_tte(Dec("500"), Dec("0.06"), 7));
        Check("cagr", "0.07177346253629316421",
            BasicFinance.d128_cagr_tte(Dec("1000"), Dec("2000"), 10));
    }
}

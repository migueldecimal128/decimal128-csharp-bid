// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

// Ported from the reference TestFinanceWrapper: the TestFinance checks through the
// public Finance API, tolerance-based like the core test.

using System.Collections.Generic;
using Xunit;

namespace Decimal128.Tests;

// Wrapper-level: the same 18 checks through the public `Finance` API, confirming
// the wrapper forwards correctly.
public class FinanceWrapperTests
{
    private static Decimal128 D(string s) => Decimal128.Parse(s);

    private static void Check(string label, string expected, Decimal128 actual, string tol = "1e-15")
    {
        Decimal128 diff = (actual - D(expected)).Abs();
        Assert.True(diff <= D(tol), $"{label}: expected {expected}, got {actual}");
    }

    [Fact]
    public void finance()
    {
        Decimal128[] flows = { D("-1000"), D("400"), D("500"), D("400") };

        Check("simpleInterest", "150",
            Finance.SimpleInterest(D("1000"), D("0.05"), D("3")));
        Check("compoundInterest", "1628.894626777441406250",
            Finance.CompoundInterest(D("1000"), D("0.05"), 10));
        Check("effectiveAnnualRate", "0.12682503013196972066",
            Finance.EffectiveAnnualRate(D("0.12"), 12));

        Check("mortgagePayment", "1199.10105030550478918292",
            Finance.MortgagePayment(D("200000"), D("0.005"), 360));
        Check("mortgagePayment zero-rate", "1000",
            Finance.MortgagePayment(D("12000"), D("0"), 12));

        IReadOnlyList<AmortizationRow> sched = Finance.AmortizationSchedule(D("200000"), D("0.005"), 360);
        Check("amort row1 interest", "1000", sched[0].Interest, "1e-10");
        Check("amort final balance", "0", sched[sched.Count - 1].Balance, "0.01");

        Check("presentValueAnnuity", "10621.6936288139243718",
            Finance.PresentValueAnnuity(D("500"), D("0.01"), 24));
        Check("futureValueAnnuity", "7867.2209929367732338",
            Finance.FutureValueAnnuity(D("200"), D("0.005"), 36));

        Check("npv r=0.10", "77.38542449286250939143", Finance.Npv(D("0.10"), flows));
        Check("npv r=0.20", "-87.96296296296296296296", Finance.Npv(D("0.20"), flows));

        Decimal128? irrResult = Finance.Irr(flows, D("0.1"), D("1e-10"), 200);
        Assert.True(irrResult.HasValue, "IRR did not converge");
        Check("irr", "0.14332259275356270085", irrResult.Value);
        Check("npv at irr", "0", Finance.Npv(irrResult.Value, flows), "1e-8");

        Check("mirr", "0.13490286191516542854",
            Finance.Mirr(flows, D("0.10"), D("0.12")));

        Check("presentValue", "680.58319703375316322003",
            Finance.PresentValue(D("1000"), D("0.08"), 5));
        Check("futureValue", "751.8151294956800000",
            Finance.FutureValue(D("500"), D("0.06"), 7));
        Check("cagr", "0.07177346253629316421",
            Finance.Cagr(D("1000"), D("2000"), 10));

        // irr default-parameter overload converges to the same rate
        Decimal128? irrDefault = Finance.Irr(flows);
        Assert.True(irrDefault.HasValue);
        Check("irr default", "0.14332259275356270085", irrDefault.Value);
    }
}

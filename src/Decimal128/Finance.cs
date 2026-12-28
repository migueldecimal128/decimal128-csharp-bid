// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT
//
// Public financial functions over `Decimal128`, forwarding to the Core
// `BasicFinance` implementation (one byte-identical algorithm per platform).
// All compute at ties-to-even, quiet. Adds no arithmetic (WrapperLayer.md §1) —
// it renames the `d128_<name>_tte` ops to the plain financial names, keeping the
// canonical finance acronyms (Npv, Irr, Mirr, Cagr) and spelling out the rest,
// and maps the Core `irr` NaN sentinel to a nullable at the edge.

using System.Collections.Generic;
using Decimal128.Internal;

namespace Decimal128;

/// <summary>
/// One row in an amortization schedule.
/// </summary>
public readonly struct AmortizationRow
{
    /// <summary>The 1-based payment period.</summary>
    public int Period { get; }
    /// <summary>The fixed payment made this period.</summary>
    public Decimal128 Payment { get; }
    /// <summary>The interest portion of this period's payment.</summary>
    public Decimal128 Interest { get; }
    /// <summary>The principal portion of this period's payment.</summary>
    public Decimal128 PrincipalPaid { get; }
    /// <summary>The remaining balance after this period's payment.</summary>
    public Decimal128 Balance { get; }

    internal AmortizationRow(int period, Decimal128 payment, Decimal128 interest, Decimal128 principalPaid, Decimal128 balance)
    {
        Period = period;
        Payment = payment;
        Interest = interest;
        PrincipalPaid = principalPaid;
        Balance = balance;
    }
}

/// <summary>
/// Financial calculations built on <see cref="Decimal128"/> (IEEE 754-2019 decimal128).
/// </summary>
public static class Finance
{
    private static readonly Decimal128 DefaultGuess = Decimal128.Parse("0.1");
    private static readonly Decimal128 DefaultTolerance = Decimal128.Parse("1e-10");
    private const int DefaultMaxIter = 200;

    /// <summary>Simple interest earned over <paramref name="periods"/> periods: principal * rate * periods.</summary>
    public static Decimal128 SimpleInterest(Decimal128 principal, Decimal128 rate, Decimal128 periods) =>
        new Decimal128(BasicFinance.d128_simpleInterest_tte(principal.core, rate.core, periods.core));

    /// <summary>Future value with compound interest: principal * (1 + rate)^numPeriods.</summary>
    public static Decimal128 CompoundInterest(Decimal128 principal, Decimal128 rate, int numPeriods) =>
        new Decimal128(BasicFinance.d128_compoundInterest_tte(principal.core, rate.core, numPeriods));

    /// <summary>Effective annual rate: (1 + nominalRate / timesPerYear)^timesPerYear - 1.</summary>
    public static Decimal128 EffectiveAnnualRate(Decimal128 nominalRate, int timesPerYear) =>
        new Decimal128(BasicFinance.d128_effectiveAnnualRate_tte(nominalRate.core, timesPerYear));

    /// <summary>Fixed-rate mortgage / annuity payment. periodicRate = 0 -> principal / numPayments.</summary>
    public static Decimal128 MortgagePayment(Decimal128 principal, Decimal128 periodicRate, int numPayments) =>
        new Decimal128(BasicFinance.d128_mortgagePayment_tte(principal.core, periodicRate.core, numPayments));

    /// <summary>
    /// Full amortization schedule -- one <c>AmortizationRow</c> per payment period.
    /// </summary>
    public static IReadOnlyList<AmortizationRow> AmortizationSchedule(Decimal128 principal, Decimal128 periodicRate, int numPayments)
    {
        amortizationRow[] core = BasicFinance.d128_amortizationSchedule_tte(principal.core, periodicRate.core, numPayments);
        AmortizationRow[] rows = new AmortizationRow[core.Length];
        for (int i = 0; i < core.Length; i++)
        {
            rows[i] = new AmortizationRow(
                core[i].period,
                new Decimal128(core[i].payment),
                new Decimal128(core[i].interest),
                new Decimal128(core[i].principalPaid),
                new Decimal128(core[i].balance));
        }
        return rows;
    }

    /// <summary>Present value of an ordinary annuity. periodicRate = 0 -> payment * numPeriods.</summary>
    public static Decimal128 PresentValueAnnuity(Decimal128 payment, Decimal128 periodicRate, int numPeriods) =>
        new Decimal128(BasicFinance.d128_presentValueAnnuity_tte(payment.core, periodicRate.core, numPeriods));

    /// <summary>Future value of an ordinary annuity. periodicRate = 0 -> payment * numPeriods.</summary>
    public static Decimal128 FutureValueAnnuity(Decimal128 payment, Decimal128 periodicRate, int numPeriods) =>
        new Decimal128(BasicFinance.d128_futureValueAnnuity_tte(payment.core, periodicRate.core, numPeriods));

    /// <summary>Present value of a single future cash flow: futureValue / (1+rate)^numPeriods.</summary>
    public static Decimal128 PresentValue(Decimal128 futureValue, Decimal128 rate, int numPeriods) =>
        new Decimal128(BasicFinance.d128_presentValue_tte(futureValue.core, rate.core, numPeriods));

    /// <summary>Future value of a single present cash flow: presentValue * (1+rate)^numPeriods.</summary>
    public static Decimal128 FutureValue(Decimal128 presentValue, Decimal128 rate, int numPeriods) =>
        new Decimal128(BasicFinance.d128_futureValue_tte(presentValue.core, rate.core, numPeriods));

    /// <summary>
    /// Compound annual growth rate: (futureValue/presentValue)^(1/numPeriods) - 1.
    /// presentValue and futureValue must be positive.
    /// </summary>
    public static Decimal128 Cagr(Decimal128 presentValue, Decimal128 futureValue, int numPeriods) =>
        new Decimal128(BasicFinance.d128_cagr_tte(presentValue.core, futureValue.core, numPeriods));

    /// <summary>
    /// Net present value of <paramref name="cashFlows"/> discounted at <paramref name="rate"/>.
    /// cashFlows[0] is the immediate (t = 0, undiscounted) flow.
    /// </summary>
    public static Decimal128 Npv(Decimal128 rate, IReadOnlyList<Decimal128> cashFlows) =>
        new Decimal128(BasicFinance.d128_npv_tte(rate.core, Cores(cashFlows)));

    /// <summary>
    /// Internal rate of return -- the rate making NPV(cashFlows) = 0, via Newton-Raphson.
    /// Returns <c>null</c> if it does not converge. Needs &gt;= 2 cash flows.
    /// </summary>
    public static Decimal128? Irr(IReadOnlyList<Decimal128> cashFlows, Decimal128 guess, Decimal128 tolerance, int maxIter)
    {
        d128 result = BasicFinance.d128_irr_tte(Cores(cashFlows), guess.core, tolerance.core, maxIter);
        return d128.d128_isNaN(result) ? (Decimal128?)null : new Decimal128(result);
    }

    /// <summary>
    /// Internal rate of return with the default guess (0.1), tolerance (1e-10), and
    /// maximum iterations (200). Returns <c>null</c> if it does not converge.
    /// </summary>
    public static Decimal128? Irr(IReadOnlyList<Decimal128> cashFlows) =>
        Irr(cashFlows, DefaultGuess, DefaultTolerance, DefaultMaxIter);

    /// <summary>
    /// Modified IRR -- positive flows reinvested at <c>reinvestRate</c>, negative flows
    /// discounted at <c>financeRate</c>. Needs at least one negative cash flow.
    /// </summary>
    public static Decimal128 Mirr(IReadOnlyList<Decimal128> cashFlows, Decimal128 financeRate, Decimal128 reinvestRate) =>
        new Decimal128(BasicFinance.d128_mirr_tte(Cores(cashFlows), financeRate.core, reinvestRate.core));

    private static d128[] Cores(IReadOnlyList<Decimal128> values)
    {
        d128[] arr = new d128[values.Count];
        for (int i = 0; i < values.Count; i++)
        {
            arr[i] = values[i].core;
        }
        return arr;
    }
}

// SPDX-License-Identifier: MIT
//
// Financial functions built on the decimal128 Core ops. Ported from the
// Kotlin-legacy BasicFinance.kt (via the Swift reference Core/BasicFinance.swift).
// They live in Core (not the wrapper) so every platform shares one byte-identical
// implementation. These are compositions of the IEEE primitives, not IEEE
// operations themselves, so they expose no rounding/flag ladder — a single
// ties-to-even (`_tte`) form each. `compound(x, n)` is `(1+x)^n`
// (d128_compound); `rootn` is the integer root.

using static Decimal128.Internal.Verify;
using static Decimal128.Internal.D128Parse;
using static Decimal128.Internal.D128ArithAdd;
using static Decimal128.Internal.D128ArithSub;
using static Decimal128.Internal.D128ArithMul;
using static Decimal128.Internal.D128ArithDiv;
using static Decimal128.Internal.D128ArithCompare;
using static Decimal128.Internal.D128Compound;
using static Decimal128.Internal.D128Rootn;

namespace Decimal128.Internal;

// One row in an amortization schedule (Core form; four `d128` plus an `int`).
internal readonly struct amortizationRow
{
    public readonly int period;
    public readonly d128 payment;
    public readonly d128 interest;
    public readonly d128 principalPaid;
    public readonly d128 balance;

    public amortizationRow(int period, d128 payment, d128 interest, d128 principalPaid, d128 balance)
    {
        this.period = period;
        this.payment = payment;
        this.interest = interest;
        this.principalPaid = principalPaid;
        this.balance = balance;
    }
}

internal static class BasicFinance
{
    private static readonly d128 FIN_ONE = d128.d128_fromInt64(1);
    private static readonly d128 FIN_ZERO = d128.d128_zero(false, 0);
    private static readonly d128 FIN_HALF_CENT = d128_parseOrNaN("0.005");

    // --- Simple & compound interest ---

    // Simple interest earned over `periods` periods: principal * rate * periods.
    public static d128 d128_simpleInterest_tte(d128 principal, d128 rate, d128 periods)
    {
        return d128_multiply_tte(d128_multiply_tte(principal, rate), periods);
    }

    // Future value with compound interest: principal * (1 + rate)^numPeriods.
    public static d128 d128_compoundInterest_tte(d128 principal, d128 rate, int numPeriods)
    {
        return d128_multiply_tte(principal, d128_compound_tte(rate, numPeriods));
    }

    // Effective annual rate: (1 + nominalRate / timesPerYear)^timesPerYear - 1.
    public static d128 d128_effectiveAnnualRate_tte(d128 nominalRate, int timesPerYear)
    {
        d128 perPeriod = d128_divide_tte(nominalRate, d128.d128_fromInt64(timesPerYear));
        return d128_subtract_tte(d128_compound_tte(perPeriod, timesPerYear), FIN_ONE);
    }

    // --- Mortgage / annuity payment ---

    // Fixed-rate mortgage / annuity payment: PV * r * (1+r)^n / ((1+r)^n - 1).
    // r = 0 -> PV / n (interest-free loan).
    public static d128 d128_mortgagePayment_tte(d128 principal, d128 periodicRate, int numPayments)
    {
        if (d128.d128_isZER(periodicRate))
        {
            return d128_divide_tte(principal, d128.d128_fromInt64(numPayments));
        }
        d128 factor = d128_compound_tte(periodicRate, numPayments);   // (1+r)^n
        d128 num = d128_multiply_tte(d128_multiply_tte(principal, periodicRate), factor);
        d128 denom = d128_subtract_tte(factor, FIN_ONE);
        return d128_divide_tte(num, denom);
    }

    // Full amortization schedule -- one `AmortizationRow` per payment period. The
    // final balance is clamped to exactly zero when its magnitude is below half a
    // cent (fixed-payment rounding artifact).
    public static amortizationRow[] d128_amortizationSchedule_tte(d128 principal, d128 periodicRate, int numPayments)
    {
        demand("amortizationSchedule: numPayments exceeds 100000", numPayments <= 100000);
        d128 payment = d128_mortgagePayment_tte(principal, periodicRate, numPayments);
        amortizationRow[] rows = new amortizationRow[Math.Max(0, numPayments)];
        d128 balance = principal;
        int p = 1;
        while (p <= numPayments)
        {
            d128 interest = d128_multiply_tte(balance, periodicRate);
            d128 principalPaid = d128_subtract_tte(payment, interest);
            balance = d128_subtract_tte(balance, principalPaid);
            if (p == numPayments && d128_isLess(D128NonComputational.d128_abs(balance), FIN_HALF_CENT))
            {
                balance = FIN_ZERO;
            }
            rows[p - 1] = new amortizationRow(p, payment, interest, principalPaid, balance);
            p += 1;
        }
        return rows;
    }

    // --- Annuity present / future value ---

    // Present value of an ordinary annuity: PMT * (1 - (1+r)^-n) / r. r = 0 -> PMT * n.
    public static d128 d128_presentValueAnnuity_tte(d128 payment, d128 periodicRate, int numPeriods)
    {
        if (d128.d128_isZER(periodicRate))
        {
            return d128_multiply_tte(payment, d128.d128_fromInt64(numPeriods));
        }
        d128 discount = d128_divide_tte(FIN_ONE, d128_compound_tte(periodicRate, numPeriods));
        d128 oneMinus = d128_subtract_tte(FIN_ONE, discount);
        return d128_divide_tte(d128_multiply_tte(payment, oneMinus), periodicRate);
    }

    // Future value of an ordinary annuity: PMT * ((1+r)^n - 1) / r. r = 0 -> PMT * n.
    public static d128 d128_futureValueAnnuity_tte(d128 payment, d128 periodicRate, int numPeriods)
    {
        if (d128.d128_isZER(periodicRate))
        {
            return d128_multiply_tte(payment, d128.d128_fromInt64(numPeriods));
        }
        d128 growth = d128_subtract_tte(d128_compound_tte(periodicRate, numPeriods), FIN_ONE);
        return d128_divide_tte(d128_multiply_tte(payment, growth), periodicRate);
    }

    // --- Single cash-flow helpers ---

    // Present value of a single future cash flow: FV / (1+r)^n.
    public static d128 d128_presentValue_tte(d128 futureValue, d128 rate, int numPeriods)
    {
        return d128_divide_tte(futureValue, d128_compound_tte(rate, numPeriods));
    }

    // Future value of a single present cash flow: PV * (1+r)^n.
    public static d128 d128_futureValue_tte(d128 presentValue, d128 rate, int numPeriods)
    {
        return d128_multiply_tte(presentValue, d128_compound_tte(rate, numPeriods));
    }

    // Compound annual growth rate: (FV/PV)^(1/n) - 1. PV and FV must be positive.
    public static d128 d128_cagr_tte(d128 presentValue, d128 futureValue, int numPeriods)
    {
        verify("cagr: presentValue must be positive", d128_isGreater(presentValue, FIN_ZERO));
        verify("cagr: futureValue must be positive", d128_isGreater(futureValue, FIN_ZERO));
        d128 ratio = d128_divide_tte(futureValue, presentValue);
        return d128_subtract_tte(d128_rootn_tte(ratio, numPeriods), FIN_ONE);
    }

    // --- NPV / IRR / MIRR ---

    // Net present value of `cashFlows` discounted at `rate`. `cashFlows[0]` is the
    // immediate (t = 0, undiscounted) flow. NPV = sum CF_t / (1+rate)^t.
    public static d128 d128_npv_tte(d128 rate, d128[] cashFlows)
    {
        d128 result = FIN_ZERO;
        int t = 0;
        while (t < cashFlows.Length)
        {
            d128 factor = d128_compound_tte(rate, t);   // (1+rate)^t
            result = d128_add_tte(result, d128_divide_tte(cashFlows[t], factor));
            t += 1;
        }
        return result;
    }

    // Internal rate of return -- the rate making NPV(cashFlows) = 0, via
    // Newton-Raphson with the analytic derivative. Returns NaN if the derivative
    // vanishes or it fails to converge within `maxIter`. Needs >= 2 cash flows.
    public static d128 d128_irr_tte(d128[] cashFlows, d128 guess, d128 tolerance, int maxIter)
    {
        verify("irr: need at least 2 cash flows", cashFlows.Length >= 2);
        d128 rate = guess;
        int iter = 0;
        while (iter < maxIter)
        {
            d128 npvVal = FIN_ZERO;
            d128 npvDeriv = FIN_ZERO;
            d128 divisor = FIN_ONE;
            d128 onePlusR = d128_add_tte(FIN_ONE, rate);
            int t = 0;
            while (t < cashFlows.Length)
            {
                d128 cf = cashFlows[t];
                npvVal = d128_add_tte(npvVal, d128_divide_tte(cf, divisor));
                if (t > 0)
                {
                    // derivative term: -t * CF_t / (divisor * (1+r))
                    d128 cfT = d128_multiply_tte(cf, d128.d128_fromInt64(t));
                    d128 denom = d128_multiply_tte(divisor, onePlusR);
                    npvDeriv = d128_subtract_tte(npvDeriv, d128_divide_tte(cfT, denom));
                }
                divisor = d128_multiply_tte(divisor, onePlusR);
                t += 1;
            }
            if (d128.d128_isZER(npvDeriv))
            {
                return d128.D128_QNAN0;
            }
            d128 step = d128_divide_tte(npvVal, npvDeriv);
            rate = d128_subtract_tte(rate, step);
            if (d128_isLess(D128NonComputational.d128_abs(step), tolerance))
            {
                return rate;
            }
            iter += 1;
        }
        return d128.D128_QNAN0;   // did not converge
    }

    // Modified IRR -- positive flows reinvested at `reinvestRate`, negative flows
    // discounted at `financeRate`: (FV_pos / |PV_neg|)^(1/(n-1)) - 1. Needs at
    // least one negative cash flow.
    public static d128 d128_mirr_tte(d128[] cashFlows, d128 financeRate, d128 reinvestRate)
    {
        int n = cashFlows.Length;
        d128 pvNeg = FIN_ZERO;
        d128 fvPos = FIN_ZERO;
        int t = 0;
        while (t < n)
        {
            d128 cf = cashFlows[t];
            if (d128_isLess(cf, FIN_ZERO))
            {
                pvNeg = d128_add_tte(pvNeg, d128_divide_tte(cf, d128_compound_tte(financeRate, t)));
            }
            else if (d128_isGreater(cf, FIN_ZERO))
            {
                fvPos = d128_add_tte(fvPos, d128_multiply_tte(cf, d128_compound_tte(reinvestRate, n - 1 - t)));
            }
            t += 1;
        }
        verify("mirr: no negative cash flows found", !d128.d128_isZER(pvNeg));
        d128 ratio = d128_divide_tte(fvPos, D128NonComputational.d128_negate(pvNeg));
        return d128_subtract_tte(d128_rootn_tte(ratio, n - 1), FIN_ONE);
    }
}

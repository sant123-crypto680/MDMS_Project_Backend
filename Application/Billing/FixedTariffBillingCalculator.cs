namespace MDMS_PRoject_Backend.Application.Billing;

public sealed class FixedTariffBillingCalculator : IFixedTariffBillingCalculator
{
    public FixedTariffBillingCalculation Calculate(double openingReading, double closingReading, decimal tariffRate)
    {
        if (!double.IsFinite(openingReading) || openingReading < 0)
            throw new ArgumentOutOfRangeException(nameof(openingReading), "Opening reading must be a finite non-negative value.");

        if (!double.IsFinite(closingReading) || closingReading < 0)
            throw new ArgumentOutOfRangeException(nameof(closingReading), "Closing reading must be a finite non-negative value.");

        if (closingReading < openingReading)
            throw new ArgumentException("Closing reading cannot be less than opening reading.", nameof(closingReading));

        if (tariffRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(tariffRate), "Tariff rate must be greater than zero.");

        var consumption = closingReading - openingReading;
        var amount = decimal.Round((decimal)consumption * tariffRate, 2, MidpointRounding.AwayFromZero);

        return new FixedTariffBillingCalculation(openingReading, closingReading, consumption, tariffRate, amount);
    }
}

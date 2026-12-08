namespace MDMS_PRoject_Backend.Application.Billing;

public sealed record FixedTariffBillingCalculation(
    double OpeningReading,
    double ClosingReading,
    double Consumption,
    decimal TariffRate,
    decimal Amount);

public interface IFixedTariffBillingCalculator
{
    FixedTariffBillingCalculation Calculate(double openingReading, double closingReading, decimal tariffRate);
}

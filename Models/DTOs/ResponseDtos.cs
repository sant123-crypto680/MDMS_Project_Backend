namespace MDMS_PRoject_Backend.Models.DTOs;

public class UserSummaryDto
{
    public string Id { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string? ZoneId { get; set; }
    public string? ZoneName { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string Status { get; set; } = string.Empty;
    public int MeterCount { get; set; }
    public string? NotificationPrefs { get; set; }
    public string PreferredLanguage { get; set; } = "en";
    public string Theme { get; set; } = "dark";
    public DateTime JoinedOn { get; set; }
    public DateTime? DeactivatedOn { get; set; }
    public string? AvatarUrl { get; set; }
}

public class ZoneDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Pincode { get; set; }
    public string? Description { get; set; }
    public string? AdminId { get; set; }
    public string? AdminName { get; set; }
    public string Status { get; set; } = string.Empty;
    public int TotalMeters { get; set; }
    public DateTime CreatedAt { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

public class MeterDto
{
    public string Id { get; set; } = string.Empty;
    public string OwnerId { get; set; } = string.Empty;
    public string? OwnerName { get; set; }
    public string ZoneId { get; set; } = string.Empty;
    public string? ZoneName { get; set; }
    public string TariffId { get; set; } = string.Empty;
    public string? TariffCategory { get; set; }
    public string? Address { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public double LastReading { get; set; }
    public DateTime? LastReadingAt { get; set; }
    public DateTime InstalledOn { get; set; }
}

public class BillDayDto
{
    public string Id { get; set; } = string.Empty;
    public string BillId { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public double Reading { get; set; }
    public double Consumption { get; set; }
    public decimal Cost { get; set; }
}

public class PaymentDto
{
    public string Id { get; set; } = string.Empty;
    public string BillId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public decimal AmountPaid { get; set; }
    public string Method { get; set; } = string.Empty;
    public string? TransactionRef { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime PaidOn { get; set; }
}

public class BillDto
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string MeterId { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string? ZoneName { get; set; }
    public string BillingMonth { get; set; } = string.Empty;
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public DateTime GeneratedOn { get; set; }
    public DateTime DueDate { get; set; }
    public double OpeningReading { get; set; }
    public double ClosingReading { get; set; }
    public double Consumption { get; set; }
    public decimal TariffRate { get; set; }
    public double PreviousReading { get; set; }
    public double CurrentReading { get; set; }
    public double TotalUnits { get; set; }
    public decimal EnergyCharge { get; set; }
    public decimal FixedCharge { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? PaidOn { get; set; }
    public List<BillDayDto>? BillDays { get; set; }
    public List<PaymentDto>? Payments { get; set; }
}

public class AlertDto
{
    public string Id { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string? ZoneName { get; set; }
    public string? MeterId { get; set; }
    public string? CustomerId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public double? Consumption { get; set; }
    public double? Threshold { get; set; }
    public DateOnly? PeriodStart { get; set; }
    public DateOnly? PeriodEnd { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLogDto
{
    public string Id { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Resource { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class TariffSlabDto
{
    public string Id { get; set; } = string.Empty;
    public string TariffId { get; set; } = string.Empty;
    public decimal FromUnit { get; set; }
    public decimal? ToUnit { get; set; }
    public decimal RatePerUnit { get; set; }
}

public class TariffDto
{
    public string Id { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal FixedCharge { get; set; }
    public decimal TaxPercent { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public List<TariffSlabDto> Slabs { get; set; } = new();
}

public class MeterReadingDto
{
    public string Id { get; set; } = string.Empty;
    public string MeterId { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string Granularity { get; set; } = string.Empty;
    public double Reading { get; set; }
    public double Consumption { get; set; }
    public string? Note { get; set; }
}

public class ConsumptionSeriesDto
{
    public string Id { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public string ScopeId { get; set; } = string.Empty;
    public string Range { get; set; } = string.Empty;
    public List<string> Labels { get; set; } = new();
    public List<double> Current { get; set; } = new();
    public List<double> Previous { get; set; } = new();
    public double TotalConsumption { get; set; }
    public double AverageConsumption { get; set; }
    public double MaxUsage { get; set; }
    public double MinUsage { get; set; }
}

public class NotificationDto
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ZoneSettingsDto
{
    public string Id { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public double HighConsumptionThreshold { get; set; }
    public double LowConsumptionThreshold { get; set; }
    public double AbnormalReadingFrequency { get; set; }
    public double InactiveMeterHours { get; set; }
    public bool NotifyEmail { get; set; }
    public bool NotifySms { get; set; }
    public bool NotifyInApp { get; set; }
}

public class EnterpriseSettingsDto
{
    public string Id { get; set; } = string.Empty;
    public int DataRetentionDays { get; set; }
    public int AutoLogoutMinutes { get; set; }
    public int AuditLogRetentionDays { get; set; }
    public string TimeZone { get; set; } = "Asia/Kolkata";
    public string DefaultLanguage { get; set; } = "en";
    public string Currency { get; set; } = "INR";
    public string? NotificationDefaults { get; set; }
}

public class UserStatusStatsDto
{
    public string Id { get; set; } = string.Empty;
    public int Year { get; set; }
    public string Group { get; set; } = string.Empty;
    public int ActiveCount { get; set; }
    public int DeactivatedCount { get; set; }
}

public class DevMailMessageDto
{
    public string Id { get; set; } = string.Empty;
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? ActionLink { get; set; }
    public string Category { get; set; } = string.Empty;
    public bool SentViaSmtp { get; set; }
    public DateTime CreatedAt { get; set; }
}

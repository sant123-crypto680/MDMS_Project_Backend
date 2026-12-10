namespace MDMS_PRoject_Backend.Models.DTOs;

// ── ZONES ─────────────────────────────────────────────────────────────────────
public class CreateZoneRequest
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Pincode { get; set; }
    public string? Description { get; set; }
    public string? AdminId { get; set; }
    // Optional inline new Zone Admin creation when creating a zone
    public string? AdminName { get; set; }
    public string? AdminEmail { get; set; }
    public string? AdminPhone { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

public class UpdateZoneRequest
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Pincode { get; set; }
    public string? Description { get; set; }
    public string? AdminId { get; set; }
    public string? Status { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

// ── USERS & CUSTOMERS ─────────────────────────────────────────────────────────
public class CreateUserRequest
{
    public string? Id { get; set; }
    public string Role { get; set; } = "end_user";
    public string? ZoneId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? NotificationPrefs { get; set; }
}

public class UpdateUserRequest
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Role { get; set; }
    public string? ZoneId { get; set; }
    public string? Status { get; set; }
    public string? NotificationPrefs { get; set; }
    public string? PreferredLanguage { get; set; }
    public string? Theme { get; set; }
}

// ── METERS ────────────────────────────────────────────────────────────────────
public class CreateMeterRequest
{
    public string? Id { get; set; }
    public string OwnerId { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string TariffId { get; set; } = "TRF-RES";
    public string? Address { get; set; }
    public bool IsPrimary { get; set; } = false;
    public double LastReading { get; set; } = 0;
}

public class UpdateMeterRequest
{
    public string? Id { get; set; }
    public string OwnerId { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string TariffId { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Status { get; set; }
    public bool IsPrimary { get; set; }
    public double LastReading { get; set; }
}

// ── SETTINGS & PREFERENCES ────────────────────────────────────────────────────
public class UpdateProfileSettingsRequest
{
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? NotificationPrefs { get; set; }
    public string? PreferredLanguage { get; set; }
    public string? Theme { get; set; }
}

public class UpdateZoneSettingsRequest
{
    public string? ZoneId { get; set; }
    public double HighConsumptionThreshold { get; set; }
    public double LowConsumptionThreshold { get; set; }
    public double AbnormalReadingFrequency { get; set; }
    public double InactiveMeterHours { get; set; }
    public bool NotifyEmail { get; set; }
    public bool NotifySms { get; set; }
    public bool NotifyInApp { get; set; }
}

public class UpdateEnterpriseSettingsRequest
{
    public int DataRetentionDays { get; set; }
    public int AutoLogoutMinutes { get; set; }
    public int AuditLogRetentionDays { get; set; }
    public string TimeZone { get; set; } = "Asia/Kolkata";
    public string DefaultLanguage { get; set; } = "en";
    public string Currency { get; set; } = "INR";
    public string? NotificationDefaults { get; set; }
}

// ── ALERTS ────────────────────────────────────────────────────────────────────
public class CreateAlertRequest
{
    public string? Id { get; set; }
    public string ZoneId { get; set; } = string.Empty;
    public string? MeterId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Severity { get; set; } = "Warning";
    public string Status { get; set; } = "Pending";
    public string Message { get; set; } = string.Empty;
}

public class UpdateAlertRequest
{
    public string? Id { get; set; }
    public string? ZoneId { get; set; }
    public string? MeterId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Severity { get; set; } = "Warning";
    public string Status { get; set; } = "Pending";
    public string Message { get; set; } = string.Empty;
}

// ── NOTIFICATIONS ─────────────────────────────────────────────────────────────
public class CreateNotificationRequest
{
    public string? Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Type { get; set; } = "maintenance";
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

// ── BILLS, BILL DAYS & PAYMENTS (Enterprise seeded/admin maintenance) ─────────
public class CreateBillRequest
{
    public string? Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string MeterId { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string BillingMonth { get; set; } = string.Empty;
    public DateTime DueDate { get; set; }
    public double PreviousReading { get; set; }
    public double CurrentReading { get; set; }
    public double TotalUnits { get; set; }
    public decimal EnergyCharge { get; set; }
    public decimal FixedCharge { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime? PaidOn { get; set; }
}

public class UpdateBillRequest : CreateBillRequest
{
}

public class CreateBillDayRequest
{
    public string? Id { get; set; }
    public string BillId { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public double Reading { get; set; }
    public double Consumption { get; set; }
    public decimal Cost { get; set; }
}

public class CreatePaymentRequest
{
    public string? Id { get; set; }
    public string BillId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public decimal AmountPaid { get; set; }
    public string Method { get; set; } = "UPI";
    public string? TransactionRef { get; set; }
    public string Status { get; set; } = "Success";
    public DateTime? PaidOn { get; set; }
}

// ── TARIFFS, METER READINGS & CONSUMPTION SERIES ──────────────────────────────
public class CreateTariffRequest
{
    public string? Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public decimal FixedCharge { get; set; }
    public decimal TaxPercent { get; set; }
    public DateTime? EffectiveFrom { get; set; }
}

public class CreateTariffSlabRequest
{
    public string? Id { get; set; }
    public string TariffId { get; set; } = string.Empty;
    public decimal FromUnit { get; set; }
    public decimal? ToUnit { get; set; }
    public decimal RatePerUnit { get; set; }
}

public class CreateMeterReadingRequest
{
    public string? Id { get; set; }
    public string MeterId { get; set; } = string.Empty;
    public DateTime? Timestamp { get; set; }
    public string Granularity { get; set; } = "hourly";
    public double Reading { get; set; }
    public double Consumption { get; set; }
    public string? Note { get; set; }
}

public class CreateConsumptionSeriesRequest
{
    public string? Id { get; set; }
    public string Scope { get; set; } = "user";
    public string ScopeId { get; set; } = string.Empty;
    public string Range { get; set; } = "month";
    public List<string> Labels { get; set; } = new();
    public List<double> Current { get; set; } = new();
    public List<double> Previous { get; set; } = new();
    public double TotalConsumption { get; set; }
    public double AverageConsumption { get; set; }
    public double MaxUsage { get; set; }
    public double MinUsage { get; set; }
}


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

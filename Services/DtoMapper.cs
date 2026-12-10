using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

/// <summary>
/// Centralized entity-to-DTO projections so controllers never expose EF entities directly.
/// </summary>
public static class DtoMapper
{
    public static UserSummaryDto ToDto(this User u) => new()
    {
        Id = u.Id,
        Role = u.Role,
        ZoneId = u.ZoneId,
        ZoneName = u.ZoneName ?? u.Zone?.Name,
        Name = u.Name,
        Email = u.Email,
        Phone = u.Phone,
        Address = u.Address,
        Status = u.Status,
        MeterCount = u.MeterCount,
        NotificationPrefs = u.NotificationPrefs,
        PreferredLanguage = u.PreferredLanguage,
        Theme = u.Theme,
        JoinedOn = u.JoinedOn,
        DeactivatedOn = u.DeactivatedOn,
        AvatarUrl = u.AvatarUrl
    };

    public static ZoneDto ToDto(this Zone z) => new()
    {
        Id = z.Id,
        Name = z.Name,
        Location = z.Location,
        Pincode = z.Pincode,
        Description = z.Description,
        AdminId = z.AdminId,
        AdminName = z.AdminName ?? z.Admin?.Name,
        Status = z.Status,
        TotalMeters = z.TotalMeters,
        CreatedAt = z.CreatedAt,
        Latitude = z.Latitude,
        Longitude = z.Longitude
    };

    public static MeterDto ToDto(this Meter m) => new()
    {
        Id = m.Id,
        OwnerId = m.OwnerId,
        OwnerName = m.OwnerName ?? m.Owner?.Name,
        ZoneId = m.ZoneId,
        ZoneName = m.ZoneName ?? m.Zone?.Name,
        TariffId = m.TariffId,
        TariffCategory = m.TariffCategory ?? m.Tariff?.Category,
        Address = m.Address,
        Status = m.Status,
        IsPrimary = m.IsPrimary,
        LastReading = m.LastReading,
        LastReadingAt = m.LastReadingAt,
        InstalledOn = m.InstalledOn
    };

    public static BillDayDto ToDto(this BillDay d) => new()
    {
        Id = d.Id,
        BillId = d.BillId,
        Date = d.Date,
        Reading = d.Reading,
        Consumption = d.Consumption,
        Cost = d.Cost
    };

    public static PaymentDto ToDto(this Payment p) => new()
    {
        Id = p.Id,
        BillId = p.BillId,
        UserId = p.UserId,
        UserName = p.User?.Name,
        AmountPaid = p.AmountPaid,
        Method = p.Method,
        TransactionRef = p.TransactionRef,
        Status = p.Status,
        PaidOn = p.PaidOn
    };

    public static BillDto ToDto(this Bill b, bool includeChildren = false) => new()
    {
        Id = b.Id,
        UserId = b.UserId,
        UserName = b.User?.Name,
        MeterId = b.MeterId,
        ZoneId = b.ZoneId,
        ZoneName = b.Zone?.Name,
        BillingMonth = b.BillingMonth,
        PeriodStart = b.PeriodStart,
        PeriodEnd = b.PeriodEnd,
        GeneratedOn = b.GeneratedOn,
        DueDate = b.DueDate,
        OpeningReading = b.OpeningReading,
        ClosingReading = b.ClosingReading,
        Consumption = b.Consumption,
        TariffRate = b.TariffRate,
        PreviousReading = b.PreviousReading,
        CurrentReading = b.CurrentReading,
        TotalUnits = b.TotalUnits,
        EnergyCharge = b.EnergyCharge,
        FixedCharge = b.FixedCharge,
        TaxAmount = b.TaxAmount,
        Amount = b.Amount,
        Status = b.Status,
        PaidOn = b.PaidOn,
        BillDays = includeChildren ? b.BillDays.OrderBy(d => d.Date).Select(d => d.ToDto()).ToList() : null,
        Payments = includeChildren ? b.Payments.OrderByDescending(p => p.PaidOn).Select(p => p.ToDto()).ToList() : null
    };

    public static AlertDto ToDto(this Alert a) => new()
    {
        Id = a.Id,
        ZoneId = a.ZoneId,
        ZoneName = a.ZoneName ?? a.Zone?.Name,
        MeterId = a.MeterId,
        CustomerId = a.CustomerId,
        Type = a.Type,
        Severity = a.Severity,
        Status = a.Status,
        Message = a.Message,
        Consumption = a.Consumption,
        Threshold = a.Threshold,
        PeriodStart = a.PeriodStart,
        PeriodEnd = a.PeriodEnd,
        CreatedAt = a.CreatedAt
    };

    public static AuditLogDto ToDto(this AuditLog l) => new()
    {
        Id = l.Id,
        Timestamp = l.Timestamp,
        UserId = l.UserId,
        UserName = l.UserName,
        Action = l.Action,
        Resource = l.Resource,
        Status = l.Status
    };

    public static TariffSlabDto ToDto(this TariffSlab s) => new()
    {
        Id = s.Id,
        TariffId = s.TariffId,
        FromUnit = s.FromUnit,
        ToUnit = s.ToUnit,
        RatePerUnit = s.RatePerUnit
    };

    public static TariffDto ToDto(this Tariff t) => new()
    {
        Id = t.Id,
        Category = t.Category,
        FixedCharge = t.FixedCharge,
        TaxPercent = t.TaxPercent,
        EffectiveFrom = t.EffectiveFrom,
        Slabs = t.Slabs.OrderBy(s => s.FromUnit).Select(s => s.ToDto()).ToList()
    };

    public static MeterReadingDto ToDto(this MeterReading r) => new()
    {
        Id = r.Id,
        MeterId = r.MeterId,
        Timestamp = r.Timestamp,
        Granularity = r.Granularity,
        Reading = r.Reading,
        Consumption = r.Consumption,
        Note = r.Note
    };

    public static ConsumptionSeriesDto ToDto(this ConsumptionSeries c) => new()
    {
        Id = c.Id,
        Scope = c.Scope,
        ScopeId = c.ScopeId,
        Range = c.Range,
        Labels = c.Labels,
        Current = c.Current,
        Previous = c.Previous,
        TotalConsumption = c.TotalConsumption,
        AverageConsumption = c.AverageConsumption,
        MaxUsage = c.MaxUsage,
        MinUsage = c.MinUsage
    };

    public static NotificationDto ToDto(this Notification n) => new()
    {
        Id = n.Id,
        UserId = n.UserId,
        Type = n.Type,
        Title = n.Title,
        Message = n.Message,
        IsRead = n.IsRead,
        CreatedAt = n.CreatedAt
    };

    public static ZoneSettingsDto ToDto(this ZoneSettings s) => new()
    {
        Id = s.Id,
        ZoneId = s.ZoneId,
        HighConsumptionThreshold = s.HighConsumptionThreshold,
        LowConsumptionThreshold = s.LowConsumptionThreshold,
        AbnormalReadingFrequency = s.AbnormalReadingFrequency,
        InactiveMeterHours = s.InactiveMeterHours,
        NotifyEmail = s.NotifyEmail,
        NotifySms = s.NotifySms,
        NotifyInApp = s.NotifyInApp
    };

    public static EnterpriseSettingsDto ToDto(this EnterpriseSettings e) => new()
    {
        Id = e.Id,
        DataRetentionDays = e.DataRetentionDays,
        AutoLogoutMinutes = e.AutoLogoutMinutes,
        AuditLogRetentionDays = e.AuditLogRetentionDays,
        TimeZone = e.TimeZone,
        DefaultLanguage = e.DefaultLanguage,
        Currency = e.Currency,
        NotificationDefaults = e.NotificationDefaults
    };

    public static DevMailMessageDto ToDto(this DevMailMessage m) => new()
    {
        Id = m.Id,
        ToEmail = m.ToEmail,
        Subject = m.Subject,
        Body = m.Body,
        ActionLink = m.ActionLink,
        Category = m.Category,
        SentViaSmtp = m.SentViaSmtp,
        CreatedAt = m.CreatedAt
    };
}

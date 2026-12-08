namespace MDMS_PRoject_Backend.Models;

public class MeterCommand
{
    public string Id { get; set; } = string.Empty;
    public string RequestId { get; set; } = string.Empty;
    public string MeterId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Status { get; set; } = MeterCommandStatuses.Pending;
    public string? Result { get; set; }
    public string? Error { get; set; }
    public int AttemptCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? QueuedAt { get; set; }
    public DateTime? ProcessingAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public BulkCommandRequest? Request { get; set; }
}

public static class MeterCommandTypes
{
    public const string Ping = "Ping";
    public const string LatestReading = "LatestReading";
}

public static class MeterCommandStatuses
{
    public const string Pending = "Pending";
    public const string Queued = "Queued";
    public const string Processing = "Processing";
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";

    public static readonly string[] All =
    [
        Pending,
        Queued,
        Processing,
        Succeeded,
        Failed
    ];
}

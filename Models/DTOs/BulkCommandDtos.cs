namespace MDMS_PRoject_Backend.Models.DTOs;

public class CreateBulkCommandRequest
{
    public string? Type { get; set; }
    public List<string?>? MeterIds { get; set; }
}

public class BulkCommandRequestSummaryDto
{
    public string RequestId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string RequestedByUserId { get; set; } = string.Empty;
    public string? ZoneId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int TotalCommands { get; set; }
    public Dictionary<string, int> StatusCounts { get; set; } = new();
}

public class MeterCommandDto
{
    public string Id { get; set; } = string.Empty;
    public string RequestId { get; set; } = string.Empty;
    public string MeterId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Result { get; set; }
    public string? Error { get; set; }
    public int AttemptCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? QueuedAt { get; set; }
    public DateTime? ProcessingAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

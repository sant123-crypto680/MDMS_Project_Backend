namespace MDMS_PRoject_Backend.Models;

public class BulkCommandRequest
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string RequestedByUserId { get; set; } = string.Empty;
    public string? ZoneId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MeterCommand> Commands { get; set; } = new List<MeterCommand>();
}

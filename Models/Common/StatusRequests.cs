namespace MDMS_PRoject_Backend.Models.Common;

// PHASE 2: Request body for PATCH .../status endpoints (soft activate/deactivate)
public class StatusUpdateRequest
{
    public string Status { get; set; } = "Active"; // "Active" or "Deactivated"
}

// PHASE 2: Request body for bulk deactivation endpoints
public class BulkIdsRequest
{
    public List<string> Ids { get; set; } = new();
}

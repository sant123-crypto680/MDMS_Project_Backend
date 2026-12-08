using System.ComponentModel.DataAnnotations;

namespace MDMS_PRoject_Backend.Models.DTOs;

/// <summary>Requests a bill for one meter and one calendar month in YYYY-MM format.</summary>
public sealed record GenerateBillRequest
{
    /// <summary>The meter identifier to bill.</summary>
    [Required]
    public required string MeterId { get; init; }

    /// <summary>The calendar month to bill, formatted as YYYY-MM.</summary>
    [Required]
    [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$", ErrorMessage = "BillingMonth must use YYYY-MM format.")]
    public required string BillingMonth { get; init; }
}

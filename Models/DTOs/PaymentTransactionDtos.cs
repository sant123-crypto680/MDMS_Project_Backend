using System.ComponentModel.DataAnnotations;

namespace MDMS_PRoject_Backend.Models.DTOs;

/// <summary>Requests a simulated payment using a method label and demo outcome.</summary>
public sealed record MockPaymentRequest
{
    /// <summary>Payment method label: UPI, Card, or NetBanking. No payment credentials are accepted.</summary>
    [Required]
    public required string Method { get; init; }

    /// <summary>True simulates a successful payment; false simulates a failure.</summary>
    public required bool SimulateSuccess { get; init; }
}

/// <summary>Represents a recorded mock payment attempt for a bill.</summary>
public sealed record PaymentTransactionResponse(
    string Id,
    string BillId,
    string Reference,
    decimal Amount,
    string Method,
    string Status,
    DateTime Timestamp);

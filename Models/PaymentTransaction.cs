namespace MDMS_PRoject_Backend.Models;

public class PaymentTransaction
{
    public string Id { get; set; } = string.Empty;
    public string BillId { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }

    public Bill? Bill { get; set; }
}

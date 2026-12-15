namespace PaymentModule.Client.Models;

public class PaymentModel
{
    public ulong Id { get; set; }
    public uint ResidentId { get; set; }
    public ulong? ChargeId { get; set; }
    public decimal Amount { get; set; }
    public string? ServiceRecipient { get; set; }
    public string? PaymentPurpose { get; set; }
    public string? ReceiptNumber { get; set; }
    public string? ReceiptUrl { get; set; }
    public bool IsVerified { get; set; }
    public string? VerifiedByUserId { get; set; }
    public string? VerifiedByName { get; set; }
}
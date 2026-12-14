namespace PaymentModule.Client.Models;

public class ChargeModel
{
    public ulong Id { get; set; }
    public uint ResidentId { get; set; }
    public uint TariffId { get; set; }
    public string PeriodStart { get; set; } = string.Empty;
    public string PeriodEnd { get; set; } = string.Empty;
    public ushort? DaysCount { get; set; }
    public decimal RentAmount { get; set; }
    public decimal UtilitiesAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string DueDate { get; set; } = string.Empty;
    public string? CreatedByUserId { get; set; }
}

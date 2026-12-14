namespace PaymentModule.Client.Models;

public class TariffModel
{
    public uint Id { get; set; }
    public string ResidentType { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string BillingUnit { get; set; } = string.Empty;
    public decimal RentAmount { get; set; }
    public decimal UtilitiesAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public bool IsFree { get; set; }
    public string ValidFrom { get; set; } = string.Empty;
    public string? Note { get; set; }
}

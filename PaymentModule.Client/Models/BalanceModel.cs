namespace PaymentModule.Client.Models;

public class BalanceModel
{
    public uint ResidentId { get; set; }
    public string? IdUser { get; set; }
    public string? FullName { get; set; }
    public string? GroupName { get; set; }
    public uint TariffId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public decimal TotalCharged { get; set; }
    public decimal TotalPaidVerified { get; set; }
    public decimal Balance { get; set; }
}
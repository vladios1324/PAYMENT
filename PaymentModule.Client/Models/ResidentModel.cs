namespace PaymentModule.Client.Models;

public class ResidentModel
{
    public uint Id { get; set; }
    public string? IdUser { get; set; }
    public string? FullName { get; set; }
    public string? GroupName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public uint TariffId { get; set; }
    public string TariffName { get; set; } = string.Empty;
    public decimal TariffTotal { get; set; }
    public string? BenefitDoc { get; set; }

    public string DisplayLabel
    {
        get
        {
            var name = !string.IsNullOrWhiteSpace(FullName) ? FullName : $"Жилец {Id}";
            var group = !string.IsNullOrWhiteSpace(GroupName) ? $" ({GroupName})" : string.Empty;
            return $"{name}{group} — {TariffName}";
        }
    }
}
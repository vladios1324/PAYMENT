namespace PaymentModule.Client.Models;

public class ResidentModel
{
    public uint Id { get; set; }
    public string? IdUser { get; set; }
    public string? FullName { get; set; }
    public uint TariffId { get; set; }
    public string TariffName { get; set; } = string.Empty;
    public decimal TariffTotal { get; set; }
    public string? BenefitDoc { get; set; }

    public string DisplayLabel => !string.IsNullOrWhiteSpace(FullName)
        ? $"{FullName} — {TariffName}"
        : $"Жилец {Id} — {TariffName}";
}
using System.Windows.Controls;
using System.Windows.Media;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class ResidentItem : UserControl
{
    public ResidentItem(ResidentModel resident, string residentLabel)
    {
        InitializeComponent();

        var groupPart = !string.IsNullOrWhiteSpace(resident.GroupName) ? $" — группа {resident.GroupName}" : string.Empty;
        var statusPart = resident.IsActive ? string.Empty : " [Выселен]";
        TitleText.Text = $"{residentLabel}{groupPart}{statusPart}";
        if (!resident.IsActive)
            TitleText.Foreground = (Brush)FindResource("TextSecondary");

        TariffText.Text = $"Тариф: {resident.TariffName}";

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(resident.Phone)) parts.Add($"Тел.: {resident.Phone}");
        if (!string.IsNullOrWhiteSpace(resident.Email)) parts.Add($"Почта: {resident.Email}");
        parts.Add($"Льгота: {(string.IsNullOrWhiteSpace(resident.BenefitDoc) ? "не указана" : resident.BenefitDoc)}");

        ExtraText.Text = string.Join(" | ", parts);
        AmountText.Text = $"{resident.TariffTotal:N2} ₽";
    }

    public ResidentItem(BalanceModel debtor)
    {
        InitializeComponent();

        var displayName = !string.IsNullOrWhiteSpace(debtor.FullName)
            ? debtor.FullName
            : (!string.IsNullOrWhiteSpace(debtor.IdUser) ? debtor.IdUser : $"Жилец {debtor.ResidentId}");
        var groupPart = !string.IsNullOrWhiteSpace(debtor.GroupName) ? $" — группа {debtor.GroupName}" : string.Empty;

        TitleText.Text = $"{displayName}{groupPart}";
        TariffText.Text = $"Тариф: {debtor.CategoryName}";
        ExtraText.Text = $"Начислено: {debtor.TotalCharged:N2} ₽ | Оплачено: {debtor.TotalPaidVerified:N2} ₽";
        AmountText.Text = $"Долг: {debtor.Balance:N2} ₽";
        AmountText.Foreground = (Brush)FindResource("DangerBrush");
    }
}
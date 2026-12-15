using System.Windows.Controls;
using System.Windows.Media;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class ResidentItem : UserControl
{
    public ResidentItem(ResidentModel resident, string residentLabel)
    {
        InitializeComponent();
        TitleText.Text = residentLabel;
        TariffText.Text = $"Тариф: {resident.TariffName}";
        ExtraText.Text = $"Документ льготы: {(string.IsNullOrWhiteSpace(resident.BenefitDoc) ? "не указан" : resident.BenefitDoc)}";
        AmountText.Text = $"{resident.TariffTotal:N2} ₽";
    }

    public ResidentItem(BalanceModel debtor)
    {
        InitializeComponent();
        var displayName = !string.IsNullOrWhiteSpace(debtor.FullName)
            ? debtor.FullName
            : (!string.IsNullOrWhiteSpace(debtor.IdUser) ? debtor.IdUser : $"Жилец {debtor.ResidentId}");

        TitleText.Text = $"{displayName} (карта {debtor.ResidentId})";
        TariffText.Text = $"Тариф: {debtor.CategoryName}";
        ExtraText.Text = $"Начислено: {debtor.TotalCharged:N2} ₽ | Оплачено: {debtor.TotalPaidVerified:N2} ₽";
        AmountText.Text = $"Долг: {debtor.Balance:N2} ₽";
        AmountText.Foreground = (Brush)FindResource("DangerBrush");
    }
}
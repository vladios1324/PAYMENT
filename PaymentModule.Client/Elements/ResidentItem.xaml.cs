using System.Windows.Controls;
using System.Windows.Media;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class ResidentItem : UserControl
{
    public ResidentItem(ResidentModel resident)
    {
        InitializeComponent();
        TitleText.Text = $"Жилец #{resident.Id}";
        TariffText.Text = $"Тариф: {resident.TariffName}";
        ExtraText.Text = $"Документ льготы: {(string.IsNullOrWhiteSpace(resident.BenefitDoc) ? "—" : resident.BenefitDoc)}";
        AmountText.Text = $"{resident.TariffTotal:N2} ₽";
    }

    public ResidentItem(BalanceModel debtor)
    {
        InitializeComponent();
        TitleText.Text = $"Жилец #{debtor.ResidentId} ({debtor.IdUser ?? "без аккаунта"})";
        TariffText.Text = $"Тариф: {debtor.CategoryName}";
        ExtraText.Text = $"Начислено: {debtor.TotalCharged:N2} ₽ | Оплачено: {debtor.TotalPaidVerified:N2} ₽";
        AmountText.Text = $"Долг: {debtor.Balance:N2} ₽";
        AmountText.Foreground = (Brush)FindResource("DangerBrush");
    }
}

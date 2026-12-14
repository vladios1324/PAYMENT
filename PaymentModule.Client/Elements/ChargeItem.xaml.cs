using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class ChargeItem : UserControl
{
    private readonly ChargeModel _charge;
    private readonly Func<Task> _onChanged;

    public ChargeItem(ChargeModel charge, bool canDelete, Func<Task> onChanged)
    {
        InitializeComponent();
        _charge = charge;
        _onChanged = onChanged;

        TitleText.Text = $"Счет #{charge.Id} — Жилец #{charge.ResidentId} (Тариф #{charge.TariffId})";
        PeriodText.Text = $"Период: {charge.PeriodStart} — {charge.PeriodEnd} | Дней: {charge.DaysCount ?? 0} | Оплатить до: {charge.DueDate}";
        AmountsText.Text = $"Наём: {charge.RentAmount:N2} ₽ | Коммунальные: {charge.UtilitiesAmount:N2} ₽";
        TotalText.Text = $"{charge.TotalAmount:N2} ₽";
        DeleteBtn.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ChargeContext.DeleteAsync(_charge.Id);
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

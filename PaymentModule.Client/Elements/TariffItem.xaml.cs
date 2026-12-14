using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class TariffItem : UserControl
{
    private readonly TariffModel _tariff;
    private readonly Func<Task> _onChanged;

    public TariffItem(TariffModel tariff, bool canManage, Func<Task> onChanged)
    {
        InitializeComponent();
        _tariff = tariff;
        _onChanged = onChanged;

        TitleText.Text = $"#{tariff.Id} — {tariff.CategoryName}";
        MetaText.Text = $"Тип: {tariff.ResidentType} | Ед.: {tariff.BillingUnit} | Наём: {tariff.RentAmount:N2} ₽ | Коммун.: {tariff.UtilitiesAmount:N2} ₽";
        PriceText.Text = tariff.IsFree ? "Бесплатно" : $"{tariff.TotalAmount:N2} ₽";
        DeleteBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await TariffContext.DeleteAsync(_tariff.Id);
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

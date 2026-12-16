using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class TariffItem : UserControl
{
    private readonly TariffModel _tariff;
    private readonly Func<Task> _onChanged;
    private readonly Action _onSelectionChanged;

    public uint TariffId => _tariff.Id;

    public bool IsSelected
    {
        get => SelectCheck.IsChecked == true;
        set => SelectCheck.IsChecked = value;
    }

    public TariffItem(TariffModel tariff, bool canManage, Func<Task> onChanged, Action onSelectionChanged)
    {
        InitializeComponent();
        _tariff = tariff;
        _onChanged = onChanged;
        _onSelectionChanged = onSelectionChanged;

        var typeLabel = tariff.ResidentType switch
        {
            "full_time" => "Очное обучение",
            "part_time" => "Заочное обучение",
            "external" => "Стороннее лицо",
            _ => tariff.ResidentType
        };

        var unitLabel = tariff.BillingUnit == "day" ? "в сутки" : "в месяц";

        TitleText.Text = tariff.CategoryName;
        MetaText.Text = $"Категория: {typeLabel} | Расчет: {unitLabel} | Наём: {tariff.RentAmount:N2} ₽ | Коммунальные: {tariff.UtilitiesAmount:N2} ₽";
        PriceText.Text = tariff.IsFree ? "Бесплатно" : $"{tariff.TotalAmount:N2} ₽";

        SelectCheck.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        DeleteBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCheck_Click(object sender, RoutedEventArgs e)
    {
        _onSelectionChanged();
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await TariffContext.DeleteAsync(_tariff.Id);
            App.Log($"Удален тариф #{_tariff.Id} «{_tariff.CategoryName}»");
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
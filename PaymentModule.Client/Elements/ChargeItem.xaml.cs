using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class ChargeItem : UserControl
{
    private readonly ChargeModel _charge;
    private readonly Func<Task> _onChanged;
    private readonly Action _onSelectionChanged;

    public ulong ChargeId => _charge.Id;

    public bool IsSelected
    {
        get => SelectCheck.IsChecked == true;
        set => SelectCheck.IsChecked = value;
    }

    public ChargeItem(ChargeModel charge, string residentLabel, string tariffName, bool canDelete, Func<Task> onChanged, Action onSelectionChanged)
    {
        InitializeComponent();
        _charge = charge;
        _onChanged = onChanged;
        _onSelectionChanged = onSelectionChanged;

        TitleText.Text = $"{residentLabel} — {tariffName}";
        PeriodText.Text = $"Период: {charge.PeriodStart} — {charge.PeriodEnd} | Дней: {charge.DaysCount ?? 0} | Оплатить до: {charge.DueDate}";
        AmountsText.Text = $"Наём: {charge.RentAmount:N2} ₽ | Коммунальные услуги: {charge.UtilitiesAmount:N2} ₽";
        TotalText.Text = $"{charge.TotalAmount:N2} ₽";

        SelectCheck.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
        DeleteBtn.Visibility = canDelete ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCheck_Click(object sender, RoutedEventArgs e)
    {
        _onSelectionChanged();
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
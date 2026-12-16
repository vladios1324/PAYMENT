using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class AddTariffPage : Page
{
    public AddTariffPage()
    {
        InitializeComponent();
    }

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var category = CategoryBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(category))
        {
            MessageBox.Show("Введите название категории.");
            return;
        }

        var rentStr = RentBox.Text.Trim().Replace(',', '.');
        var utilStr = UtilitiesBox.Text.Trim().Replace(',', '.');
        if (!decimal.TryParse(rentStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var rent) ||
            !decimal.TryParse(utilStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var utilities))
        {
            MessageBox.Show("Укажите корректные суммы.");
            return;
        }

        var residentType = (TypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "full_time";
        var billingUnit = (UnitCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "month";

        try
        {
            await TariffContext.CreateAsync(residentType, category, billingUnit, rent, utilities, NoteBox.Text.Trim());
            App.Log($"Создан тариф «{category}» ({residentType}, {billingUnit}, {rent + utilities:F2} руб.)");
            MainWindow.Instance.OpenPage(new MainPage("Tariffs"));
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка создания тарифа: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Tariffs"));
    }
}
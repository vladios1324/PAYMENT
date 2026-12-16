using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class AddChargePage : Page
{
    public AddChargePage()
    {
        InitializeComponent();
        var today = DateTime.Today;
        StartBox.Text = new DateTime(today.Year, today.Month, 1).ToString("yyyy-MM-dd");
        EndBox.Text = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month)).ToString("yyyy-MM-dd");
        DueBox.Text = new DateTime(today.Year, today.Month, 25).ToString("yyyy-MM-dd");
        Loaded += async (_, _) => await LoadLookupsAsync();
    }

    private async Task LoadLookupsAsync()
    {
        try
        {
            var residents = await ResidentContext.GetAllAsync();
            ResidentCombo.ItemsSource = residents;
            if (residents.Count > 0)
                ResidentCombo.SelectedIndex = 0;

            var tariffs = await TariffContext.GetAllAsync();
            TariffCombo.ItemsSource = tariffs;
            if (tariffs.Count > 0)
                TariffCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ResidentCombo.SelectedValue is not uint residentId || TariffCombo.SelectedValue is not uint tariffId)
        {
            MessageBox.Show("Выберите жильца и тариф.");
            return;
        }

        try
        {
            await ChargeContext.CreateAsync(residentId, tariffId, StartBox.Text.Trim(), EndBox.Text.Trim(), DueBox.Text.Trim());
            App.Log($"Создано начисление для жильца #{residentId} (тариф #{tariffId}, период {StartBox.Text.Trim()} - {EndBox.Text.Trim()})");
            MainWindow.Instance.OpenPage(new MainPage("Charges"));
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка создания начисления: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Charges"));
    }
}

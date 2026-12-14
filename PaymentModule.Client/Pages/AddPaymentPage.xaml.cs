using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Pages;

public partial class AddPaymentPage : Page
{
    public AddPaymentPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadResidentsAsync();
    }

    private async Task LoadResidentsAsync()
    {
        var user = ApiContext.CurrentUser;
        if (user?.Role == "student" && user.ResidentId is uint ownId)
        {
            ResidentCombo.ItemsSource = new List<ResidentModel>
            {
                new() { Id = ownId, TariffName = user.FullName ?? user.IdUser }
            };
            ResidentCombo.SelectedValue = ownId;
            ResidentCombo.IsEnabled = false;
            return;
        }

        try
        {
            var residents = await ResidentContext.GetAllAsync();
            ResidentCombo.ItemsSource = residents;
            if (residents.Count > 0)
                ResidentCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ResidentCombo.SelectedValue is not uint residentId)
        {
            MessageBox.Show("Выберите жильца.");
            return;
        }

        var rawAmount = AmountBox.Text.Trim().Replace(',', '.');
        if (!decimal.TryParse(rawAmount, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            MessageBox.Show("Укажите корректную сумму.");
            return;
        }

        try
        {
            await PaymentContext.CreateAsync(
                residentId,
                null,
                amount,
                RecipientBox.Text.Trim(),
                PurposeBox.Text.Trim(),
                ReceiptNumberBox.Text.Trim(),
                ReceiptUrlBox.Text.Trim());

            MainWindow.Instance.OpenPage(new MainPage("Payments"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Payments"));
    }
}
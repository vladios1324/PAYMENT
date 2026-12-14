using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class AddPaymentPage : Page
{
    public AddPaymentPage()
    {
        InitializeComponent();
        var user = ApiContext.CurrentUser;
        if (user?.ResidentId is uint rid)
        {
            ResidentIdBox.Text = rid.ToString();
            if (user.Role == "student")
                ResidentIdBox.IsReadOnly = true;
        }
    }

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!uint.TryParse(ResidentIdBox.Text.Trim(), out var residentId))
        {
            MessageBox.Show("Укажите корректный ID жильца.");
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

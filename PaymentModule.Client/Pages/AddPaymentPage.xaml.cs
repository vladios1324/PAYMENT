using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class AddPaymentPage : Page
{
    private string? _selectedFilePath;

    public AddPaymentPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadResidentsAsync();
    }

    private async Task LoadResidentsAsync()
    {
        var user = ApiContext.CurrentUser;
        if (user?.Role == "student")
        {
            ResidentPanel.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var residents = await MainWindow.Instance.RunWithLoadingAsync(
                () => ResidentContext.GetAllAsync(),
                "Загрузка списка жильцов...");

            ResidentCombo.ItemsSource = residents;
            if (residents.Count > 0)
                ResidentCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PickFileBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите файл чека (PDF или фото)",
            Filter = "Файлы чеков (*.pdf;*.jpg;*.jpeg;*.png;*.webp)|*.pdf;*.jpg;*.jpeg;*.png;*.webp|Все файлы (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            _selectedFilePath = dialog.FileName;
            SelectedFileText.Text = Path.GetFileName(_selectedFilePath);
            App.Log($"Выбран файл чека: {Path.GetFileName(_selectedFilePath)}");
            ClearFileBtn.Visibility = Visibility.Visible;
        }
    }

    private void ClearFileBtn_Click(object sender, RoutedEventArgs e)
    {
        _selectedFilePath = null;
        SelectedFileText.Text = "Файл не выбран";
        ClearFileBtn.Visibility = Visibility.Collapsed;
    }

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        var user = ApiContext.CurrentUser;
        uint? residentId = null;

        if (user?.Role != "student")
        {
            if (ResidentCombo.SelectedValue is not uint selectedId)
            {
                MessageBox.Show("Выберите жильца.");
                return;
            }
            residentId = selectedId;
        }

        if (string.IsNullOrWhiteSpace(_selectedFilePath))
        {
            MessageBox.Show("Выберите файл чека (PDF или фото).");
            return;
        }

        try
        {
            var payment = await MainWindow.Instance.RunWithLoadingAsync(
                () => PaymentContext.SubmitReceiptAsync(residentId, _selectedFilePath),
                "GigaChat распознаёт чек...");

            App.Log($"Чек распознан (GigaChat) и отправлен: сумма {payment.Amount:F2} руб., номер {payment.ReceiptNumber ?? "не указан"}");
            MessageBox.Show(
                $"Чек успешно распознан и отправлен на проверку бухгалтеру!\n\n" +
                $"Сумма: {payment.Amount:N2} ₽\n" +
                $"Получатель услуги: {payment.ServiceRecipient ?? "не указан"}\n" +
                $"Назначение: {payment.PaymentPurpose ?? "не указано"}\n" +
                $"Номер чека: {payment.ReceiptNumber ?? "не указан"}",
                "Чек распознан (GigaChat)",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            MainWindow.Instance.OpenPage(new MainPage("Payments"));
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка распознавания чека: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка распознавания чека", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Payments"));
    }
}
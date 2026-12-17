using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Pages;

public partial class AddPaymentPage : Page
{
    private readonly PaymentModel? _editingPayment;
    private string? _selectedFilePath;
    private RecognizedReceiptModel? _recognized;

    public AddPaymentPage(PaymentModel? editingPayment = null)
    {
        InitializeComponent();
        _editingPayment = editingPayment;

        if (_editingPayment != null)
        {
            PageTitleText.Text = "Изменение чека";
            SendBtn.Content = "Сохранить изменения";
        }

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
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                var residents = await ResidentContext.GetAllAsync();
                ResidentCombo.ItemsSource = residents;

                if (_editingPayment != null)
                    ResidentCombo.SelectedValue = _editingPayment.ResidentId;
                else if (residents.Count > 0)
                    ResidentCombo.SelectedIndex = 0;
            });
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
            ClearFileBtn.Visibility = Visibility.Visible;
            ResetPreview();
        }
    }

    private void ClearFileBtn_Click(object sender, RoutedEventArgs e)
    {
        _selectedFilePath = null;
        SelectedFileText.Text = "Файл не выбран";
        ClearFileBtn.Visibility = Visibility.Collapsed;
        ResetPreview();
    }

    private void ResetPreview()
    {
        _recognized = null;
        PreviewPanel.Visibility = Visibility.Collapsed;
        SendBtn.Visibility = Visibility.Collapsed;
        StatusHintText.Visibility = Visibility.Collapsed;
    }

    private async void RecognizeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedFilePath))
        {
            MessageBox.Show("Выберите файл чека (PDF или фото).");
            return;
        }

        RecognizeBtn.IsEnabled = false;
        PickFileBtn.IsEnabled = false;
        SendBtn.IsEnabled = false;
        StatusHintText.Text = "GigaChat распознаёт чек, подождите несколько секунд...";
        StatusHintText.Visibility = Visibility.Visible;

        try
        {
            RecognizedReceiptModel? result = null;
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                result = await PaymentContext.RecognizeReceiptAsync(_selectedFilePath, _editingPayment?.Id);
            });

            if (result != null)
            {
                _recognized = result;
                PreviewAmountText.Text = $"Сумма: {result.Amount:N2} ₽";
                PreviewRecipientText.Text = $"Получатель услуги: {result.ServiceRecipient ?? "не указан"}";
                PreviewPurposeText.Text = $"Назначение: {result.PaymentPurpose ?? "не указано"}";
                PreviewNumberText.Text = $"Номер чека: {result.ReceiptNumber ?? "не указан"}";

                PreviewPanel.Visibility = Visibility.Visible;
                SendBtn.Visibility = Visibility.Visible;
                StatusHintText.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            ResetPreview();
            MessageBox.Show(ex.Message, "Ошибка распознавания чека", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RecognizeBtn.IsEnabled = true;
            PickFileBtn.IsEnabled = true;
            SendBtn.IsEnabled = true;
            if (_recognized == null)
                StatusHintText.Visibility = Visibility.Collapsed;
        }
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_recognized == null)
        {
            MessageBox.Show("Сначала распознайте чек.");
            return;
        }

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

        SendBtn.IsEnabled = false;
        RecognizeBtn.IsEnabled = false;
        PickFileBtn.IsEnabled = false;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                if (_editingPayment != null)
                    await PaymentContext.UpdateReceiptAsync(_editingPayment.Id, residentId, _recognized);
                else
                    await PaymentContext.ConfirmReceiptAsync(residentId, _recognized);
            });

            var msg = _editingPayment != null
                ? "Чек успешно обновлён и отправлен на проверку бухгалтеру."
                : "Чек успешно отправлен на проверку бухгалтеру!";

            MessageBox.Show(msg, "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
            MainWindow.Instance.OpenPage(new MainPage("Payments"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка отправки", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SendBtn.IsEnabled = true;
            RecognizeBtn.IsEnabled = true;
            PickFileBtn.IsEnabled = true;
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Payments"));
    }
}
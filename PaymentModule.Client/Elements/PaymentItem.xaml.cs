using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;
using PaymentModule.Client.Pages;

namespace PaymentModule.Client.Elements;

public partial class PaymentItem : UserControl
{
    private readonly PaymentModel _payment;
    private readonly Func<Task> _onChanged;
    private readonly Action _onSelectionChanged;

    public ulong PaymentId => _payment.Id;
    public bool IsVerified => _payment.IsVerified;

    public bool IsSelected
    {
        get => SelectCheck.IsChecked == true;
        set => SelectCheck.IsChecked = value;
    }

    public PaymentItem(PaymentModel payment, string residentLabel, bool canManage, Func<Task> onChanged, Action onSelectionChanged)
    {
        InitializeComponent();
        _payment = payment;
        _onChanged = onChanged;
        _onSelectionChanged = onSelectionChanged;

        var payer = string.IsNullOrWhiteSpace(payment.ServiceRecipient)
            ? residentLabel
            : $"{payment.ServiceRecipient} ({residentLabel})";

        TitleText.Text = $"Платеж — {payer}";
        DetailsText.Text = $"Номер чека: {(string.IsNullOrWhiteSpace(payment.ReceiptNumber) ? "не указан" : payment.ReceiptNumber)} | Назначение: {(string.IsNullOrWhiteSpace(payment.PaymentPurpose) ? "не указано" : payment.PaymentPurpose)}";
        AmountText.Text = $"{payment.Amount:N2} ₽";

        OpenReceiptBtn.Visibility = !string.IsNullOrWhiteSpace(payment.ReceiptUrl)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (payment.IsVerified)
        {
            var verifier = !string.IsNullOrWhiteSpace(payment.VerifiedByName)
                ? payment.VerifiedByName
                : (payment.VerifiedByUserId ?? "бухгалтерия");

            StatusText.Text = $"Подтвержден ({verifier})";
            StatusText.Foreground = (Brush)FindResource("SuccessBrush");
            VerifyBtn.Visibility = Visibility.Collapsed;
            EditReceiptBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            StatusText.Text = "Ожидает проверки";
            StatusText.Foreground = (Brush)FindResource("DangerBrush");
            VerifyBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
            EditReceiptBtn.Visibility = Visibility.Visible;
        }

        SelectCheck.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        DeleteBtn.Visibility = (canManage || !payment.IsVerified) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCheck_Click(object sender, RoutedEventArgs e)
    {
        _onSelectionChanged();
    }

    private void EditReceiptBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new AddPaymentPage(_payment));
    }

    private async void OpenReceiptBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_payment.ReceiptUrl))
            return;

        OpenReceiptBtn.IsEnabled = false;
        try
        {
            var url = _payment.ReceiptUrl.Trim();
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return;
            }

            string tempFile = string.Empty;
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                var (bytes, fileName) = await PaymentContext.DownloadReceiptFileAsync(url);
                var tempDir = Path.Combine(Path.GetTempPath(), "PaymentModuleReceipts");
                Directory.CreateDirectory(tempDir);
                tempFile = Path.Combine(tempDir, fileName);
                await File.WriteAllBytesAsync(tempFile, bytes);
            });

            Process.Start(new ProcessStartInfo(tempFile) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка открытия чека", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            OpenReceiptBtn.IsEnabled = true;
        }
    }

    private async void VerifyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                await PaymentContext.VerifyAsync(_payment.Id, true);
            });
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Удалить этот платёж и прикреплённый чек?",
            "Подтверждение",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                await PaymentContext.DeleteAsync(_payment.Id);
            });
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
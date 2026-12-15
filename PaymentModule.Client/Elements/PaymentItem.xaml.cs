using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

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

        if (payment.IsVerified)
        {
            var verifier = !string.IsNullOrWhiteSpace(payment.VerifiedByName)
                ? payment.VerifiedByName
                : (payment.VerifiedByUserId ?? "бухгалтерия");

            StatusText.Text = $"Подтвержден ({verifier})";
            StatusText.Foreground = (Brush)FindResource("SuccessBrush");
            VerifyBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            StatusText.Text = "Ожидает проверки";
            StatusText.Foreground = (Brush)FindResource("DangerBrush");
            VerifyBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        }

        SelectCheck.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        DeleteBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectCheck_Click(object sender, RoutedEventArgs e)
    {
        _onSelectionChanged();
    }

    private async void VerifyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await PaymentContext.VerifyAsync(_payment.Id, true);
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await PaymentContext.DeleteAsync(_payment.Id);
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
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

    public PaymentItem(PaymentModel payment, bool canManage, Func<Task> onChanged)
    {
        InitializeComponent();
        _payment = payment;
        _onChanged = onChanged;

        TitleText.Text = $"Платеж #{payment.Id} — Жилец #{payment.ResidentId} ({payment.ServiceRecipient ?? "без ФИО"})";
        DetailsText.Text = $"Чек: {payment.ReceiptNumber ?? "—"} | Назначение: {payment.PaymentPurpose ?? "—"}";
        AmountText.Text = $"{payment.Amount:N2} ₽";

        if (payment.IsVerified)
        {
            StatusText.Text = $"Подтвержден ({payment.VerifiedByUserId ?? "бухгалтерия"})";
            StatusText.Foreground = (Brush)FindResource("SuccessBrush");
            VerifyBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            StatusText.Text = "Ожидает проверки";
            StatusText.Foreground = (Brush)FindResource("DangerBrush");
            VerifyBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        }

        DeleteBtn.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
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

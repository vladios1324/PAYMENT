using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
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

    private void SelectCheck_Click(object sender, RoutedEventArgs e) => _onSelectionChanged();

    private async void ReceiptPdfBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var pdfBytes = await MainWindow.Instance.RunWithLoadingAsync(
                () => ChargeContext.DownloadReceiptPdfAsync(_charge.Id),
                "Формирование PDF-квитанции...");

            var dialog = new SaveFileDialog
            {
                Title = "Сохранить квитанцию PDF",
                Filter = "PDF документ (*.pdf)|*.pdf",
                FileName = $"Квитанция_{_charge.Id}_{_charge.PeriodStart}.pdf"
            };

            if (dialog.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dialog.FileName, pdfBytes);
                App.Log($"Сохранена PDF-квитанция по начислению #{_charge.Id}: {Path.GetFileName(dialog.FileName)}");
                Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка формирования квитанции", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                await ChargeContext.DeleteAsync(_charge.Id);
                App.Log($"Удалено начисление #{_charge.Id}");
                await _onChanged();
            }, "Удаление начисления...");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
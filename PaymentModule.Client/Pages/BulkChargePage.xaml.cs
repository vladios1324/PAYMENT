using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class BulkChargePage : Page
{
    private static readonly string[] Months =
    {
        "Январь", "Февраль", "Март", "Апрель", "Май", "Июнь",
        "Июль", "Август", "Сентябрь", "Октябрь", "Ноябрь", "Декабрь"
    };

    public BulkChargePage()
    {
        InitializeComponent();

        var now = DateTime.Now;
        MonthCombo.ItemsSource = Months;
        MonthCombo.SelectedIndex = now.Month - 1;
        YearBox.Text = now.Year.ToString();

        var nextMonth = new DateTime(now.Year, now.Month, 1).AddMonths(1);
        DueDatePicker.SelectedDate = new DateTime(nextMonth.Year, nextMonth.Month, 10);
    }

    private void Period_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MonthCombo.SelectedIndex < 0) return;
        if (!int.TryParse(YearBox?.Text, out var year) || year < 2000 || year > 2100) return;

        var month = MonthCombo.SelectedIndex + 1;
        var nextMonth = new DateTime(year, month, 1).AddMonths(1);
        DueDatePicker.SelectedDate = new DateTime(nextMonth.Year, nextMonth.Month, 10);
    }

    private async void RunBtn_Click(object sender, RoutedEventArgs e)
    {
        if (MonthCombo.SelectedIndex < 0)
        {
            MessageBox.Show("Выберите месяц.");
            return;
        }

        if (!int.TryParse(YearBox.Text.Trim(), out var year) || year < 2000 || year > 2100)
        {
            MessageBox.Show("Укажите корректный год.");
            return;
        }

        if (DueDatePicker.SelectedDate is not DateTime dueDate)
        {
            MessageBox.Show("Укажите срок оплаты.");
            return;
        }

        var month = MonthCombo.SelectedIndex + 1;

        try
        {
            var result = await MainWindow.Instance.RunWithLoadingAsync(
                () => ChargeContext.BulkCreateAsync(year, month, dueDate.ToString("yyyy-MM-dd")),
                "Выполняется массовое начисление...");

            App.Log($"Выполнено массовое начисление за {month:D2}.{year}: создано {result.Created}, пропущено {result.Skipped}, сумма {result.TotalAmount:F2} руб.");
            MessageBox.Show(
                $"Период: {result.PeriodStart} — {result.PeriodEnd}\n" +
                $"Создано начислений: {result.Created}\n" +
                $"Пропущено (уже начислено): {result.Skipped}\n" +
                $"Общая сумма начислений: {result.TotalAmount:N2} ₽",
                "Массовое начисление завершено",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            MainWindow.Instance.OpenPage(new MainPage("Charges"));
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка массового начисления: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BackBtn_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance.OpenPage(new MainPage("Charges"));
    }
}
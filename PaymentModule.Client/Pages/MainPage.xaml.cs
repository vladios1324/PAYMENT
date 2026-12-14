using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Elements;

namespace PaymentModule.Client.Pages;

public partial class MainPage : Page
{
    private string _section;

    public MainPage(string? initialSection = null)
    {
        InitializeComponent();
        var user = ApiContext.CurrentUser!;
        UserInfoText.Text = $"{user.FullName ?? user.IdUser} ({user.Role})";

        var isStudent = user.Role == "student";
        var isAdmin = user.Role == "admin";

        NavResidents.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
        NavDebtors.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
        NavUsers.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;

        _section = initialSection ?? (isStudent ? "Charges" : "Residents");
        Loaded += async (_, _) => await LoadSectionAsync();
    }

    private async void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _section = tag;
            await LoadSectionAsync();
        }
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        await LoadSectionAsync();
    }

    private async void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        switch (_section)
        {
            case "Charges":
                MainWindow.Instance.OpenPage(new AddChargePage());
                break;
            case "Payments":
                MainWindow.Instance.OpenPage(new AddPaymentPage());
                break;
            case "Tariffs":
                MainWindow.Instance.OpenPage(new AddTariffPage());
                break;
            case "Users":
                try
                {
                    var result = await UserContext.SyncAsync();
                    MessageBox.Show($"Получено: {result.TotalReceived}, добавлено: {result.Added}, пропущено: {result.Skipped}", "Синхронизация");
                    await LoadSectionAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                break;
        }
    }

    private void LogoutBtn_Click(object sender, RoutedEventArgs e)
    {
        AuthContext.Logout();
        MainWindow.Instance.OpenPage(new LoginPage());
    }

    private async Task LoadSectionAsync()
    {
        ItemsContainer.Children.Clear();
        SummaryText.Text = string.Empty;
        var user = ApiContext.CurrentUser!;
        var isStudent = user.Role == "student";

        try
        {
            switch (_section)
            {
                case "Charges":
                    SectionTitle.Text = "Начисления";
                    ActionBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                    ActionBtn.Content = "Выставить счет";

                    if (isStudent && user.ResidentId.HasValue)
                    {
                        var bal = await ResidentContext.GetBalanceAsync(user.ResidentId.Value);
                        SummaryText.Text = $"Баланс: {bal.Balance:N2} ₽ | Начислено: {bal.TotalCharged:N2} ₽ | Тариф: {bal.CategoryName}";
                        var myCharges = await ChargeContext.GetByResidentAsync(user.ResidentId.Value);
                        foreach (var c in myCharges)
                            ItemsContainer.Children.Add(new ChargeItem(c, false, LoadSectionAsync));
                    }
                    else
                    {
                        var charges = await ChargeContext.GetAllAsync();
                        SummaryText.Text = $"Всего начислений: {charges.Count}";
                        foreach (var c in charges)
                            ItemsContainer.Children.Add(new ChargeItem(c, true, LoadSectionAsync));
                    }
                    break;

                case "Payments":
                    SectionTitle.Text = "Платежи и чеки";
                    ActionBtn.Visibility = Visibility.Visible;
                    ActionBtn.Content = "Добавить платеж";

                    if (isStudent && user.ResidentId.HasValue)
                    {
                        var myPayments = await PaymentContext.GetByResidentAsync(user.ResidentId.Value);
                        SummaryText.Text = $"Всего платежей: {myPayments.Count}";
                        foreach (var p in myPayments)
                            ItemsContainer.Children.Add(new PaymentItem(p, false, LoadSectionAsync));
                    }
                    else
                    {
                        var payments = await PaymentContext.GetAllAsync();
                        SummaryText.Text = $"Всего платежей: {payments.Count}";
                        foreach (var p in payments)
                            ItemsContainer.Children.Add(new PaymentItem(p, true, LoadSectionAsync));
                    }
                    break;

                case "Residents":
                    SectionTitle.Text = "Жильцы";
                    ActionBtn.Visibility = Visibility.Collapsed;
                    var residents = await ResidentContext.GetAllAsync();
                    SummaryText.Text = $"Всего жильцов: {residents.Count}";
                    foreach (var r in residents)
                        ItemsContainer.Children.Add(new ResidentItem(r));
                    break;

                case "Debtors":
                    SectionTitle.Text = "Должники";
                    ActionBtn.Visibility = Visibility.Collapsed;
                    var debtors = await ResidentContext.GetDebtorsAsync();
                    SummaryText.Text = $"Должников: {debtors.Count}";
                    foreach (var d in debtors)
                        ItemsContainer.Children.Add(new ResidentItem(d));
                    break;

                case "Tariffs":
                    SectionTitle.Text = "Тарифы";
                    ActionBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                    ActionBtn.Content = "Добавить тариф";
                    var tariffs = await TariffContext.GetAllAsync();
                    SummaryText.Text = $"Всего тарифов: {tariffs.Count}";
                    foreach (var t in tariffs)
                        ItemsContainer.Children.Add(new TariffItem(t, !isStudent, LoadSectionAsync));
                    break;

                case "Users":
                    SectionTitle.Text = "Пользователи";
                    ActionBtn.Visibility = Visibility.Visible;
                    ActionBtn.Content = "Синхронизировать";
                    var users = await UserContext.GetAllAsync();
                    SummaryText.Text = $"Всего пользователей: {users.Count}";
                    foreach (var u in users)
                        ItemsContainer.Children.Add(new UserItem(u, LoadSectionAsync));
                    break;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

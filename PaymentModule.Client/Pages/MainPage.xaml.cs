using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Elements;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Pages;

public partial class MainPage : Page
{
    private string _section;
    private string _baseSummary = string.Empty;
    private bool _suppressFilterReload;

    private List<ChargeModel> _charges = new();
    private List<PaymentModel> _payments = new();
    private List<ResidentModel> _residents = new();
    private List<BalanceModel> _debtors = new();
    private List<TariffModel> _tariffs = new();
    private List<UserModel> _users = new();

    private Dictionary<uint, string> _tariffNames = new();
    private Dictionary<uint, string> _residentNames = new();

    public MainPage(string? initialSection = null)
    {
        InitializeComponent();
        var user = ApiContext.CurrentUser!;
        UserInfoText.Text = $"{user.FullName ?? user.IdUser} ({FormatRole(user.Role)})";

        var isStudent = user.Role == "student";
        var isAdmin = user.Role == "admin";

        NavResidents.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
        NavDebtors.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
        NavUsers.Visibility = isAdmin ? Visibility.Visible : Visibility.Collapsed;

        _section = initialSection ?? (isStudent ? "Charges" : "Residents");
        Loaded += async (_, _) => await LoadSectionAsync();
    }

    private static string FormatRole(string role) => role switch
    {
        "admin" => "Администратор",
        "accountant" => "Бухгалтер",
        "student" => "Студент",
        _ => role
    };

    private async void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _section = tag;
            App.Log($"Переход на вкладку «{tag}»");
            SearchBox.Text = string.Empty;
            _suppressFilterReload = true;
            UnverifiedOnlyCheck.IsChecked = false;
            _suppressFilterReload = false;
            await LoadSectionAsync();
        }
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Log($"Обновление вкладки «{_section}»");
        await LoadSectionAsync();
    }

    private async void UnverifiedOnlyCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressFilterReload || _section != "Payments")
            return;
        App.Log($"Фильтр «Только неподтвержденные»: {(UnverifiedOnlyCheck.IsChecked == true ? "вкл" : "выкл")}");
        await LoadSectionAsync();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RenderSection();
    }

    private void ClearSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
    }

    private void BulkChargeBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Log("Открыта форма массового начисления");
        MainWindow.Instance.OpenPage(new BulkChargePage());
    }

    private async void ExportExcelBtn_Click(object sender, RoutedEventArgs e)
    {
        var isDebtors = _section == "Debtors";
        var now = DateTime.Now;
        var defaultName = isDebtors
            ? $"Ведомость_должников_{now:yyyy-MM-dd}.xlsx"
            : $"Сводка_начислений_{now:yyyy_MM}.xlsx";

        var dialog = new SaveFileDialog
        {
            Title = "Экспорт ведомости",
            Filter = "Excel файл (*.xlsx)|*.xlsx|CSV файл (*.csv)|*.csv",
            FileName = defaultName
        };

        if (dialog.ShowDialog() != true)
            return;

        ExportExcelBtn.IsEnabled = false;
        try
        {
            var format = Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? "csv"
                : "xlsx";

            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                var bytes = isDebtors
                    ? await ReportContext.DownloadDebtorsReportAsync(format)
                    : await ReportContext.DownloadMonthlySummaryAsync(now.Year, now.Month, format);

                await File.WriteAllBytesAsync(dialog.FileName, bytes);
            });

            App.Log($"Экспорт отчета ({(isDebtors ? "должники" : "сводка")}, {format}): {Path.GetFileName(dialog.FileName)}");
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка экспорта отчета: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ExportExcelBtn.IsEnabled = true;
        }
    }

    private void SelectAllCheck_Click(object sender, RoutedEventArgs e)
    {
        var check = SelectAllCheck.IsChecked == true;
        foreach (var child in ItemsContainer.Children)
        {
            switch (child)
            {
                case ChargeItem item:
                    item.IsSelected = check;
                    break;
                case PaymentItem item:
                    item.IsSelected = check;
                    break;
                case TariffItem item:
                    item.IsSelected = check;
                    break;
                case UserItem item:
                    item.IsSelected = check;
                    break;
            }
        }
        UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        var total = 0;
        var selected = 0;

        foreach (var child in ItemsContainer.Children)
        {
            switch (child)
            {
                case ChargeItem item:
                    total++;
                    if (item.IsSelected) selected++;
                    break;
                case PaymentItem item:
                    total++;
                    if (item.IsSelected) selected++;
                    break;
                case TariffItem item:
                    total++;
                    if (item.IsSelected) selected++;
                    break;
                case UserItem item:
                    total++;
                    if (item.IsSelected) selected++;
                    break;
            }
        }

        SelectedCountText.Text = $"Выбрано: {selected}";
        SelectAllCheck.IsChecked = total > 0 && selected == total;

        var hasSelected = selected > 0;
        BulkDeleteBtn.IsEnabled = hasSelected;
        BulkVerifyBtn.IsEnabled = hasSelected;
        BulkDisableBtn.IsEnabled = hasSelected;
        BulkEnableBtn.IsEnabled = hasSelected;
    }

    private async void BulkDeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        var idsUlong = new List<ulong>();
        var idsUint = new List<uint>();

        foreach (var child in ItemsContainer.Children)
        {
            if (child is ChargeItem ci && ci.IsSelected) idsUlong.Add(ci.ChargeId);
            if (child is PaymentItem pi && pi.IsSelected) idsUlong.Add(pi.PaymentId);
            if (child is TariffItem ti && ti.IsSelected) idsUint.Add(ti.TariffId);
        }

        var count = idsUlong.Count + idsUint.Count;
        if (count == 0) return;

        var confirm = MessageBox.Show($"Удалить выбранные записи ({count} шт.)?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                if (_section == "Charges")
                {
                    foreach (var id in idsUlong)
                        await ChargeContext.DeleteAsync(id);
                }
                else if (_section == "Payments")
                {
                    foreach (var id in idsUlong)
                        await PaymentContext.DeleteAsync(id);
                }
                else if (_section == "Tariffs")
                {
                    foreach (var id in idsUint)
                        await TariffContext.DeleteAsync(id);
                }
            });

            App.Log($"Массовое удаление в разделе «{_section}»: {count} шт.");
            await LoadSectionAsync();
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка массового удаления в «{_section}»: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BulkVerifyBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = ItemsContainer.Children.OfType<PaymentItem>().Where(x => x.IsSelected && !x.IsVerified).ToList();
        if (items.Count == 0)
        {
            MessageBox.Show("Среди выбранных нет неподтвержденных платежей.");
            return;
        }

        var confirm = MessageBox.Show($"Подтвердить выбранные платежи ({items.Count} шт.)?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                foreach (var item in items)
                    await PaymentContext.VerifyAsync(item.PaymentId, true);
            });

            App.Log($"Массовое подтверждение платежей: {items.Count} шт.");
            await LoadSectionAsync();
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка массового подтверждения платежей: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BulkDisableBtn_Click(object sender, RoutedEventArgs e)
    {
        await BulkSetUsersActiveAsync(false);
    }

    private async void BulkEnableBtn_Click(object sender, RoutedEventArgs e)
    {
        await BulkSetUsersActiveAsync(true);
    }

    private async Task BulkSetUsersActiveAsync(bool isActive)
    {
        var selected = ItemsContainer.Children.OfType<UserItem>().Where(x => x.IsSelected).Select(x => x.UserData).ToList();
        if (selected.Count == 0) return;

        var actionName = isActive ? "Активировать" : "Отключить";
        var confirm = MessageBox.Show($"{actionName} выбранных пользователей ({selected.Count} шт.)?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                foreach (var u in selected)
                    await UserContext.UpdateAsync(u.IdUser, u.RoleId, u.ResidentId, isActive);
            });

            App.Log($"Массовое изменение статуса пользователей ({actionName}): {selected.Count} шт.");
            await LoadSectionAsync();
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка массового изменения статуса пользователей: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ActionBtn_Click(object sender, RoutedEventArgs e)
    {
        switch (_section)
        {
            case "Charges":
                App.Log("Открыта форма добавления начисления");
                MainWindow.Instance.OpenPage(new AddChargePage());
                break;
            case "Payments":
                App.Log("Открыта форма загрузки чека");
                MainWindow.Instance.OpenPage(new AddPaymentPage());
                break;
            case "Tariffs":
                App.Log("Открыта форма добавления тарифа");
                MainWindow.Instance.OpenPage(new AddTariffPage());
                break;
            case "Residents":
                try
                {
                    SyncResultModel? result = null;
                    await MainWindow.Instance.RunWithLoadingAsync(async () =>
                    {
                        result = await ResidentContext.SyncAsync();
                    });

                    if (result != null)
                    {
                        App.Log($"Синхронизация жильцов: получено {result.TotalReceived}, добавлено {result.Added}, отключено {result.Deactivated}, восстановлено {result.Reactivated}");
                        MessageBox.Show(
                            $"Из внешнего API получено: {result.TotalReceived}\n" +
                            $"Добавлено новых: {result.Added}\n" +
                            $"Деактивировано (выселено): {result.Deactivated}\n" +
                            $"Восстановлено: {result.Reactivated}",
                            "Синхронизация жильцов");
                    }
                    await LoadSectionAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                break;
            case "Users":
                try
                {
                    SyncResultModel? result = null;
                    await MainWindow.Instance.RunWithLoadingAsync(async () =>
                    {
                        result = await UserContext.SyncAsync();
                    });

                    if (result != null)
                    {
                        App.Log($"Синхронизация пользователей: получено {result.TotalReceived}, добавлено {result.Added}, пропущено {result.Skipped}");
                        MessageBox.Show($"Получено: {result.TotalReceived}, добавлено: {result.Added}, пропущено: {result.Skipped}", "Синхронизация");
                    }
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
        App.Log("Выход из системы");
        AuthContext.Logout();
        MainWindow.Instance.OpenPage(new LoginPage());
    }

    private async Task LoadLookupsAsync(bool isStudent)
    {
        var tariffs = await TariffContext.GetAllAsync();
        _tariffNames = tariffs.ToDictionary(t => t.Id, t => t.CategoryName);

        _residentNames.Clear();
        if (!isStudent)
        {
            var residents = await ResidentContext.GetAllAsync();
            _residents = residents;
            foreach (var r in residents)
            {
                var label = !string.IsNullOrWhiteSpace(r.FullName)
                    ? r.FullName
                    : (!string.IsNullOrWhiteSpace(r.IdUser) ? r.IdUser : null);

                if (!string.IsNullOrWhiteSpace(label))
                    _residentNames[r.Id] = label;
            }
        }
    }

    private string GetResidentLabel(uint residentId)
    {
        return _residentNames.TryGetValue(residentId, out var name)
            ? name
            : $"Жилец {residentId}";
    }

    private string GetTariffLabel(uint tariffId)
    {
        return _tariffNames.TryGetValue(tariffId, out var name)
            ? name
            : $"Тариф {tariffId}";
    }

    private async Task LoadSectionAsync()
    {
        var user = ApiContext.CurrentUser!;
        var isStudent = user.Role == "student";

        BulkChargeBtn.Visibility = Visibility.Collapsed;
        ExportExcelBtn.Visibility = Visibility.Collapsed;
        UnverifiedOnlyCheck.Visibility = Visibility.Collapsed;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                await LoadLookupsAsync(isStudent);

                switch (_section)
                {
                    case "Charges":
                        SectionTitle.Text = "Начисления";
                        ActionBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                        ActionBtn.Content = "Выставить счет";
                        BulkChargeBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                        ExportExcelBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                        ExportExcelBtn.Content = "Ведомость Excel";

                        if (isStudent && user.ResidentId.HasValue)
                        {
                            var bal = await ResidentContext.GetBalanceAsync(user.ResidentId.Value);
                            _baseSummary = $"Баланс: {bal.Balance:N2} ₽ | Начислено: {bal.TotalCharged:N2} ₽ | Тариф: {bal.CategoryName}";
                            _charges = await ChargeContext.GetByResidentAsync(user.ResidentId.Value);
                        }
                        else
                        {
                            _charges = await ChargeContext.GetAllAsync();
                            _baseSummary = $"Всего начислений: {_charges.Count}";
                        }
                        break;

                    case "Payments":
                        SectionTitle.Text = "Платежи и чеки";
                        ActionBtn.Visibility = Visibility.Visible;
                        ActionBtn.Content = "Добавить платеж";
                        UnverifiedOnlyCheck.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;

                        if (isStudent && user.ResidentId.HasValue)
                        {
                            _payments = await PaymentContext.GetByResidentAsync(user.ResidentId.Value);
                            _baseSummary = $"Всего платежей: {_payments.Count}";
                        }
                        else if (UnverifiedOnlyCheck.IsChecked == true)
                        {
                            _payments = await PaymentContext.GetUnverifiedAsync();
                            _baseSummary = $"Неподтверждённых платежей: {_payments.Count}";
                        }
                        else
                        {
                            _payments = await PaymentContext.GetAllAsync();
                            _baseSummary = $"Всего платежей: {_payments.Count}";
                        }
                        break;

                    case "Residents":
                        SectionTitle.Text = "Жильцы";
                        ActionBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                        ActionBtn.Content = "Синхронизировать жильцов";
                        var activeCount = _residents.Count(r => r.IsActive);
                        _baseSummary = $"Всего жильцов: {_residents.Count} (активных: {activeCount})";
                        break;

                    case "Debtors":
                        SectionTitle.Text = "Должники";
                        ActionBtn.Visibility = Visibility.Collapsed;
                        ExportExcelBtn.Visibility = Visibility.Visible;
                        ExportExcelBtn.Content = "Экспорт в Excel";

                        _debtors = await ResidentContext.GetDebtorsAsync();
                        _baseSummary = $"Должников: {_debtors.Count} | Общая сумма долга: {_debtors.Sum(d => d.Balance):N2} ₽";
                        break;

                    case "Tariffs":
                        SectionTitle.Text = "Тарифы";
                        ActionBtn.Visibility = isStudent ? Visibility.Collapsed : Visibility.Visible;
                        ActionBtn.Content = "Добавить тариф";
                        _tariffs = await TariffContext.GetAllAsync();
                        _baseSummary = $"Всего тарифов: {_tariffs.Count}";
                        break;

                    case "Users":
                        SectionTitle.Text = "Пользователи";
                        ActionBtn.Visibility = Visibility.Visible;
                        ActionBtn.Content = "Синхронизировать";
                        _users = await UserContext.GetAllAsync();
                        _baseSummary = $"Всего пользователей: {_users.Count}";
                        break;
                }

                RenderSection();
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenderSection()
    {
        ItemsContainer.Children.Clear();
        var user = ApiContext.CurrentUser;
        if (user == null) return;

        var isStudent = user.Role == "student";
        var query = (SearchBox?.Text ?? string.Empty).Trim().ToLowerInvariant();
        var shown = 0;
        var total = 0;

        BulkPanel.Visibility = Visibility.Collapsed;
        BulkDeleteBtn.Visibility = Visibility.Collapsed;
        BulkVerifyBtn.Visibility = Visibility.Collapsed;
        BulkDisableBtn.Visibility = Visibility.Collapsed;
        BulkEnableBtn.Visibility = Visibility.Collapsed;

        switch (_section)
        {
            case "Charges":
                total = _charges.Count;
                if (!isStudent)
                {
                    BulkPanel.Visibility = Visibility.Visible;
                    BulkDeleteBtn.Visibility = Visibility.Visible;
                }

                foreach (var c in _charges)
                {
                    var resName = GetResidentLabel(c.ResidentId);
                    var tarName = GetTariffLabel(c.TariffId);
                    var hay = $"{c.Id} {resName} {tarName} {c.PeriodStart} {c.PeriodEnd} {c.DueDate} {c.TotalAmount}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new ChargeItem(c, resName, tarName, !isStudent, LoadSectionAsync, UpdateSelectionState));
                    shown++;
                }
                break;

            case "Payments":
                total = _payments.Count;
                if (!isStudent)
                {
                    BulkPanel.Visibility = Visibility.Visible;
                    BulkVerifyBtn.Visibility = Visibility.Visible;
                    BulkDeleteBtn.Visibility = Visibility.Visible;
                }

                foreach (var p in _payments)
                {
                    var resName = GetResidentLabel(p.ResidentId);
                    var statusText = p.IsVerified ? "подтвержден" : "ожидает проверки";
                    var hay = $"{p.Id} {resName} {p.ServiceRecipient} {p.ReceiptNumber} {p.PaymentPurpose} {p.Amount} {p.VerifiedByName} {statusText}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new PaymentItem(p, resName, !isStudent, LoadSectionAsync, UpdateSelectionState));
                    shown++;
                }
                break;

            case "Residents":
                total = _residents.Count;
                foreach (var r in _residents)
                {
                    var resName = GetResidentLabel(r.Id);
                    var statusText = r.IsActive ? "активен" : "выселен";
                    var hay = $"{r.Id} {resName} {r.GroupName} {r.Email} {r.Phone} {r.TariffName} {r.BenefitDoc} {r.TariffTotal} {statusText}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new ResidentItem(r, resName));
                    shown++;
                }
                break;

            case "Debtors":
                total = _debtors.Count;
                foreach (var d in _debtors)
                {
                    var hay = $"{d.ResidentId} {d.FullName} {d.GroupName} {d.IdUser} {d.CategoryName} {d.Balance}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new ResidentItem(d));
                    shown++;
                }
                break;

            case "Tariffs":
                total = _tariffs.Count;
                if (!isStudent)
                {
                    BulkPanel.Visibility = Visibility.Visible;
                    BulkDeleteBtn.Visibility = Visibility.Visible;
                }

                foreach (var t in _tariffs)
                {
                    var hay = $"{t.CategoryName} {t.ResidentType} {t.BillingUnit} {t.TotalAmount} {t.Note}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new TariffItem(t, !isStudent, LoadSectionAsync, UpdateSelectionState));
                    shown++;
                }
                break;

            case "Users":
                total = _users.Count;
                BulkPanel.Visibility = Visibility.Visible;
                BulkEnableBtn.Visibility = Visibility.Visible;
                BulkDisableBtn.Visibility = Visibility.Visible;

                foreach (var u in _users)
                {
                    var statusText = u.IsActive ? "активен" : "отключен";
                    var hay = $"{u.FullName} {u.IdUser} {u.RoleName} {u.RoleCode} {u.ResidentId} {statusText}".ToLowerInvariant();
                    if (!string.IsNullOrEmpty(query) && !hay.Contains(query)) continue;

                    ItemsContainer.Children.Add(new UserItem(u, LoadSectionAsync, UpdateSelectionState));
                    shown++;
                }
                break;
        }

        SummaryText.Text = string.IsNullOrEmpty(query)
            ? _baseSummary
            : $"Найдено: {shown} из {total}";

        UpdateSelectionState();
    }
}
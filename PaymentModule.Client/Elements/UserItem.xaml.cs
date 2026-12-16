using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class UserItem : UserControl
{
    private readonly UserModel _user;
    private readonly Func<Task> _onChanged;
    private readonly Action _onSelectionChanged;

    public UserModel UserData => _user;

    public bool IsSelected
    {
        get => SelectCheck.IsChecked == true;
        set => SelectCheck.IsChecked = value;
    }

    public UserItem(UserModel user, Func<Task> onChanged, Action onSelectionChanged)
    {
        InitializeComponent();
        _user = user;
        _onChanged = onChanged;
        _onSelectionChanged = onSelectionChanged;

        var displayName = string.IsNullOrWhiteSpace(user.FullName) ? user.IdUser : user.FullName;
        TitleText.Text = $"{displayName} — {user.RoleName}";
        MetaText.Text = $"Логин: {user.IdUser} | Карточка жильца: {(user.ResidentId.HasValue ? $"карта {user.ResidentId}" : "не привязана")} | Статус: {(user.IsActive ? "Активен" : "Отключен")}";
        ToggleBtn.Content = user.IsActive ? "Отключить" : "Активировать";
    }

    private void SelectCheck_Click(object sender, RoutedEventArgs e)
    {
        _onSelectionChanged();
    }

    private async void ToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await UserContext.UpdateAsync(_user.IdUser, _user.RoleId, _user.ResidentId, !_user.IsActive);
            App.Log($"{(!_user.IsActive ? "Активирован" : "Отключен")} пользователь {_user.IdUser}");
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
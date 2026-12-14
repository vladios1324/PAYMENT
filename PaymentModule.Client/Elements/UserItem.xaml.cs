using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Elements;

public partial class UserItem : UserControl
{
    private readonly UserModel _user;
    private readonly Func<Task> _onChanged;

    public UserItem(UserModel user, Func<Task> onChanged)
    {
        InitializeComponent();
        _user = user;
        _onChanged = onChanged;

        var displayName = string.IsNullOrWhiteSpace(user.FullName) ? user.IdUser : user.FullName;
        TitleText.Text = $"{displayName} — {user.RoleName} ({user.RoleCode})";
        MetaText.Text = $"ID: {user.IdUser} | Жилец: {(user.ResidentId.HasValue ? $"#{user.ResidentId}" : "—")} | Статус: {(user.IsActive ? "Активен" : "Отключен")}";
        ToggleBtn.Content = user.IsActive ? "Отключить" : "Активировать";
    }

    private async void ToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await UserContext.UpdateAsync(_user.IdUser, _user.RoleId, _user.ResidentId, !_user.IsActive);
            await _onChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
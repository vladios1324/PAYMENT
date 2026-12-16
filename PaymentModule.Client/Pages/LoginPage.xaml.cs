using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client.Pages;

public partial class LoginPage : Page
{
    public LoginPage()
    {
        InitializeComponent();
    }

    private async void LoginBtn_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        try
        {
            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                ApiContext.SetBaseUrl(ApiUrlBox.Text);
                await AuthContext.LoginAsync(LoginBox.Text.Trim(), PasswordBox.Password);
            }, "Выполняется вход...");

            App.Log($"Успешный вход (сервер: {ApiUrlBox.Text.Trim()})");
            MainWindow.Instance.OpenPage(new MainPage());
        }
        catch (Exception ex)
        {
            App.Log($"Ошибка входа для «{LoginBox.Text.Trim()}»: {ex.Message}");
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
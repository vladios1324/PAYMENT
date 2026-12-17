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
        LoginBtn.IsEnabled = false;
        LoginBtn.Content = "Вход...";

        try
        {
            var login = LoginBox.Text.Trim();
            var password = PasswordBox.Password;

            await MainWindow.Instance.RunWithLoadingAsync(async () =>
            {
                await AuthContext.LoginAsync(login, password);
            });

            MainWindow.Instance.OpenPage(new MainPage());
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            LoginBtn.IsEnabled = true;
            LoginBtn.Content = "Войти";
        }
    }
}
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
            ApiContext.SetBaseUrl(ApiUrlBox.Text);
            await AuthContext.LoginAsync(LoginBox.Text.Trim(), PasswordBox.Password);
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

using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Pages;

namespace PaymentModule.Client;

public partial class MainWindow : Window
{
    public static MainWindow Instance { get; private set; } = null!;

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        OpenPage(new LoginPage());
    }

    public void OpenPage(Page page)
    {
        frame.Navigate(page);
    }
}

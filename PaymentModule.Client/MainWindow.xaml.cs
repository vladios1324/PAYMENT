using System.Windows;
using System.Windows.Controls;
using PaymentModule.Client.Pages;

namespace PaymentModule.Client;

public partial class MainWindow : Window
{
    private int _loadingCount;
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

    public void ShowLoading(string message = "Загрузка...")
    {
        _loadingCount++;
        LoadingText.Text = message;
        LoadingOverlay.Visibility = Visibility.Visible;
    }

    public void HideLoading()
    {
        _loadingCount = Math.Max(0, _loadingCount - 1);
        if (_loadingCount == 0)
            LoadingOverlay.Visibility = Visibility.Collapsed;
    }

    public async Task RunWithLoadingAsync(Func<Task> action, string message = "Загрузка...")
    {
        ShowLoading(message);
        try
        {
            await action();
        }
        finally
        {
            HideLoading();
        }
    }

    public async Task<T> RunWithLoadingAsync<T>(Func<Task<T>> action, string message = "Загрузка...")
    {
        ShowLoading(message);
        try
        {
            return await action();
        }
        finally
        {
            HideLoading();
        }
    }
}
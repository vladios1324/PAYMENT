using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using PaymentModule.Client.Contexts;

namespace PaymentModule.Client;

public partial class App : Application
{
    private TextWriterTraceListener? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Stream file = File.Open(
            Path.Combine(AppContext.BaseDirectory, "debug.txt"),
            FileMode.Append,
            FileAccess.Write,
            FileShare.Read);

        _listener = new TextWriterTraceListener(new StreamWriter(file, Encoding.UTF8));
        Trace.Listeners.Add(_listener);
        Trace.AutoFlush = true;

        DispatcherUnhandledException += (_, args) =>
        {
            Log($"НЕОБРАБОТАННАЯ ОШИБКА: {args.Exception.Message}");
        };

        Log("Клиентское приложение запущено");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log("Клиентское приложение закрыто");
        _listener?.Flush();
        _listener?.Close();
        base.OnExit(e);
    }

    public static void Log(string action)
    {
        var user = ApiContext.CurrentUser;
        string userLabel = user is null
            ? "Гость"
            : $"{user.IdUser} ({user.Role})";

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{userLabel}] {action}");
    }
}

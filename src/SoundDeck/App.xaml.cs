using System.Windows;
using System.Windows.Threading;
using SoundDeck.Services;

namespace SoundDeck;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLogger.Error("Необработанная ошибка", args.ExceptionObject as Exception);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("Ошибка интерфейса", e.Exception);
        MessageBox.Show(
            $"Произошла ошибка:\n{e.Exception.Message}\n\nПодробности записаны в журнал.",
            "SoundDeck",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}

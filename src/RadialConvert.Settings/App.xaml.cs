using System.Windows;
using System.Windows.Threading;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Settings;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("Unhandled exception in RadialConvert.Settings", e.Exception);
        MessageBox.Show(
            $"Ошибка RadialConvert Settings:\n{e.Exception.Message}",
            "RadialConvert",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}

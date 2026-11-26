using System.Windows;

namespace RadialConvert.Setup;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var isSilent = e.Args.Any(a => a.Equals("/silent", StringComparison.OrdinalIgnoreCase) || a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        var relaunch = e.Args.Any(a => a.Equals("/relaunch", StringComparison.OrdinalIgnoreCase) || a.Equals("--relaunch", StringComparison.OrdinalIgnoreCase));
        var uninstall = e.Args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));

        if (isSilent)
        {
            var dir = SetupEngine.GetDefaultInstallDir();
            try
            {
                if (uninstall)
                {
                    await SetupEngine.UninstallAsync(dir);
                }
                else
                {
                    await SetupEngine.InstallAsync(dir, registerShell: true, autostart: true, createShortcuts: true, launchAfter: relaunch);
                    if (relaunch)
                    {
                        SetupEngine.LaunchSettingsIfPresent(dir);
                    }
                }
            }
            catch
            {
                // Silent mode exits cleanly.
            }
            Shutdown();
            return;
        }

        var win = new SetupWindow(uninstallMode: uninstall);
        MainWindow = win;
        win.Show();
    }
}

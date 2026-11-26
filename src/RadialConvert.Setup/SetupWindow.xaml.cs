using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace RadialConvert.Setup;

public partial class SetupWindow : Window
{
    public SetupWindow(bool uninstallMode = false)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyBackdrop();
        InstallDirBox.Text = SetupEngine.GetDefaultInstallDir();

        if (uninstallMode)
        {
            TitleText.Text = "Удаление RadialConvert";
        }
    }

    private void ApplyBackdrop()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1, round = 2, acrylic = 3;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            DwmSetWindowAttribute(hwnd, 38, ref acrylic, sizeof(int));
        }
        catch { /* ignore */ }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Выберите папку установки RadialConvert",
            InitialDirectory = InstallDirBox.Text
        };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            InstallDirBox.Text = Path.Combine(dlg.FolderName, "RadialConvert");
        }
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Установка файлов и регистрация меню Windows 11...");
        try
        {
            await SetupEngine.InstallAsync(
                InstallDirBox.Text.Trim(),
                registerShell: ShellCheck.IsChecked == true,
                autostart: AutostartCheck.IsChecked == true,
                createShortcuts: ShortcutsCheck.IsChecked == true,
                launchAfter: true);

            StatusText.Text = "Готово! RadialConvert установлен и запущен в трее.";
            InstallBtn.Content = "Закрыть";
            InstallBtn.Click -= OnInstallClick;
            InstallBtn.Click += (_, _) => Close();
            InstallBtn.IsEnabled = true;
            ProgressBar.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Ошибка: {ex.Message}");
        }
    }

    private async void OnUninstallClick(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Удаление RadialConvert...");
        try
        {
            await SetupEngine.UninstallAsync(InstallDirBox.Text.Trim());
            SetBusy(false, "RadialConvert полностью удалён.");
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Ошибка удаления: {ex.Message}");
        }
    }

    private void SetBusy(bool busy, string message)
    {
        InstallBtn.IsEnabled = !busy;
        UninstallBtn.IsEnabled = !busy;
        ProgressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = message;
    }
}

public static class SetupEngine
{
    private const string ResourceName = "RadialConvert.Setup.payload.zip";

    public static string GetDefaultInstallDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadialConvert");

    public static async Task InstallAsync(
        string installDir,
        bool registerShell,
        bool autostart,
        bool createShortcuts,
        bool launchAfter)
    {
        await Task.Run(() =>
        {
            StopRunningInstances();
            Directory.CreateDirectory(installDir);

            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException("Встроенный архив payload.zip не найден в установщике.");

            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    var dest = Path.Combine(installDir, entry.FullName);
                    var dir = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    entry.ExtractToFile(dest, overwrite: true);
                }
            }

            if (registerShell)
            {
                var installScript = Path.Combine(installDir, "install.ps1");
                if (File.Exists(installScript))
                {
                    RunPowerShell($"-ExecutionPolicy Bypass -File \"{installScript}\" -NoStart");
                }
            }

            var overlayExe = Path.Combine(installDir, "RadialConvert.Overlay.exe");
            var settingsExe = Path.Combine(installDir, "RadialConvert.Settings.exe");

            SetAutostart(autostart, overlayExe);
            RegisterUninstallEntry(installDir, settingsExe);

            if (createShortcuts)
            {
                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RadialConvert Настройки.lnk"),
                    settingsExe, installDir, "Настройки и кастомизация RadialConvert");

                var startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "RadialConvert");
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(Path.Combine(startMenuDir, "RadialConvert.lnk"), overlayExe, installDir, "Запустить RadialConvert в трее", "--tray");
                CreateShortcut(Path.Combine(startMenuDir, "Настройки RadialConvert.lnk"), settingsExe, installDir, "Настройки и кастомизация");
            }

            if (launchAfter && File.Exists(overlayExe))
            {
                Process.Start(new ProcessStartInfo(overlayExe, "--tray")
                {
                    WorkingDirectory = installDir,
                    UseShellExecute = true
                });
            }
        });
    }

    public static async Task UninstallAsync(string installDir)
    {
        await Task.Run(() =>
        {
            StopRunningInstances();
            var uninstallScript = Path.Combine(installDir, "uninstall.ps1");
            if (File.Exists(uninstallScript))
            {
                RunPowerShell($"-ExecutionPolicy Bypass -File \"{uninstallScript}\"");
            }

            SetAutostart(false, "");
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\RadialConvert", throwOnMissingSubKey: false);

            var desktopShortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RadialConvert Настройки.lnk");
            if (File.Exists(desktopShortcut)) File.Delete(desktopShortcut);

            var startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "RadialConvert");
            if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, recursive: true);

            if (Directory.Exists(installDir))
            {
                try { Directory.Delete(installDir, recursive: true); } catch { /* ignore locked self */ }
            }
        });
    }

    public static void LaunchSettingsIfPresent(string installDir)
    {
        var settingsExe = Path.Combine(installDir, "RadialConvert.Settings.exe");
        if (File.Exists(settingsExe))
        {
            Process.Start(new ProcessStartInfo(settingsExe) { WorkingDirectory = installDir, UseShellExecute = true });
        }
    }

    private static void StopRunningInstances()
    {
        foreach (var name in new[] { "RadialConvert.Overlay", "RadialConvert.Settings" })
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); p.WaitForExit(2000); } catch { /* ignore */ }
            }
        }
        Thread.Sleep(250);
    }

    private static void RunPowerShell(string args)
    {
        var psi = new ProcessStartInfo("powershell.exe", args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi);
        proc?.WaitForExit(20_000);
    }

    private static void SetAutostart(bool enabled, string overlayExe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        if (key is null) return;
        if (enabled && !string.IsNullOrEmpty(overlayExe))
            key.SetValue("RadialConvert", $"\"{overlayExe}\" --tray");
        else
            key.DeleteValue("RadialConvert", throwOnMissingValue: false);
    }

    private static void RegisterUninstallEntry(string installDir, string iconExe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\RadialConvert", writable: true);
        if (key is null) return;
        key.SetValue("DisplayName", "RadialConvert");
        key.SetValue("DisplayVersion", "1.1.0");
        key.SetValue("Publisher", "RadialConvert");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("DisplayIcon", iconExe);
        key.SetValue("UninstallString", $"\"{Path.Combine(installDir, "RadialConvert.Setup.exe")}\" /uninstall");
    }

    private static void CreateShortcut(string lnkPath, string targetPath, string workDir, string description, string args = "")
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = workDir;
            shortcut.Arguments = args;
            shortcut.Description = description;
            shortcut.Save();
        }
        catch
        {
            // Ignore shortcut failures.
        }
    }
}

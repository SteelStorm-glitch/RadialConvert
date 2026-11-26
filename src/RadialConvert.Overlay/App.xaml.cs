using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Ipc;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using Application = System.Windows.Application;

namespace RadialConvert.Overlay;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Global\RadialConvert_Overlay_SingleInstance";

    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private NamedPipeIpcServer? _ipcServer;
    private TrayService? _trayService;
    private ConversionService? _conversionService;
    private RadialOverlayWindow? _overlayWindow;
    private ToastNotificationWindow? _toastWindow;
    private CancellationTokenSource? _activeConversionCts;

    [DllImport("user32.dll")]
    private static extern bool GetPhysicalCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    private static NativePoint GetAccurateCursorPos()
    {
        if (GetPhysicalCursorPos(out var pt))
        {
            return pt;
        }
        GetCursorPos(out pt);
        return pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var cliFiles = ParseFilesArg(e.Args);
        var cursor = GetAccurateCursorPos();

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            if (cliFiles.Count > 0)
            {
                await NamedPipeIpcClient.SendAsync(new ShowMenuRequest
                {
                    CursorX = cursor.X,
                    CursorY = cursor.Y,
                    Files = cliFiles
                });
            }
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _conversionService = new ConversionService();

        var selfExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfExe))
        {
            AutostartHelper.SetEnabled(_settingsService.Current.StartWithWindows, selfExe);
        }

        _overlayWindow = new RadialOverlayWindow(_settingsService);
        _overlayWindow.ActionChosen += OnActionChosen;

        _trayService = new TrayService(
            onOpenSettings: OpenSettingsApp,
            onShowDemo: ShowDemoMenu,
            onOpenLogs: OpenLogsFolder,
            onExit: () => Shutdown());

        _ipcServer = new NamedPipeIpcServer();
        _ipcServer.MenuRequested += (_, req) => Dispatcher.Invoke(() => ShowRadialMenu(req));
        _ipcServer.Start();

        AppLogger.Info("RadialConvert Overlay started.");

        if (cliFiles.Count > 0)
        {
            ShowRadialMenu(new ShowMenuRequest
            {
                CursorX = cursor.X,
                CursorY = cursor.Y,
                Files = cliFiles
            });
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activeConversionCts?.Cancel();
        _activeConversionCts?.Dispose();
        _ipcServer?.Dispose();
        _trayService?.Dispose();
        _settingsService?.Dispose();
        _overlayWindow?.Close();
        _toastWindow?.Close();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void ShowRadialMenu(ShowMenuRequest request)
    {
        if (_overlayWindow is null) return;
        // Read physical cursor directly inside the DPI-aware WPF host so dllhost.exe DPI virtualization never shifts the wheel.
        var liveCursor = GetAccurateCursorPos();
        var x = liveCursor.X != 0 || liveCursor.Y != 0 ? liveCursor.X : request.CursorX;
        var y = liveCursor.X != 0 || liveCursor.Y != 0 ? liveCursor.Y : request.CursorY;
        _overlayWindow.ShowAtCursor(x, y, request.Files);
    }

    private async void OnActionChosen(object? sender, (RadialAction Action, IReadOnlyList<string> Files) payload)
    {
        if (_conversionService is null || _settingsService is null)
        {
            return;
        }

        _activeConversionCts?.Cancel();
        _activeConversionCts?.Dispose();
        _activeConversionCts = new CancellationTokenSource();
        var ct = _activeConversionCts.Token;

        var settings = _settingsService.Current;
        var label = payload.Files.Count == 1
            ? $"{Path.GetFileName(payload.Files[0])} → {payload.Action.ShortLabel}"
            : $"{payload.Files.Count} файл(ов) → {payload.Action.ShortLabel}";

        ShowToastProgress($"Конвертация: {label}");

        var result = await _conversionService.ConvertAsync(payload.Action, payload.Files, settings, ct);
        if (ct.IsCancellationRequested)
        {
            return;
        }

        if (result.Success)
        {
            var outputName = result.PrimaryOutputPath is not null
                ? Path.GetFileName(result.PrimaryOutputPath)
                : "Готово";
            var summary = result.OutputPaths.Count > 1
                ? $"Готово ({result.OutputPaths.Count} файл.): {outputName}"
                : $"Готово: {outputName}";
            ShowToastSuccess(summary, result.PrimaryOutputPath, settings.ToastDurationSeconds);
        }
        else
        {
            ShowToastError(result.ErrorMessage ?? "Неизвестная ошибка конвертации.", settings.ToastDurationSeconds + 2);
        }
    }

    private ToastNotificationWindow EnsureToastWindow()
    {
        if (_toastWindow is null || !_toastWindow.IsLoaded)
        {
            _toastWindow = new ToastNotificationWindow();
        }
        return _toastWindow;
    }

    private void ShowToastProgress(string message) =>
        EnsureToastWindow().ShowProgress(message);

    private void ShowToastSuccess(string message, string? outputPath, double durationSeconds) =>
        EnsureToastWindow().ShowSuccess(message, outputPath, durationSeconds);

    private void ShowToastError(string message, double durationSeconds) =>
        EnsureToastWindow().ShowError(message, durationSeconds);

    private void OpenSettingsApp()
    {
        try
        {
            var settingsExe = Path.Combine(AppContext.BaseDirectory, "RadialConvert.Settings.exe");
            if (File.Exists(settingsExe))
            {
                Process.Start(new ProcessStartInfo(settingsExe) { UseShellExecute = true });
            }
            else
            {
                ShowToastError("Файл RadialConvert.Settings.exe не найден рядом с программой.", 4);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to launch Settings app", ex);
        }
    }

    private void ShowDemoMenu()
    {
        var pt = GetAccurateCursorPos();
        var centerX = pt.X;
        var centerY = pt.Y;
        ShowRadialMenu(new ShowMenuRequest
        {
            CursorX = centerX,
            CursorY = centerY,
            Files = ["demo_document.pdf"]
        });
    }

    private static void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(AppLogger.LogDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", AppLogger.LogDirectory) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell open error.
        }
    }

    private static List<string> ParseFilesArg(string[] args)
    {
        var files = new List<string>();
        var capture = false;
        foreach (var arg in args)
        {
            if (arg.Equals("--files", StringComparison.OrdinalIgnoreCase))
            {
                capture = true;
                continue;
            }
            if (arg.Equals("--tray", StringComparison.OrdinalIgnoreCase))
            {
                capture = false;
                continue;
            }
            if (capture && !string.IsNullOrWhiteSpace(arg))
            {
                files.Add(arg);
            }
        }
        return files;
    }
}

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Ipc;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using RadialConvert.Overlay.Services;
using Application = System.Windows.Application;

namespace RadialConvert.Overlay;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Global\RadialConvert_Overlay_SingleInstance";

    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private NamedPipeIpcServer? _ipcServer;
    private GlobalInputMonitor? _inputMonitor;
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
        _overlayWindow.ConversionCancelRequested += (_, _) => _activeConversionCts?.Cancel();

        _trayService = new TrayService(
            onOpenSettings: OpenSettingsApp,
            onShowDemo: ShowDemoMenu,
            onOpenLogs: OpenLogsFolder,
            onExit: () => Shutdown());

        _ipcServer = new NamedPipeIpcServer();
        _ipcServer.MenuRequested += (_, req) => Dispatcher.Invoke(() => ShowRadialMenu(req));
        _ipcServer.Start();

        _inputMonitor = new GlobalInputMonitor(Dispatcher, _settingsService.Current);
        _inputMonitor.HotkeyTriggered += OnGlobalHotkeyTriggered;
        _inputMonitor.DragWheelRequested += OnDragWheelRequested;
        _inputMonitor.GlobalLeftButtonUp += (_, _) => _overlayWindow?.NotifyGlobalMouseUp();
        _settingsService.SettingsChanged += (_, updated) =>
            Dispatcher.BeginInvoke(() => _inputMonitor?.ApplySettings(updated));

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
        _inputMonitor?.Dispose();
        _ipcServer?.Dispose();
        _trayService?.Dispose();
        _settingsService?.Dispose();
        _overlayWindow?.Close();
        _toastWindow?.Close();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void OnGlobalHotkeyTriggered(object? sender, EventArgs e)
    {
        var files = ExplorerSelectionHelper.GetFilesForHotkey();
        if (files.Count == 0)
        {
            ShowToastError("Выделите файл(ы) в Проводнике или скопируйте (Ctrl+C).", 3);
            return;
        }

        var pt = GetAccurateCursorPos();
        ShowRadialMenu(new ShowMenuRequest
        {
            CursorX = pt.X,
            CursorY = pt.Y,
            Files = files
        });
    }

    private void OnDragWheelRequested(object? sender, (int X, int Y) cursor)
    {
        if (_overlayWindow is null) return;
        var selected = ExplorerSelectionHelper.GetSelectedFilesFromForegroundExplorer();
        _overlayWindow.ShowForDragAtCursor(cursor.X, cursor.Y, selected);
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
        string? chosenFilePath = null;
        string? chosenFolderPath = null;

        if (settings.AskWhereToSave && payload.Files.Count > 0)
        {
            // Temporarily hide wheel while native Save/Folder modal dialog is open.
            _overlayWindow?.Hide();

            if (payload.Files.Count == 1 && !string.Equals(payload.Action.Id, "arc-extract", StringComparison.OrdinalIgnoreCase))
            {
                var src = payload.Files[0];
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    Title = $"Сохранить результат ({payload.Action.ShortLabel})",
                    InitialDirectory = Path.GetDirectoryName(src) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    FileName = Path.GetFileNameWithoutExtension(src),
                    OverwritePrompt = settings.ConflictPolicy == ConflictPolicy.Overwrite
                };
                if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FileName))
                {
                    _overlayWindow?.CloseAfterConversion();
                    return;
                }
                chosenFilePath = dlg.FileName;
                chosenFolderPath = Path.GetDirectoryName(chosenFilePath);
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "Выберите папку для сохранения",
                    InitialDirectory = Path.GetDirectoryName(payload.Files[0]) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                };
                if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FolderName))
                {
                    _overlayWindow?.CloseAfterConversion();
                    return;
                }
                chosenFolderPath = dlg.FolderName;
            }

            _overlayWindow?.BeginConversionProgress(payload.Action.ShortLabel);
        }

        double realProgress = 5.0;
        double displayProgress = 5.0;
        var progressReporter = new Progress<double>(pct =>
        {
            if (pct > realProgress)
            {
                realProgress = pct;
            }
        });

        var progressTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        progressTimer.Tick += (_, _) =>
        {
            if (ct.IsCancellationRequested) return;
            if (realProgress > displayProgress + 0.4)
            {
                displayProgress += (realProgress - displayProgress) * 0.35;
            }
            else if (displayProgress < 88.0)
            {
                displayProgress += (88.0 - displayProgress) * 0.045;
            }
            _overlayWindow?.UpdateConversionProgress(displayProgress);
        };
        progressTimer.Start();

        ConversionResult result;
        try
        {
            result = await _conversionService.ConvertAsync(payload.Action, payload.Files, settings, progressReporter, ct);
        }
        finally
        {
            progressTimer.Stop();
        }

        if (ct.IsCancellationRequested)
        {
            _overlayWindow?.CloseAfterConversion();
            return;
        }

        if (result.Success && (chosenFilePath is not null || chosenFolderPath is not null))
        {
            result = RelocateOutputs(result, chosenFilePath, chosenFolderPath, settings.ConflictPolicy);
        }

        if (result.Success)
        {
            _overlayWindow?.UpdateConversionProgress(100);
            await Task.Delay(360);
            _overlayWindow?.CloseAfterConversion();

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
            _overlayWindow?.CloseAfterConversion();
            ShowToastError(result.ErrorMessage ?? "Неизвестная ошибка конвертации.", settings.ToastDurationSeconds + 2);
        }
    }

    private static ConversionResult RelocateOutputs(
        ConversionResult result,
        string? chosenFilePath,
        string? chosenFolderPath,
        ConflictPolicy policy)
    {
        if (result.OutputPaths.Count == 0)
        {
            return result;
        }

        try
        {
            var movedPaths = new List<string>(result.OutputPaths.Count);
            if (result.OutputPaths.Count == 1 && !string.IsNullOrWhiteSpace(chosenFilePath) && File.Exists(result.OutputPaths[0]))
            {
                var src = result.OutputPaths[0];
                var actualExt = Path.GetExtension(src);
                var targetDir = Path.GetDirectoryName(chosenFilePath) ?? Path.GetDirectoryName(src)!;
                var targetName = Path.GetFileNameWithoutExtension(chosenFilePath);
                var desired = Path.Combine(targetDir, targetName + actualExt);
                if (!string.Equals(Path.GetFullPath(src), Path.GetFullPath(desired), StringComparison.OrdinalIgnoreCase))
                {
                    if (policy == ConflictPolicy.AutoSuffix && File.Exists(desired))
                    {
                        desired = OutputPathResolver.ResolveFilePath(Path.Combine(targetDir, targetName + ".tmp"), actualExt, policy);
                    }
                    Directory.CreateDirectory(targetDir);
                    File.Move(src, desired, overwrite: policy == ConflictPolicy.Overwrite);
                }
                movedPaths.Add(desired);
                return ConversionResult.Ok(movedPaths);
            }

            if (!string.IsNullOrWhiteSpace(chosenFolderPath))
            {
                Directory.CreateDirectory(chosenFolderPath);
                foreach (var src in result.OutputPaths)
                {
                    if (File.Exists(src))
                    {
                        var ext = Path.GetExtension(src);
                        var name = Path.GetFileNameWithoutExtension(src);
                        var desired = Path.Combine(chosenFolderPath, Path.GetFileName(src));
                        if (!string.Equals(Path.GetFullPath(src), Path.GetFullPath(desired), StringComparison.OrdinalIgnoreCase))
                        {
                            if (policy == ConflictPolicy.AutoSuffix && File.Exists(desired))
                            {
                                desired = OutputPathResolver.ResolveFilePath(Path.Combine(chosenFolderPath, name + ".tmp"), ext, policy);
                            }
                            File.Move(src, desired, overwrite: policy == ConflictPolicy.Overwrite);
                        }
                        movedPaths.Add(desired);
                    }
                    else if (Directory.Exists(src))
                    {
                        var dirName = Path.GetFileName(src.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        var desiredDir = Path.Combine(chosenFolderPath, dirName);
                        if (!string.Equals(Path.GetFullPath(src), Path.GetFullPath(desiredDir), StringComparison.OrdinalIgnoreCase))
                        {
                            if (Directory.Exists(desiredDir) && policy == ConflictPolicy.AutoSuffix)
                            {
                                desiredDir = OutputPathResolver.ResolveDirectoryPath(Path.Combine(chosenFolderPath, dirName + ".tmp"), "", policy);
                            }
                            else if (Directory.Exists(desiredDir) && policy == ConflictPolicy.Overwrite)
                            {
                                Directory.Delete(desiredDir, recursive: true);
                            }
                            Directory.Move(src, desiredDir);
                        }
                        movedPaths.Add(desiredDir);
                    }
                }
                return movedPaths.Count > 0 ? ConversionResult.Ok(movedPaths) : result;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to relocate converted outputs", ex);
            return ConversionResult.Fail($"Не удалось сохранить в выбранную папку: {ex.Message}");
        }

        return result;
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

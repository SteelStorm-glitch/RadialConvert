using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using RadialConvert.UI;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace RadialConvert.Overlay;

public partial class RadialOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const uint MouseEventFMove = 0x0001;

    private readonly SettingsService _settingsService;
    private readonly DispatcherTimer _dragConfirmTimer;
    private readonly DispatcherTimer _dragNudgeTimer;
    private readonly DispatcherTimer _dragMouseUpTimer;

    private IReadOnlyList<string> _currentFiles = [];
    private bool _isClosingMenu;
    private bool _isDragMode;
    private bool _dragConfirmed;
    private bool _isConverting;
    private int _dragOriginPhysicalX;
    private int _dragOriginPhysicalY;

    public event EventHandler<(RadialAction Action, IReadOnlyList<string> Files)>? ActionChosen;
    public event EventHandler? ConversionCancelRequested;

    public RadialOverlayWindow(SettingsService settingsService)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _settingsService.SettingsChanged += OnSettingsChanged;

        RadialMenu.ActionSelected += OnMenuActionSelected;
        RadialMenu.DismissRequested += (_, _) => DismissMenu();

        _dragConfirmTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _dragConfirmTimer.Tick += (_, _) =>
        {
            _dragConfirmTimer.Stop();
            if (_isDragMode && !_dragConfirmed)
            {
                HideDragImmediate();
            }
        };

        _dragNudgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        _dragNudgeTimer.Tick += (_, _) =>
        {
            _dragNudgeTimer.Stop();
            if (_isDragMode && !_dragConfirmed)
            {
                // Zero-delta move prompts Windows OLE DoDragDrop to hit-test the newly shown drop catcher immediately.
                mouse_event(MouseEventFMove, 0, 0, 0, UIntPtr.Zero);
            }
        };

        // Wait briefly after WM_LBUTTONUP so OLE IDropTarget::Drop can fire and win the race before cleanup hides the window.
        _dragMouseUpTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _dragMouseUpTimer.Tick += (_, _) =>
        {
            _dragMouseUpTimer.Stop();
            if (_isDragMode && IsVisible)
            {
                HideDragImmediate();
            }
        };
    }

    public void ShowAtCursor(int physicalX, int physicalY, IReadOnlyList<string> files)
    {
        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();
        _dragMouseUpTimer.Stop();
        _isClosingMenu = false;
        _isDragMode = false;
        _dragConfirmed = false;
        _isConverting = false;
        _currentFiles = files;

        DragDropCatcher.Visibility = Visibility.Collapsed;
        RadialMenu.SetDragMode(false);
        RadialMenu.Opacity = 1;

        var settings = _settingsService.Current;
        var model = RadialMenuBuilder.Build(files, settings);
        RadialMenu.Configure(model, settings);

        var diameter = PositionWindowAtPhysicalPoint(physicalX, physicalY);
        _ = diameter;

        ShowActivated = true;
        ApplyNoActivateStyle(noActivate: false);

        Show();
        Activate();
        Focus();
        RadialMenu.PlayOpenAnimation();
    }

    public void ShowForDragAtCursor(int physicalX, int physicalY, IReadOnlyList<string> preselectedFiles)
    {
        if (IsVisible && _isDragMode) return;

        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();
        _dragMouseUpTimer.Stop();
        _isClosingMenu = false;
        _isDragMode = true;
        _dragConfirmed = false;
        _isConverting = false;
        _dragOriginPhysicalX = physicalX;
        _dragOriginPhysicalY = physicalY;
        _currentFiles = preselectedFiles;

        var settings = _settingsService.Current;
        var initialFiles = preselectedFiles.Count > 0 ? preselectedFiles : ["file"];
        var model = RadialMenuBuilder.Build(initialFiles, settings);
        RadialMenu.SetDragMode(true);
        RadialMenu.Configure(model, settings);

        var diameter = PositionWindowAtPhysicalPoint(physicalX, physicalY);
        DragDropCatcher.Width = diameter;
        DragDropCatcher.Height = diameter;
        DragDropCatcher.Visibility = Visibility.Visible;

        // Keep visual hidden until OLE DragEnter confirms real FileDrop data (prevents flicker on marquee drags).
        RadialMenu.Opacity = 0;

        ShowActivated = false;
        ApplyNoActivateStyle(noActivate: true);
        Show();

        _dragNudgeTimer.Start();
        _dragConfirmTimer.Start();
    }

    public void NotifyGlobalMouseUp()
    {
        if (_isDragMode && IsVisible)
        {
            _dragMouseUpTimer.Stop();
            _dragMouseUpTimer.Start();
        }
    }

    private double PositionWindowAtPhysicalPoint(int physicalX, int physicalY)
    {
        var (dpiX, dpiY) = GetMonitorDpiScale(physicalX, physicalY);
        var diameter = RadialMenu.TotalDiameter;
        Width = diameter;
        Height = diameter;

        var cursorDipX = physicalX / dpiX;
        var cursorDipY = physicalY / dpiY;

        var screen = Screen.FromPoint(new System.Drawing.Point(physicalX, physicalY));
        var workLeft = screen.WorkingArea.Left / dpiX;
        var workTop = screen.WorkingArea.Top / dpiY;
        var workRight = screen.WorkingArea.Right / dpiX;
        var workBottom = screen.WorkingArea.Bottom / dpiY;

        var targetLeft = cursorDipX - diameter * 0.5;
        var targetTop = cursorDipY - diameter * 0.5;

        // Clamp within monitor working area so expanded outer fan is never clipped.
        targetLeft = Math.Clamp(targetLeft, workLeft, Math.Max(workLeft, workRight - diameter));
        targetTop = Math.Clamp(targetTop, workTop, Math.Max(workTop, workBottom - diameter));

        Left = targetLeft;
        Top = targetTop;
        return diameter;
    }

    private void OnDragCatcherEnter(object sender, DragEventArgs e)
    {
        if (!_isDragMode) return;

        var files = ExtractDropFiles(e);
        if (files.Count == 0)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            HideDragImmediate();
            return;
        }

        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();

        var firstConfirm = !_dragConfirmed;
        _dragConfirmed = true;

        if (firstConfirm || !FilesMatch(_currentFiles, files))
        {
            _currentFiles = files;
            var settings = _settingsService.Current;
            var model = RadialMenuBuilder.Build(files, settings);
            RadialMenu.SetDragMode(true);
            RadialMenu.Configure(model, settings);
        }

        if (firstConfirm)
        {
            AppLogger.Info($"DragDrop Enter confirmed: {files.Count} file(s)");
            RadialMenu.Opacity = 1;
            RadialMenu.PlayOpenAnimation();
        }

        UpdateDragHoverEffects(e);
    }

    private void OnDragCatcherOver(object sender, DragEventArgs e)
    {
        if (!_isDragMode) return;
        UpdateDragHoverEffects(e);
    }

    private void OnDragCatcherLeave(object sender, DragEventArgs e)
    {
        if (!_isDragMode || !IsVisible) return;

        // Check actual physical cursor distance from wheel center before closing, so normal DragLeave cancels cleanly.
        if (GetCursorPos(out var cur))
        {
            var (dpiX, dpiY) = GetMonitorDpiScale(cur.X, cur.Y);
            var centerX = (Left + Width * 0.5) * dpiX;
            var centerY = (Top + Height * 0.5) * dpiY;
            var radiusPx = Width * 0.5 * dpiX;
            var dx = cur.X - centerX;
            var dy = cur.Y - centerY;
            if (dx * dx + dy * dy <= radiusPx * radiusPx)
            {
                return;
            }
        }

        HideDragImmediate();
    }

    private void OnDragCatcherDrop(object sender, DragEventArgs e)
    {
        _dragMouseUpTimer.Stop();
        if (!_isDragMode) return;

        var files = ExtractDropFiles(e);
        if (files.Count == 0)
        {
            files = _currentFiles.ToList();
        }

        var dropPt = e.GetPosition(RadialMenu);
        var action = RadialMenu.GetActionAtPoint(dropPt);
        var copyOrMove = e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.Move;
        e.Effects = action is not null && files.Count > 0 ? copyOrMove : DragDropEffects.None;
        e.Handled = true;

        AppLogger.Info($"DragDrop Drop: files={files.Count}, action={action?.Id ?? "null"}, pt=({dropPt.X:0},{dropPt.Y:0})");

        if (action is not null && files.Count > 0)
        {
            BeginConversionProgress(action.ShortLabel);
            ActionChosen?.Invoke(this, (action, files));
        }
        else
        {
            HideDragImmediate();
        }
    }

    public void BeginConversionProgress(string targetLabel)
    {
        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();
        _dragMouseUpTimer.Stop();
        _isDragMode = false;
        _dragConfirmed = false;
        _isClosingMenu = false;
        _isConverting = true;

        DragDropCatcher.Visibility = Visibility.Collapsed;
        RadialMenu.SetDragMode(false);
        RadialMenu.Opacity = 1;
        RadialMenu.StartConversionProgress(targetLabel);
        ApplyNoActivateStyle(noActivate: false);

        if (!IsVisible)
        {
            Show();
        }
    }

    public void UpdateConversionProgress(double percent)
    {
        if (!_isConverting) return;
        RadialMenu.SetConversionProgress(percent);
    }

    public void CloseAfterConversion()
    {
        _isConverting = false;
        if (!IsVisible)
        {
            RadialMenu.ResetConversionProgress();
            return;
        }

        _isClosingMenu = true;
        RadialMenu.PlayCloseAnimation(() =>
        {
            Hide();
            _isClosingMenu = false;
            RadialMenu.ResetConversionProgress();
        });
    }

    private void UpdateDragHoverEffects(DragEventArgs e)
    {
        var hover = RadialMenu.HandleDragHover(e.GetPosition(RadialMenu));
        var copyOrMove = e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.Move;
        e.Effects = hover.Zone is DragHoverZone.ActionSlice or DragHoverZone.InnerSection
            ? copyOrMove
            : DragDropEffects.None;
        e.Handled = true;
    }

    private static List<string> ExtractDropFiles(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return [];
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] raw) return [];
        return raw.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
    }

    private static bool FilesMatch(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private void HideDragImmediate()
    {
        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();
        _dragMouseUpTimer.Stop();
        _isDragMode = false;
        _dragConfirmed = false;
        _isClosingMenu = false;
        DragDropCatcher.Visibility = Visibility.Collapsed;
        RadialMenu.SetDragMode(false);
        Hide();
    }

    private void ApplyNoActivateStyle(bool noActivate)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        if (noActivate)
            SetWindowLong(hwnd, GwlExStyle, exStyle | WsExNoActivate);
        else
            SetWindowLong(hwnd, GwlExStyle, exStyle & ~WsExNoActivate);
    }

    private void OnSettingsChanged(object? sender, AppSettings updated)
    {
        Dispatcher.Invoke(() =>
        {
            if (IsVisible)
            {
                RadialMenu.UpdateSettingsOnly(updated);
                Width = RadialMenu.TotalDiameter;
                Height = RadialMenu.TotalDiameter;
                if (_isDragMode)
                {
                    DragDropCatcher.Width = RadialMenu.TotalDiameter;
                    DragDropCatcher.Height = RadialMenu.TotalDiameter;
                }
            }
        });
    }

    private void OnMenuActionSelected(object? sender, RadialAction action)
    {
        if (_isClosingMenu || _isDragMode || _isConverting) return;
        var filesSnapshot = _currentFiles.ToList();
        BeginConversionProgress(action.ShortLabel);
        ActionChosen?.Invoke(this, (action, filesSnapshot));
    }

    private void DismissMenu()
    {
        if (_isConverting)
        {
            ConversionCancelRequested?.Invoke(this, EventArgs.Empty);
            CloseAfterConversion();
            return;
        }

        if (_isDragMode)
        {
            HideDragImmediate();
            return;
        }

        if (_isClosingMenu || !IsVisible) return;
        _isClosingMenu = true;

        RadialMenu.PlayCloseAnimation(() =>
        {
            Hide();
            _isClosingMenu = false;
        });
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DismissMenu();
            e.Handled = true;
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isDragMode || _isConverting) return;
        if (IsVisible && !_isClosingMenu)
        {
            DismissMenu();
        }
    }

    private void OnWindowMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        DismissMenu();
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _dragConfirmTimer.Stop();
        _dragNudgeTimer.Stop();
        _dragMouseUpTimer.Stop();
        _settingsService.SettingsChanged -= OnSettingsChanged;
        base.OnClosed(e);
    }

    #region DPI & Win32 P/Invoke

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private static (double ScaleX, double ScaleY) GetMonitorDpiScale(int x, int y)
    {
        try
        {
            var hMon = MonitorFromPoint(new POINT { X = x, Y = y }, 2); // MONITOR_DEFAULTTONEAREST
            if (hMon != IntPtr.Zero && GetDpiForMonitor(hMon, 0, out var dpiX, out var dpiY) == 0)
            {
                return (dpiX / 96.0, dpiY / 96.0);
            }
        }
        catch
        {
            // Fallback to 96 DPI.
        }
        return (1.0, 1.0);
    }

    #endregion
}

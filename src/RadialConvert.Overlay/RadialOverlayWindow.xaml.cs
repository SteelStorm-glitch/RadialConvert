using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace RadialConvert.Overlay;

public partial class RadialOverlayWindow : Window
{
    private readonly SettingsService _settingsService;
    private IReadOnlyList<string> _currentFiles = [];
    private bool _isClosingMenu;

    public event EventHandler<(RadialAction Action, IReadOnlyList<string> Files)>? ActionChosen;

    public RadialOverlayWindow(SettingsService settingsService)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _settingsService.SettingsChanged += OnSettingsChanged;

        RadialMenu.ActionSelected += OnMenuActionSelected;
        RadialMenu.DismissRequested += (_, _) => DismissMenu();
    }

    public void ShowAtCursor(int physicalX, int physicalY, IReadOnlyList<string> files)
    {
        _isClosingMenu = false;
        _currentFiles = files;

        var settings = _settingsService.Current;
        var model = RadialMenuBuilder.Build(files, settings);
        RadialMenu.Configure(model, settings);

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

        Show();
        Activate();
        Focus();
        RadialMenu.PlayOpenAnimation();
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
            }
        });
    }

    private void OnMenuActionSelected(object? sender, RadialAction action)
    {
        if (_isClosingMenu) return;
        _isClosingMenu = true;
        var filesSnapshot = _currentFiles.ToList();

        RadialMenu.PlayCloseAnimation(() =>
        {
            Hide();
            _isClosingMenu = false;
            ActionChosen?.Invoke(this, (action, filesSnapshot));
        });
    }

    private void DismissMenu()
    {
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
        _settingsService.SettingsChanged -= OnSettingsChanged;
        base.OnClosed(e);
    }

    #region DPI P/Invoke

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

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

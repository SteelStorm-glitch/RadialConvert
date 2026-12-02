using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Overlay.Services;

/// <summary>
/// Manages global hotkey registration and low-level drag+modifier detection without blocking normal input.
/// </summary>
public sealed class GlobalInputMonitor : IDisposable
{
    private const int HotkeyId = 0x5243; // 'RC'
    private const int WmHotkey = 0x0312;
    private const int WhKeyboardLl = 13;
    private const int WhMouseLl = 14;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmMouseMove = 0x0200;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12; // Alt
    private const int VkLShift = 0xA0;
    private const int VkRShift = 0xA1;
    private const int VkLControl = 0xA2;
    private const int VkRControl = 0xA3;
    private const int VkLMenu = 0xA4;
    private const int VkRMenu = 0xA5;

    private const int DragThresholdSq = 12 * 12;

    private readonly Dispatcher _dispatcher;
    private HwndSource? _hwndSource;
    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;

    // Keep delegates pinned for the lifetime of the hooks.
    private readonly LowLevelHookProc _mouseProc;
    private readonly LowLevelHookProc _keyboardProc;

    private AppSettings _settings;
    private bool _hotkeyRegistered;
    private bool _isLeftDown;
    private bool _dragTriggeredForPress;
    private POINT _downPt;

    public event EventHandler? HotkeyTriggered;
    public event EventHandler<(int X, int Y)>? DragWheelRequested;
    public event EventHandler? GlobalLeftButtonUp;

    public GlobalInputMonitor(Dispatcher dispatcher, AppSettings initialSettings)
    {
        _dispatcher = dispatcher;
        _settings = initialSettings.Clone();
        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;

        var parameters = new HwndSourceParameters("RadialConvert_InputMonitor")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            Width = 0,
            Height = 0
        };
        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);

        ApplySettings(_settings);
    }

    public void ApplySettings(AppSettings updated)
    {
        _settings = updated.Clone();
        UpdateHotkeyRegistration();
        UpdateHooksState();
    }

    private void UpdateHotkeyRegistration()
    {
        if (_hwndSource is null) return;
        var hwnd = _hwndSource.Handle;

        if (_hotkeyRegistered)
        {
            UnregisterHotKey(hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }

        if (!_settings.HotkeyEnabled) return;

        if (HotkeyParser.TryParse(_settings.HotkeyGesture, out var parsed))
        {
            _hotkeyRegistered = RegisterHotKey(
                hwnd,
                HotkeyId,
                parsed.Modifiers | HotkeyParser.ModNoRepeat,
                parsed.VirtualKey);
            if (!_hotkeyRegistered)
            {
                AppLogger.Error($"RegisterHotKey failed for '{_settings.HotkeyGesture}' (err={Marshal.GetLastWin32Error()})");
            }
        }
    }

    private void UpdateHooksState()
    {
        if (_settings.DragDropWheelEnabled)
        {
            EnsureHooksInstalled();
        }
        else
        {
            UninstallHooks();
        }
    }

    private void EnsureHooksInstalled()
    {
        using var proc = Process.GetCurrentProcess();
        using var mod = proc.MainModule;
        var hMod = mod is not null ? GetModuleHandle(mod.ModuleName) : IntPtr.Zero;

        if (_mouseHook == IntPtr.Zero)
        {
            _mouseHook = SetWindowsHookEx(WhMouseLl, _mouseProc, hMod, 0);
        }
        if (_keyboardHook == IntPtr.Zero)
        {
            _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, hMod, 0);
        }
    }

    private void UninstallHooks()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
        _isLeftDown = false;
        _dragTriggeredForPress = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyTriggered?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = wParam.ToInt32();
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

            if (msg == WmLButtonDown)
            {
                _isLeftDown = true;
                _dragTriggeredForPress = false;
                _downPt = info.pt;
            }
            else if (msg == WmLButtonUp)
            {
                var wasDown = _isLeftDown;
                var wasTriggered = _dragTriggeredForPress;
                _isLeftDown = false;
                _dragTriggeredForPress = false;

                if (wasDown && wasTriggered)
                {
                    _dispatcher.BeginInvoke(() => GlobalLeftButtonUp?.Invoke(this, EventArgs.Empty));
                }
            }
            else if (msg == WmMouseMove && _isLeftDown && !_dragTriggeredForPress && _settings.DragDropWheelEnabled)
            {
                TryTriggerDragWheel(info.pt);
            }
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _isLeftDown && !_dragTriggeredForPress && _settings.DragDropWheelEnabled)
        {
            var msg = wParam.ToInt32();
            if (msg == WmKeyDown || msg == WmSysKeyDown)
            {
                var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (IsModifierVirtualKey((int)kb.vkCode) && GetCursorPos(out var pt))
                {
                    TryTriggerDragWheel(pt);
                }
            }
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private void TryTriggerDragWheel(POINT pt)
    {
        var dx = pt.X - _downPt.X;
        var dy = pt.Y - _downPt.Y;
        if (dx * dx + dy * dy < DragThresholdSq)
        {
            return;
        }

        if (!IsConfiguredModifierDown(_settings.DragModifier))
        {
            return;
        }

        var fgClass = ExplorerSelectionHelper.GetForegroundWindowClass();
        if (!ExplorerSelectionHelper.IsExplorerOrDesktopClass(fgClass))
        {
            return;
        }

        _dragTriggeredForPress = true;
        var x = pt.X;
        var y = pt.Y;
        _dispatcher.BeginInvoke(() => DragWheelRequested?.Invoke(this, (x, y)));
    }

    private static bool IsConfiguredModifierDown(DragModifierKey mod) => mod switch
    {
        DragModifierKey.Ctrl => IsKeyDown(VkControl),
        DragModifierKey.Alt => IsKeyDown(VkMenu),
        DragModifierKey.Shift => IsKeyDown(VkShift),
        DragModifierKey.CtrlShift => IsKeyDown(VkControl) && IsKeyDown(VkShift),
        _ => IsKeyDown(VkControl)
    };

    private static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static bool IsModifierVirtualKey(int vk) =>
        vk is VkControl or VkLControl or VkRControl or
              VkMenu or VkLMenu or VkRMenu or
              VkShift or VkLShift or VkRShift;

    public void Dispose()
    {
        UninstallHooks();
        if (_hwndSource is not null)
        {
            if (_hotkeyRegistered)
            {
                UnregisterHotKey(_hwndSource.Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }

    #region Native P/Invoke

    private delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    #endregion
}

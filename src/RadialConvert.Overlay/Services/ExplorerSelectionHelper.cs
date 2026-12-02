using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Overlay.Services;

/// <summary>
/// Reads selected file paths from the active Windows Explorer window (including Win11 tabs) or clipboard.
/// </summary>
public static class ExplorerSelectionHelper
{
    private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? ppvObject);
    }

    [ComImport]
    [Guid("00000114-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        [PreserveSig]
        int GetWindow(out IntPtr phwnd);

        [PreserveSig]
        int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);
    }

    public static string GetForegroundWindowClass()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return "";
        var sb = new StringBuilder(128);
        return GetClassName(fg, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    public static bool IsExplorerOrDesktopClass(string className) =>
        className.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
        className.Equals("ExploreWClass", StringComparison.OrdinalIgnoreCase) ||
        className.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
        className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase);

    public static List<string> GetFilesForHotkey()
    {
        var selected = GetSelectedFilesFromForegroundExplorer();
        if (selected.Count > 0)
        {
            return selected;
        }

        try
        {
            if (System.Windows.Clipboard.ContainsFileDropList())
            {
                var drops = System.Windows.Clipboard.GetFileDropList();
                var list = new List<string>(drops.Count);
                foreach (var item in drops)
                {
                    if (!string.IsNullOrWhiteSpace(item) && File.Exists(item))
                    {
                        list.Add(item);
                    }
                }
                return list;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Clipboard file drop read failed", ex);
        }

        return [];
    }

    public static List<string> GetSelectedFilesFromForegroundExplorer()
    {
        var result = new List<string>();
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return result;

        var cls = GetForegroundWindowClass();
        if (!cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
            !cls.Equals("ExploreWClass", StringComparison.OrdinalIgnoreCase))
        {
            return result;
        }

        var activeTabHwnd = FindWindowEx(fg, IntPtr.Zero, "ShellTabWindowClass", null);
        object? shellApp = null;
        object? windows = null;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return result;

            shellApp = Activator.CreateInstance(shellType);
            if (shellApp is null) return result;

            dynamic dynShell = shellApp;
            windows = dynShell.Windows();
            if (windows is null) return result;

            dynamic dynWindows = windows;
            int count = (int)dynWindows.Count;

            object? fallbackMatch = null;
            for (var i = 0; i < count; i++)
            {
                object? win = null;
                try
                {
                    win = dynWindows.Item(i);
                    if (win is null) continue;
                    dynamic dynWin = win;
                    long winHwnd = (long)dynWin.HWND;
                    if (winHwnd != fg.ToInt64()) continue;

                    fallbackMatch ??= win;

                    if (activeTabHwnd == IntPtr.Zero || MatchesTabWindow(win, activeTabHwnd))
                    {
                        ExtractSelectedFilesFromShellWindow(win, result);
                        return result;
                    }
                }
                catch
                {
                    // Ignore transient shell windows (IE/closing tabs).
                }
                finally
                {
                    if (win is not null && !ReferenceEquals(win, fallbackMatch) && Marshal.IsComObject(win))
                    {
                        Marshal.ReleaseComObject(win);
                    }
                }
            }

            if (fallbackMatch is not null)
            {
                ExtractSelectedFilesFromShellWindow(fallbackMatch, result);
                if (Marshal.IsComObject(fallbackMatch))
                {
                    Marshal.ReleaseComObject(fallbackMatch);
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to query Explorer selection", ex);
        }
        finally
        {
            if (windows is not null && Marshal.IsComObject(windows)) Marshal.ReleaseComObject(windows);
            if (shellApp is not null && Marshal.IsComObject(shellApp)) Marshal.ReleaseComObject(shellApp);
        }

        return result;
    }

    private static bool MatchesTabWindow(object shellWindow, IntPtr activeTabHwnd)
    {
        try
        {
            if (shellWindow is not IServiceProvider sp) return false;
            var sid = SidSTopLevelBrowser;
            var iid = IidIShellBrowser;
            if (sp.QueryService(ref sid, ref iid, out var browser) != 0 || browser is null) return false;
            try
            {
                if (browser is IOleWindow oleWin && oleWin.GetWindow(out var tabHwnd) == 0)
                {
                    return tabHwnd == activeTabHwnd;
                }
            }
            finally
            {
                if (Marshal.IsComObject(browser)) Marshal.ReleaseComObject(browser);
            }
        }
        catch
        {
            // Ignore QI mismatch.
        }
        return false;
    }

    private static void ExtractSelectedFilesFromShellWindow(object shellWindow, List<string> target)
    {
        object? doc = null;
        object? items = null;
        try
        {
            dynamic dynWin = shellWindow;
            doc = dynWin.Document;
            if (doc is null) return;

            dynamic dynDoc = doc;
            items = dynDoc.SelectedItems();
            if (items is null) return;

            dynamic dynItems = items;
            int itemCount = (int)dynItems.Count;
            for (var i = 0; i < itemCount; i++)
            {
                object? item = null;
                try
                {
                    item = dynItems.Item(i);
                    if (item is null) continue;
                    dynamic dynItem = item;
                    string path = (string)dynItem.Path;
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        target.Add(path);
                    }
                }
                finally
                {
                    if (item is not null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
                }
            }
        }
        finally
        {
            if (items is not null && Marshal.IsComObject(items)) Marshal.ReleaseComObject(items);
            if (doc is not null && Marshal.IsComObject(doc)) Marshal.ReleaseComObject(doc);
        }
    }
}

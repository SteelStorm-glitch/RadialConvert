using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace RadialConvert.Overlay;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;

    public TrayService(
        Action onOpenSettings,
        Action onShowDemo,
        Action onOpenLogs,
        Action onExit)
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Настройки и кастомизация...", null, (_, _) => RunOnUi(onOpenSettings));
        _menu.Items.Add("Демо кругового меню", null, (_, _) => RunOnUi(onShowDemo));
        _menu.Items.Add("Открыть папку логов", null, (_, _) => RunOnUi(onOpenLogs));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Выход", null, (_, _) => RunOnUi(onExit));

        _notifyIcon = new NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "RadialConvert — радиальный конвертер",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => RunOnUi(onOpenSettings);
    }

    private static void RunOnUi(Action action) =>
        Application.Current.Dispatcher.BeginInvoke(action);

    private static Icon LoadAppIcon()
    {
        try
        {
            var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo is not null)
            {
                using var s = streamInfo.Stream;
                return new Icon(s);
            }
        }
        catch
        {
            // Fallback below.
        }
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
    }
}

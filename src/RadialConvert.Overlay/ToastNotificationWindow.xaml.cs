using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;

namespace RadialConvert.Overlay;

public partial class ToastNotificationWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private string? _targetOutputPath;

    public ToastNotificationWindow()
    {
        InitializeComponent();
        _autoCloseTimer = new DispatcherTimer();
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            FadeOutAndHide();
        };
    }

    public void ShowProgress(string message)
    {
        _autoCloseTimer.Stop();
        _targetOutputPath = null;
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(79, 140, 255));
        MessageText.Text = message;
        ProgressBar.Visibility = Visibility.Visible;
        RevealBtn.Visibility = Visibility.Collapsed;
        ShowPositioned();
    }

    public void ShowSuccess(string message, string? outputPath, double durationSeconds)
    {
        _autoCloseTimer.Stop();
        _targetOutputPath = outputPath;
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(56, 203, 137));
        MessageText.Text = message;
        ProgressBar.Visibility = Visibility.Collapsed;
        RevealBtn.Visibility = !string.IsNullOrEmpty(outputPath) && (File.Exists(outputPath) || Directory.Exists(outputPath))
            ? Visibility.Visible
            : Visibility.Collapsed;

        ShowPositioned();
        _autoCloseTimer.Interval = TimeSpan.FromSeconds(Math.Max(1.5, durationSeconds));
        _autoCloseTimer.Start();
    }

    public void ShowError(string message, double durationSeconds)
    {
        _autoCloseTimer.Stop();
        _targetOutputPath = null;
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(242, 92, 102));
        MessageText.Text = message;
        ProgressBar.Visibility = Visibility.Collapsed;
        RevealBtn.Visibility = Visibility.Collapsed;

        ShowPositioned();
        _autoCloseTimer.Interval = TimeSpan.FromSeconds(Math.Max(2.5, durationSeconds));
        _autoCloseTimer.Start();
    }

    private void ShowPositioned()
    {
        UpdateLayout();
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 16;
        Top = workArea.Bottom - ActualHeight - 16;

        if (!IsVisible)
        {
            Opacity = 0;
            Show();
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }
        else
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        }
    }

    private void FadeOutAndHide()
    {
        var anim = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(180));
        anim.Completed += (_, _) => Hide();
        BeginAnimation(OpacityProperty, anim);
    }

    private void OnRevealClicked(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_targetOutputPath)) return;
        try
        {
            var arg = File.Exists(_targetOutputPath)
                ? $"/select,\"{_targetOutputPath}\""
                : $"\"{_targetOutputPath}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", arg) { UseShellExecute = true });
        }
        catch
        {
            // Ignore explorer launch errors.
        }
        _autoCloseTimer.Stop();
        FadeOutAndHide();
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        FadeOutAndHide();
    }
}

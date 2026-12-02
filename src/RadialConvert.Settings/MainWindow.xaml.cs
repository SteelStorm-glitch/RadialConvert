using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Updates;
using Path = System.IO.Path;

namespace RadialConvert.Settings;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly GitHubUpdateService _updateService = new();
    private readonly DispatcherTimer _saveDebounce;
    private readonly Dictionary<string, Border> _presetCardBorders = new(StringComparer.OrdinalIgnoreCase);
    private AppSettings _working = new();
    private UpdateCheckResult? _pendingUpdate;
    private bool _isLoadingUi = true;
    private bool _isRecordingHotkey;
    private int _currentTabIndex;

    public MainWindow()
    {
        _settingsService = new SettingsService(enableWatcher: false);
        _working = _settingsService.Current.Clone();

        _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _saveDebounce.Tick += (_, _) =>
        {
            _saveDebounce.Stop();
            _settingsService.Save(_working);
            SaveStatusText.Text = $"Сохранено ({DateTime.Now:HH:mm:ss}) — применено на лету";
        };

        InitializeComponent();
        SourceInitialized += (_, _) => ApplyWindows11LiquidBackdrop();
        StateChanged += (_, _) =>
        {
            RootGrid.Margin = WindowState == WindowState.Maximized
                ? new Thickness(7)
                : new Thickness(0);
        };

        BuildThemePresetGallery();
        BuildActionCheckboxes();
        LoadSettingsIntoUi();
        UpdatePreviewStageAtmosphere();
        RefreshPreviewMenu(playAnimation: true);
        RefreshSystemStatus();

        if (_working.AutoCheckUpdates && GitHubUpdateService.IsValidRepoSlug(_working.GitHubRepository))
        {
            _ = CheckUpdatesAsync(silentWhenUpToDate: true);
        }
    }

    private void ApplyWindows11LiquidBackdrop()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int darkMode = 1;
            DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));

            int cornerPref = 2;
            DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int));

            int backdropType = 3; // DWMSBT_TRANSIENTWINDOW
            DwmSetWindowAttribute(hwnd, 38, ref backdropType, sizeof(int));
        }
        catch
        {
            // Ignore on unsupported OS builds.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void BuildThemePresetGallery()
    {
        ThemePresetsGrid.Children.Clear();
        _presetCardBorders.Clear();

        foreach (var preset in ThemePresets.All)
        {
            var stack = new StackPanel
            {
                Margin = new Thickness(4, 0, 4, 10),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var card = new Border
            {
                Height = 56,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                ClipToBounds = true,
                Child = BuildPresetThumbnail(preset)
            };

            var label = new TextBlock
            {
                Text = preset.Name,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(210, 220, 240)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            };

            stack.Children.Add(card);
            stack.Children.Add(label);
            stack.MouseLeftButtonUp += (_, _) => ApplyThemePreset(preset);

            _presetCardBorders[preset.Id] = card;
            ThemePresetsGrid.Children.Add(stack);
        }
    }

    private static Grid BuildPresetThumbnail(ThemePreset preset)
    {
        var top = ParseColorOrDefault(preset.SurfaceTopHex, Color.FromRgb(40, 48, 66));
        var bot = ParseColorOrDefault(preset.SurfaceBottomHex, Color.FromRgb(18, 22, 32));
        var accent = ParseColorOrDefault(preset.AccentHex, Color.FromRgb(79, 140, 255));

        var g = new Grid
        {
            Background = new LinearGradientBrush(top, bot, new Point(0, 0), new Point(1, 1))
        };

        // Seasonal decorative artwork matching the visual preset style
        if (preset.SeasonTag == "spring")
        {
            AddDot(g, 8, 22, 10, Color.FromRgb(178, 126, 255));
            AddDot(g, 16, 30, 8, Color.FromRgb(255, 132, 194));
            AddDot(g, 66, 20, 11, Color.FromRgb(255, 198, 92));
            AddDot(g, 58, 34, 8, Color.FromRgb(132, 232, 168));
        }
        else if (preset.SeasonTag == "summer")
        {
            AddDot(g, 10, 8, 14, Color.FromRgb(255, 206, 86)); // sun
            g.Children.Add(new Border
            {
                Height = 16,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(180, 26, 134, 212))
            });
            g.Children.Add(new Border
            {
                Width = 34,
                Height = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(12, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(224, 188, 126))
            });
        }
        else if (preset.SeasonTag == "autumn")
        {
            AddDot(g, 12, 10, 9, Color.FromRgb(255, 138, 62));
            AddDot(g, 62, 12, 10, Color.FromRgb(234, 96, 48));
            AddDot(g, 38, 36, 8, Color.FromRgb(255, 180, 72));
        }
        else if (preset.SeasonTag == "winter")
        {
            AddDot(g, 14, 10, 4, Colors.White);
            AddDot(g, 64, 14, 5, Colors.White);
            AddDot(g, 24, 34, 4, Colors.White);
            AddDot(g, 52, 30, 3.5, Colors.White);
            g.Children.Add(new Border
            {
                Height = 11,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(230, 228, 240, 255))
            });
        }

        // Mini radial wheel preview (center glass hub + ring + glowing fan accent)
        var wheel = new Grid
        {
            Width = 38,
            Height = 38,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var outerAccent = new Ellipse
        {
            Width = 36,
            Height = 36,
            Stroke = new SolidColorBrush(Color.FromArgb(200, accent.R, accent.G, accent.B)),
            StrokeThickness = 2.6,
            StrokeDashArray = [2.6, 8.0],
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(-110)
        };
        wheel.Children.Add(outerAccent);

        var ringBg = new Ellipse
        {
            Width = 28,
            Height = 28,
            Fill = new SolidColorBrush(preset.IsLightText
                ? Color.FromArgb(180, 14, 18, 28)
                : Color.FromArgb(230, 236, 242, 250)),
            Stroke = new SolidColorBrush(preset.IsLightText
                ? Color.FromArgb(120, 255, 255, 255)
                : Color.FromArgb(150, 150, 168, 198)),
            StrokeThickness = 1.4
        };
        wheel.Children.Add(ringBg);

        var centerDot = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = new SolidColorBrush(accent),
            Stroke = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
            StrokeThickness = 0.8
        };
        wheel.Children.Add(centerDot);

        g.Children.Add(wheel);

        return g;
    }

    private static void AddDot(Grid parent, double left, double top, double size, Color c)
    {
        parent.Children.Add(new Ellipse
        {
            Width = size,
            Height = size,
            Fill = new SolidColorBrush(c),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(left, top, 0, 0),
            Opacity = 0.88
        });
    }

    private static Color ParseColorOrDefault(string hex, Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c) return c;
        }
        catch { /* fallback */ }
        return fallback;
    }

    private void ApplyThemePreset(ThemePreset preset)
    {
        _isLoadingUi = true;
        try
        {
            _working.ThemePresetId = preset.Id;
            _working.Theme = preset.BaseMode;
            _working.AccentColor = preset.AccentHex;
            _working.BackgroundOpacity = preset.Opacity;

            AccentHexBox.Text = preset.AccentHex;
            OpacitySlider.Value = preset.Opacity;
            UpdateSliderLabels();
            HighlightActivePresetCard();
        }
        finally
        {
            _isLoadingUi = false;
        }

        PreviewRadialMenu.UpdateSettingsOnly(_working);
        UpdatePreviewStageAtmosphere();
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void UpdatePreviewStageAtmosphere()
    {
        if (StageBackdropBorder is null || StageOrbPrimary is null || StageOrbSecondary is null) return;

        var preset = ThemePresets.FindById(_working.ThemePresetId);
        var accent = ParseColorOrDefault(_working.AccentColor, Color.FromRgb(79, 140, 255));
        var top = preset is not null ? ParseColorOrDefault(preset.SurfaceTopHex, Color.FromRgb(16, 26, 54)) : Color.FromRgb(16, 26, 54);
        var bot = preset is not null ? ParseColorOrDefault(preset.SurfaceBottomHex, Color.FromRgb(11, 31, 49)) : Color.FromRgb(11, 31, 49);

        if (preset is not null && !preset.IsLightText)
        {
            StageBackdropBorder.Background = new LinearGradientBrush(
                Color.FromRgb(215, 225, 240),
                Color.FromRgb(186, 202, 226),
                new Point(0, 0),
                new Point(1, 1));
        }
        else
        {
            StageBackdropBorder.Background = new LinearGradientBrush(
                Color.FromArgb(255, (byte)(top.R / 2 + 8), (byte)(top.G / 2 + 10), (byte)(top.B / 2 + 22)),
                Color.FromArgb(255, (byte)(bot.R / 2 + 6), (byte)(bot.G / 2 + 8), (byte)(bot.B / 2 + 18)),
                new Point(0, 0),
                new Point(1, 1));
        }

        var g1 = new RadialGradientBrush();
        g1.GradientStops.Add(new GradientStop(Color.FromArgb(255, accent.R, accent.G, accent.B), 0));
        g1.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1));
        StageOrbPrimary.Fill = g1;
    }

    private void HighlightActivePresetCard()
    {
        var accent = ParseColorOrDefault(_working.AccentColor, Color.FromRgb(79, 140, 255));
        foreach (var (id, border) in _presetCardBorders)
        {
            var isActive = id.Equals(_working.ThemePresetId, StringComparison.OrdinalIgnoreCase);
            border.BorderBrush = isActive
                ? new SolidColorBrush(accent)
                : new SolidColorBrush(Color.FromArgb(65, 255, 255, 255));
            border.BorderThickness = new Thickness(isActive ? 2.5 : 1.2);
        }
    }

    private void BuildActionCheckboxes()
    {
        FormatsCheckPanel.Children.Clear();
        var chipStyle = TryFindResource("FormatChipCheck") as Style;

        foreach (var action in RadialMenuBuilder.GetAllConfigurableActions(_working))
        {
            var cb = new CheckBox
            {
                Content = action.Label,
                Tag = action.Id,
                Style = chipStyle,
                IsChecked = !_working.DisabledActionIds.Contains(action.Id, StringComparer.OrdinalIgnoreCase)
            };
            cb.Checked += OnActionToggleChanged;
            cb.Unchecked += OnActionToggleChanged;
            FormatsCheckPanel.Children.Add(cb);
        }
    }

    private void LoadSettingsIntoUi()
    {
        _isLoadingUi = true;
        try
        {
            AccentHexBox.Text = _working.AccentColor;
            InnerRadiusSlider.Value = _working.InnerRadius;
            RingThicknessSlider.Value = _working.RingThickness;
            OpacitySlider.Value = _working.BackgroundOpacity;
            FontSizeSlider.Value = _working.FontSize;

            AnimSmoothRadio.IsChecked = _working.AnimationSpeed == AnimationSpeedMode.Smooth;
            AnimFastRadio.IsChecked = _working.AnimationSpeed == AnimationSpeedMode.Fast;
            AnimOffRadio.IsChecked = _working.AnimationSpeed == AnimationSpeedMode.Off;

            FanHoverRadio.IsChecked = _working.FanTriggerMode == FanTriggerMode.HoverOrClick;
            FanClickRadio.IsChecked = _working.FanTriggerMode == FanTriggerMode.ClickOnly;
            HoverDelaySlider.Value = _working.HoverDelayMs;

            HotkeyEnabledCheck.IsChecked = _working.HotkeyEnabled;
            HotkeyRecorderBtn.Content = FormatHotkeyDisplay(_working.HotkeyGesture);
            DragWheelEnabledCheck.IsChecked = _working.DragDropWheelEnabled;
            DragModCtrlRadio.IsChecked = _working.DragModifier == DragModifierKey.Ctrl;
            DragModAltRadio.IsChecked = _working.DragModifier == DragModifierKey.Alt;
            DragModShiftRadio.IsChecked = _working.DragModifier == DragModifierKey.Shift;
            DragModCtrlShiftRadio.IsChecked = _working.DragModifier == DragModifierKey.CtrlShift;

            ConflictSuffixRadio.IsChecked = _working.ConflictPolicy == ConflictPolicy.AutoSuffix;
            ConflictOverwriteRadio.IsChecked = _working.ConflictPolicy == ConflictPolicy.Overwrite;
            AskSaveLocationCheck.IsChecked = _working.AskWhereToSave;
            ToastDurationSlider.Value = _working.ToastDurationSeconds;

            JpgQualitySlider.Value = _working.JpegQuality;
            WebpQualitySlider.Value = _working.WebpQuality;
            Dpi150Radio.IsChecked = _working.PdfRenderDpi <= 165;
            Dpi200Radio.IsChecked = _working.PdfRenderDpi > 165 && _working.PdfRenderDpi <= 250;
            Dpi300Radio.IsChecked = _working.PdfRenderDpi > 250;

            AutostartCheck.IsChecked = _working.StartWithWindows;
            AutoCheckUpdatesCheck.IsChecked = _working.AutoCheckUpdates;
            CurrentVersionLabel.Text = $"Текущая версия: v{AppVersion.CurrentString}";

            foreach (var child in FormatsCheckPanel.Children.OfType<CheckBox>())
            {
                if (child.Tag is string id)
                {
                    child.IsChecked = !_working.DisabledActionIds.Contains(id, StringComparer.OrdinalIgnoreCase);
                }
            }

            HighlightActivePresetCard();
            UpdateSliderLabels();
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void UpdateSliderLabels()
    {
        InnerRadiusLabel.Text = $"{_working.InnerRadius:0} px";
        RingThicknessLabel.Text = $"{_working.RingThickness:0} px";
        OpacityLabel.Text = $"{_working.BackgroundOpacity * 100:0}%";
        FontSizeLabel.Text = $"{_working.FontSize:0.0} pt";
        HoverDelayLabel.Text = $"{_working.HoverDelayMs} мс";
        ToastDurationLabel.Text = $"{_working.ToastDurationSeconds:0.0} сек";
        JpgQualityLabel.Text = $"{_working.JpegQuality}%";
        WebpQualityLabel.Text = $"{_working.WebpQuality}%";
    }

    private void ReadUiIntoSettings()
    {
        _working.InnerRadius = InnerRadiusSlider.Value;
        _working.RingThickness = RingThicknessSlider.Value;
        _working.BackgroundOpacity = Math.Round(OpacitySlider.Value, 2);
        _working.FontSize = FontSizeSlider.Value;

        _working.AnimationSpeed = AnimFastRadio.IsChecked == true ? AnimationSpeedMode.Fast
            : AnimOffRadio.IsChecked == true ? AnimationSpeedMode.Off
            : AnimationSpeedMode.Smooth;

        _working.FanTriggerMode = FanClickRadio.IsChecked == true ? FanTriggerMode.ClickOnly : FanTriggerMode.HoverOrClick;
        _working.HoverDelayMs = (int)Math.Round(HoverDelaySlider.Value);
        _working.HotkeyEnabled = HotkeyEnabledCheck.IsChecked == true;
        _working.DragDropWheelEnabled = DragWheelEnabledCheck.IsChecked == true;
        _working.DragModifier = DragModAltRadio.IsChecked == true ? DragModifierKey.Alt
            : DragModShiftRadio.IsChecked == true ? DragModifierKey.Shift
            : DragModCtrlShiftRadio.IsChecked == true ? DragModifierKey.CtrlShift
            : DragModifierKey.Ctrl;
        _working.ConflictPolicy = ConflictOverwriteRadio.IsChecked == true ? ConflictPolicy.Overwrite : ConflictPolicy.AutoSuffix;
        _working.AskWhereToSave = AskSaveLocationCheck.IsChecked == true;
        _working.ToastDurationSeconds = ToastDurationSlider.Value;

        _working.JpegQuality = (int)Math.Round(JpgQualitySlider.Value);
        _working.WebpQuality = (int)Math.Round(WebpQualitySlider.Value);
        _working.PdfRenderDpi = Dpi300Radio.IsChecked == true ? 300 : Dpi150Radio.IsChecked == true ? 150 : 200;
        _working.AutoCheckUpdates = AutoCheckUpdatesCheck.IsChecked == true;

        UpdateSliderLabels();
    }

    private void ScheduleSaveAndRefresh()
    {
        if (_isLoadingUi || !IsLoaded || _saveDebounce is null) return;
        ReadUiIntoSettings();
        PreviewRadialMenu.UpdateSettingsOnly(_working);
        UpdatePreviewStageAtmosphere();
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private string GetSelectedSampleFile()
    {
        if (SampleDocxRadio?.IsChecked == true) return "report.docx";
        if (SamplePngRadio?.IsChecked == true) return "photo.png";
        if (SampleMp4Radio?.IsChecked == true) return "clip.mp4";
        if (SampleZipRadio?.IsChecked == true) return "archive.zip";
        return "document.pdf";
    }

    private void RefreshPreviewMenu(bool playAnimation)
    {
        var sample = GetSelectedSampleFile();
        var model = RadialMenuBuilder.Build([sample], _working);
        PreviewRadialMenu.Configure(model, _working);
        PreviewRadialMenu.OpenSectionForPreview(0);

        PreviewRadialMenu.ActionSelected -= OnPreviewActionSelected;
        PreviewRadialMenu.ActionSelected += OnPreviewActionSelected;

        if (playAnimation)
        {
            PreviewRadialMenu.PlayOpenAnimation();
        }
    }

    private void OnSampleChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshPreviewMenu(playAnimation: true);
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || PageAppearance is null) return;

        var targetIndex = sender == TabBehaviorRadio ? 1
            : sender == TabFormatsRadio ? 2
            : sender == TabSystemRadio ? 3
            : 0;

        if (targetIndex == _currentTabIndex) return;
        var slideFrom = targetIndex > _currentTabIndex ? 18.0 : -18.0;
        _currentTabIndex = targetIndex;

        ScrollViewer[] pages = [PageAppearance, PageBehavior, PageFormats, PageSystem];
        for (var i = 0; i < pages.Length; i++)
        {
            var page = pages[i];
            if (i == targetIndex)
            {
                page.Visibility = Visibility.Visible;
                page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
                if (page.RenderTransform is TranslateTransform tt)
                {
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(slideFrom, 0, TimeSpan.FromMilliseconds(240))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }
            }
            else
            {
                page.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnPreviewActionSelected(object? sender, RadialAction action)
    {
        PreviewActionFeedback.Text = $"Тест: выбран формат «{action.Label}» — {action.Description}";
    }

    private void OnAnySettingChanged(object sender, RoutedEventArgs e) => ScheduleSaveAndRefresh();

    private void OnHotkeyRecorderClick(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = true;
        HotkeyRecorderBtn.Content = "Нажмите комбинацию... (Esc — отмена)";
        HotkeyRecorderBtn.Focus();
    }

    private void OnHotkeyRecorderLostFocus(object sender, RoutedEventArgs e)
    {
        if (_isRecordingHotkey)
        {
            _isRecordingHotkey = false;
            HotkeyRecorderBtn.Content = FormatHotkeyDisplay(_working.HotkeyGesture);
        }
    }

    private void OnHotkeyResetClick(object sender, RoutedEventArgs e)
    {
        _isRecordingHotkey = false;
        _working.HotkeyGesture = "Ctrl+Shift+C";
        HotkeyRecorderBtn.Content = FormatHotkeyDisplay(_working.HotkeyGesture);
        ScheduleSaveAndRefresh();
    }

    private void OnHotkeyRecorderPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!_isRecordingHotkey) return;
        e.Handled = true;

        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key == System.Windows.Input.Key.Escape)
        {
            _isRecordingHotkey = false;
            HotkeyRecorderBtn.Content = FormatHotkeyDisplay(_working.HotkeyGesture);
            return;
        }

        // Ignore standalone modifier presses until an actual main key is pressed
        if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl or
            System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt or
            System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift or
            System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin)
        {
            return;
        }

        var mods = System.Windows.Input.Keyboard.Modifiers;
        var ctrl = mods.HasFlag(System.Windows.Input.ModifierKeys.Control);
        var alt = mods.HasFlag(System.Windows.Input.ModifierKeys.Alt);
        var shift = mods.HasFlag(System.Windows.Input.ModifierKeys.Shift);

        var keyName = MapWpfKeyToToken(key);
        if (keyName is null)
        {
            HotkeyRecorderBtn.Content = "Клавиша не поддерживается — попробуйте другую";
            return;
        }

        var gesture = HotkeyParser.Format(ctrl, alt, shift, keyName);
        if (!HotkeyParser.TryParse(gesture, out var parsed))
        {
            HotkeyRecorderBtn.Content = "Добавьте Ctrl, Alt или Shift (или F1–F12)";
            return;
        }

        _isRecordingHotkey = false;
        _working.HotkeyGesture = parsed.Normalized;
        HotkeyRecorderBtn.Content = FormatHotkeyDisplay(parsed.Normalized);
        ScheduleSaveAndRefresh();
    }

    private static string FormatHotkeyDisplay(string gesture) =>
        string.IsNullOrWhiteSpace(gesture) ? "Не задана" : gesture.Replace("+", " + ");

    private static string? MapWpfKeyToToken(System.Windows.Input.Key key)
    {
        if (key >= System.Windows.Input.Key.A && key <= System.Windows.Input.Key.Z)
            return key.ToString();
        if (key >= System.Windows.Input.Key.D0 && key <= System.Windows.Input.Key.D9)
            return ((char)('0' + (key - System.Windows.Input.Key.D0))).ToString();
        if (key >= System.Windows.Input.Key.NumPad0 && key <= System.Windows.Input.Key.NumPad9)
            return ((char)('0' + (key - System.Windows.Input.Key.NumPad0))).ToString();
        if (key >= System.Windows.Input.Key.F1 && key <= System.Windows.Input.Key.F24)
            return key.ToString();

        return key switch
        {
            System.Windows.Input.Key.Space => "Space",
            System.Windows.Input.Key.Tab => "Tab",
            System.Windows.Input.Key.Enter => "Enter",
            System.Windows.Input.Key.Insert => "Insert",
            System.Windows.Input.Key.Delete => "Delete",
            System.Windows.Input.Key.Home => "Home",
            System.Windows.Input.Key.End => "End",
            System.Windows.Input.Key.PageUp => "PageUp",
            System.Windows.Input.Key.PageDown => "PageDown",
            System.Windows.Input.Key.Oem3 => "`",
            _ => null
        };
    }

    private void OnAnySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ScheduleSaveAndRefresh();

    private void OnAccentPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            AccentHexBox.Text = hex;
        }
    }

    private void OnAccentHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoadingUi) return;
        var text = AccentHexBox.Text.Trim();
        if (text.StartsWith('#') && (text.Length == 7 || text.Length == 9))
        {
            _working.AccentColor = text;
            HighlightActivePresetCard();
            ScheduleSaveAndRefresh();
        }
    }

    private void OnActionToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        if (sender is CheckBox cb && cb.Tag is string id)
        {
            if (cb.IsChecked == true)
            {
                _working.DisabledActionIds.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
            }
            else if (!_working.DisabledActionIds.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                _working.DisabledActionIds.Add(id);
            }

            RefreshPreviewMenu(playAnimation: false);
            ScheduleSaveAndRefresh();
        }
    }

    private void OnReplayAnimationClick(object sender, RoutedEventArgs e)
    {
        RefreshPreviewMenu(playAnimation: true);
    }

    private void OnAutostartToggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _working.StartWithWindows = AutostartCheck.IsChecked == true;
        var overlayExe = Path.Combine(AppContext.BaseDirectory, "RadialConvert.Overlay.exe");
        AutostartHelper.SetEnabled(_working.StartWithWindows, overlayExe);
        ScheduleSaveAndRefresh();
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e) =>
        await CheckUpdatesAsync(silentWhenUpToDate: false);

    private async Task CheckUpdatesAsync(bool silentWhenUpToDate)
    {
        CheckUpdatesBtn.IsEnabled = false;
        InstallUpdateBtn.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "Проверяю GitHub Releases...";

        var res = await _updateService.CheckForUpdatesAsync(_working.GitHubRepository);
        _pendingUpdate = res;
        CheckUpdatesBtn.IsEnabled = true;

        switch (res.Status)
        {
            case UpdateStatus.UpdateAvailable:
                UpdateStatusText.Text = $"Доступна новая версия v{res.LatestVersion} (у вас v{res.CurrentVersion}).";
                InstallUpdateBtn.Visibility = !string.IsNullOrEmpty(res.DownloadUrl)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                if (string.IsNullOrEmpty(res.DownloadUrl))
                {
                    UpdateStatusText.Text += " В релизе пока нет .exe установщика.";
                }
                break;

            case UpdateStatus.UpToDate:
                UpdateStatusText.Text = silentWhenUpToDate
                    ? $"Актуальная версия v{res.CurrentVersion}."
                    : $"У вас установлена последняя версия v{res.CurrentVersion}.";
                break;

            case UpdateStatus.NotConfigured:
                UpdateStatusText.Text = "Укажите репозиторий GitHub в формате owner/repo.";
                break;

            default:
                UpdateStatusText.Text = $"Ошибка проверки: {res.ErrorMessage}";
                break;
        }
    }

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null || string.IsNullOrEmpty(_pendingUpdate.DownloadUrl))
        {
            return;
        }

        InstallUpdateBtn.IsEnabled = false;
        CheckUpdatesBtn.IsEnabled = false;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressBar.Value = 0;
        UpdateStatusText.Text = "Скачивание установщика...";

        try
        {
            var progress = new Progress<double>(pct => UpdateProgressBar.Value = pct);
            var installerPath = await _updateService.DownloadInstallerAsync(_pendingUpdate, progress);
            UpdateStatusText.Text = "Запуск обновления...";
            GitHubUpdateService.LaunchInstallerAndExit(installerPath, silent: true);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = $"Ошибка скачивания: {ex.Message}";
            InstallUpdateBtn.IsEnabled = true;
            CheckUpdatesBtn.IsEnabled = true;
        }
    }

    private void OnInstallShellClick(object sender, RoutedEventArgs e) => RunPackageScript("install.ps1");

    private void OnUninstallShellClick(object sender, RoutedEventArgs e) => RunPackageScript("uninstall.ps1");

    private void RunPackageScript(string scriptName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, scriptName),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "dist", scriptName)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "scripts", scriptName)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "scripts", scriptName))
        };

        var scriptPath = candidates.FirstOrDefault(File.Exists);
        if (scriptPath is null)
        {
            MessageBox.Show($"Скрипт {scriptName} не найден.", "RadialConvert", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var psi = new ProcessStartInfo("powershell.exe", $"-ExecutionPolicy Bypass -File \"{scriptPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(15_000);
            RefreshSystemStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "RadialConvert", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRestartOverlayClick(object sender, RoutedEventArgs e)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("RadialConvert.Overlay"))
            {
                try { p.Kill(); } catch { /* ignore */ }
            }

            var overlayExe = Path.Combine(AppContext.BaseDirectory, "RadialConvert.Overlay.exe");
            if (File.Exists(overlayExe))
            {
                Process.Start(new ProcessStartInfo(overlayExe, "--tray") { UseShellExecute = true });
            }
            RefreshSystemStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "RadialConvert", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnResetDefaultsClick(object sender, RoutedEventArgs e)
    {
        _working = new AppSettings();
        LoadSettingsIntoUi();
        RefreshPreviewMenu(playAnimation: true);
        _settingsService.Save(_working);
        SaveStatusText.Text = "Настройки сброшены по умолчанию";
    }

    private async void RefreshSystemStatus()
    {
        var overlayRunning = Process.GetProcessesByName("RadialConvert.Overlay").Length > 0;
        OverlayStatusText.Text = overlayRunning
            ? "Статус: запущен и слушает команды"
            : "Статус: не запущен";

        ShellStatusText.Text = "Проверка статуса...";
        var status = await Task.Run(() =>
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"(Get-AppxPackage -Name 'RadialConvert.ShellMenu').Status\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                using var proc = Process.Start(psi);
                var outText = proc?.StandardOutput.ReadToEnd().Trim() ?? "";
                proc?.WaitForExit(4000);
                return outText.Equals("Ok", StringComparison.OrdinalIgnoreCase)
                    ? "Статус: активно в главном меню ПКМ Windows 11"
                    : "Статус: не установлено в контекстное меню";
            }
            catch
            {
                return "Статус: не удалось проверить пакет";
            }
        });

        ShellStatusText.Text = status;
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveDebounce.Stop();
        _settingsService.Save(_working);
        _settingsService.Dispose();
        base.OnClosed(e);
    }
}

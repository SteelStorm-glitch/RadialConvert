using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using Path = System.Windows.Shapes.Path;

namespace RadialConvert.UI;

public enum DragHoverZone
{
    CenterCancel,
    InnerSection,
    ActionSlice,
    Outside
}

public readonly record struct DragHoverResult(DragHoverZone Zone, RadialAction? Action = null);

public partial class RadialMenuControl : UserControl
{
    private const double OuterPadding = 32.0;
    private const double RingGapFromHub = 7.0;
    private const double FanGapFromRing = 9.0;

    private AppSettings _settings = new();
    private RadialMenuModel _model = new();
    private RadialThemePalette _palette;

    private readonly List<InnerSectorVisual> _innerVisuals = [];
    private readonly List<FanSectorVisual> _fanVisuals = [];
    private readonly List<ParticleItem> _particles = [];
    private readonly Random _rng = new();

    private int _activeSectionIndex = -1;
    private int _hoveredSectionIndex = -1;
    private int _hoveredFanIndex = -1;
    private int _pendingHoverSectionIndex = -1;
    private bool _centerHovered;
    private bool _isDragMode;
    private bool _isConverting;
    private double _conversionProgress;
    private string _conversionFormatLabel = "";

    private readonly DispatcherTimer _hoverTimer;
    private readonly DispatcherTimer _particleTimer;

    public event EventHandler<RadialAction>? ActionSelected;
    public event EventHandler? DismissRequested;

    public double TotalDiameter { get; private set; }

    private sealed record InnerSectorVisual(
        RadialSection Section,
        SectorArc Arc,
        Path Shape,
        TranslateTransform ShapeShift,
        FrameworkElement Label,
        TranslateTransform LabelShift);

    private sealed record FanSectorVisual(
        RadialAction Action,
        SectorArc Arc,
        Path Shape,
        TranslateTransform ShapeShift,
        FrameworkElement Label,
        TranslateTransform LabelShift);

    private sealed class ParticleItem
    {
        public required UIElement Visual { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Phase { get; set; }
    }

    public RadialMenuControl()
    {
        InitializeComponent();
        _palette = RadialThemePalette.FromSettings(_settings);

        _hoverTimer = new DispatcherTimer();
        _hoverTimer.Tick += OnHoverTimerTick;

        _particleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _particleTimer.Tick += OnParticleTick;

        Unloaded += (_, _) => _particleTimer.Stop();
        UpdateSize();
    }

    public void Configure(RadialMenuModel model, AppSettings settings)
    {
        _model = model;
        _settings = settings.Clone();
        _palette = RadialThemePalette.FromSettings(_settings);
        _activeSectionIndex = -1;
        _hoveredSectionIndex = -1;
        _hoveredFanIndex = -1;
        _pendingHoverSectionIndex = -1;
        _centerHovered = false;
        _hoverTimer.Stop();
        ResetConversionProgress();

        UpdateSize();
        RebuildInnerRing();
        RebuildOuterFan();
        RebuildParticles();
        UpdateCenterText();
    }

    public void UpdateSettingsOnly(AppSettings settings)
    {
        _settings = settings.Clone();
        _palette = RadialThemePalette.FromSettings(_settings);
        UpdateSize();
        RebuildInnerRing();
        RebuildOuterFan(animate: false);
        RebuildParticles();
        UpdateCenterText();
    }

    public void OpenSectionForPreview(int index)
    {
        if (index >= 0 && index < _innerVisuals.Count)
        {
            _activeSectionIndex = index;
            _hoveredSectionIndex = index;
            RebuildOuterFan(animate: false);
            RefreshInnerRingHighlights(immediate: true);
            UpdateCenterText();
        }
    }

    public void PlayOpenAnimation()
    {
        RootGrid.BeginAnimation(OpacityProperty, null);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        var ms = _settings.GetOpenAnimationDurationMs();
        if (ms <= 0)
        {
            RootGrid.Opacity = 1.0;
            RootScale.ScaleX = 1.0;
            RootScale.ScaleY = 1.0;
            return;
        }

        var opacityEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        IEasingFunction scaleEase = _settings.AnimationSpeed == AnimationSpeedMode.Smooth
            ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 }
            : opacityEase;
        var duration = TimeSpan.FromMilliseconds(ms);

        var opacityAnim = new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = opacityEase };
        var scaleXAnim = new DoubleAnimation(0.28, 1.0, duration) { EasingFunction = scaleEase };
        var scaleYAnim = new DoubleAnimation(0.28, 1.0, duration) { EasingFunction = scaleEase };

        RootGrid.Opacity = 0.0;
        RootScale.ScaleX = 0.28;
        RootScale.ScaleY = 0.28;

        RootGrid.BeginAnimation(OpacityProperty, opacityAnim);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleXAnim);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleYAnim);
    }

    public void PlayCloseAnimation(Action onCompleted)
    {
        _hoverTimer.Stop();
        _particleTimer.Stop();
        var ms = _settings.GetCloseAnimationDurationMs();
        if (ms <= 0)
        {
            RootGrid.Opacity = 0.0;
            onCompleted();
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(ms);

        var opacityAnim = new DoubleAnimation(RootGrid.Opacity, 0.0, duration) { EasingFunction = ease };
        var scaleAnim = new DoubleAnimation(RootScale.ScaleX, 0.42, duration) { EasingFunction = ease };
        opacityAnim.Completed += (_, _) => onCompleted();

        RootGrid.BeginAnimation(OpacityProperty, opacityAnim);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
    }

    private void UpdateSize()
    {
        var outerFanRadius = _settings.InnerRadius + RingGapFromHub + _settings.RingThickness + FanGapFromRing + _settings.FanThickness;
        TotalDiameter = (outerFanRadius + OuterPadding) * 2.0;

        Width = TotalDiameter;
        Height = TotalDiameter;
        RootGrid.Width = TotalDiameter;
        RootGrid.Height = TotalDiameter;
        RingLayerCanvas.Width = TotalDiameter;
        RingLayerCanvas.Height = TotalDiameter;
        FanLayerCanvas.Width = TotalDiameter;
        FanLayerCanvas.Height = TotalDiameter;
        ParticleCanvas.Width = TotalDiameter;
        ParticleCanvas.Height = TotalDiameter;

        var ringDiameter = (_settings.InnerRadius + RingGapFromHub + _settings.RingThickness + 24) * 2.0;
        AmbientGlowEllipse.Width = ringDiameter;
        AmbientGlowEllipse.Height = ringDiameter;
        var ac = _palette.AccentColorValue;
        var glowBrush = new RadialGradientBrush();
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(140, ac.R, ac.G, ac.B), 0.15));
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(42, ac.R, ac.G, ac.B), 0.55));
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, ac.R, ac.G, ac.B), 1.0));
        glowBrush.Freeze();
        AmbientGlowEllipse.Fill = glowBrush;

        var hubDia = _settings.InnerRadius * 2.0;
        CenterHubBorder.Width = hubDia;
        CenterHubBorder.Height = hubDia;
        CenterHubBorder.CornerRadius = new CornerRadius(_settings.InnerRadius);
        CenterHubBorder.Background = _palette.HubBackground;
        CenterHubBorder.BorderBrush = _palette.HubBorder;
        HubSpecularSheen.Height = _settings.InnerRadius * 0.85;
        HubSpecularSheen.Opacity = _palette.IsLight ? 0.55 : 0.90;

        CenterTitleText.Foreground = _palette.TextPrimary;
        CenterTitleText.FontSize = Math.Max(12.0, _settings.FontSize + 1.2);
        CenterSubtitleText.Foreground = _palette.TextSecondary;
    }

    private Point CenterPoint => new(TotalDiameter * 0.5, TotalDiameter * 0.5);

    private void RebuildInnerRing()
    {
        RingLayerCanvas.Children.Clear();
        _innerVisuals.Clear();

        var sections = _model.Sections;
        if (sections.Count == 0) return;

        var center = CenterPoint;
        var innerR = _settings.InnerRadius + RingGapFromHub;
        var outerR = innerR + _settings.RingThickness;
        var stepDeg = 360.0 / sections.Count;
        var startOffset = -stepDeg * 0.5;

        for (var i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            var arc = new SectorArc(startOffset + i * stepDeg, startOffset + (i + 1) * stepDeg, innerR, outerR);
            var geom = RadialGeometry.BuildSectorGeometry(center, arc.InnerRadius, arc.OuterRadius, arc.StartDeg, arc.EndDeg, gapPx: 6.5, cornerRadius: 13.0);

            var shapeShift = new TranslateTransform(0, 0);
            var path = new Path
            {
                Data = geom,
                Fill = _palette.SectorBackground,
                Stroke = _palette.SectorBorder,
                StrokeThickness = 1.25,
                RenderTransform = shapeShift
            };
            RingLayerCanvas.Children.Add(path);

            var labelShift = new TranslateTransform(0, 0);
            var labelPanel = CreateInnerSectorLabel(section.IconGlyph, section.Title, _settings.FontSize, labelShift);
            PositionElementAtArcMidpoint(labelPanel, center, (arc.InnerRadius + arc.OuterRadius) * 0.5, arc.MidDeg);
            RingLayerCanvas.Children.Add(labelPanel);

            _innerVisuals.Add(new InnerSectorVisual(section, arc, path, shapeShift, labelPanel, labelShift));
        }

        RefreshInnerRingHighlights(immediate: true);
    }

    private void RebuildOuterFan(bool animate = true)
    {
        FanLayerCanvas.Children.Clear();
        _fanVisuals.Clear();
        _hoveredFanIndex = -1;

        if (_activeSectionIndex < 0 || _activeSectionIndex >= _innerVisuals.Count)
        {
            return;
        }

        var parent = _innerVisuals[_activeSectionIndex];
        var actions = parent.Section.Actions;
        if (actions.Count == 0) return;

        var center = CenterPoint;
        var fanInnerR = parent.Arc.OuterRadius + FanGapFromRing;
        var fanOuterR = fanInnerR + _settings.FanThickness;
        var fanArcs = RadialGeometry.ComputeOuterFanArcs(parent.Arc, actions.Count, fanInnerR, fanOuterR);

        for (var i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            var arc = fanArcs[i];
            var geom = RadialGeometry.BuildSectorGeometry(center, arc.InnerRadius, arc.OuterRadius, arc.StartDeg, arc.EndDeg, gapPx: 5.5, cornerRadius: 12.0);

            var shapeShift = new TranslateTransform(0, 0);
            var path = new Path
            {
                Data = geom,
                Fill = _palette.FanBackground,
                Stroke = _palette.FanBorder,
                StrokeThickness = 1.4,
                RenderTransform = shapeShift
            };
            FanLayerCanvas.Children.Add(path);

            var labelShift = new TranslateTransform(0, 0);
            var labelPanel = CreateFanActionLabel(action, _settings.FontSize, labelShift);
            PositionElementAtArcMidpoint(labelPanel, center, (arc.InnerRadius + arc.OuterRadius) * 0.5, arc.MidDeg);
            FanLayerCanvas.Children.Add(labelPanel);

            _fanVisuals.Add(new FanSectorVisual(action, arc, path, shapeShift, labelPanel, labelShift));
        }

        if (animate)
        {
            PlayFanOpenAnimation();
        }
        else
        {
            FanLayerCanvas.Opacity = 1.0;
            FanScale.ScaleX = 1.0;
            FanScale.ScaleY = 1.0;
        }
    }

    private void PlayFanOpenAnimation()
    {
        FanLayerCanvas.BeginAnimation(OpacityProperty, null);
        FanScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        FanScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        var ms = _settings.GetFanAnimationDurationMs();
        if (ms <= 0)
        {
            FanLayerCanvas.Opacity = 1.0;
            FanScale.ScaleX = 1.0;
            FanScale.ScaleY = 1.0;
            return;
        }

        var opEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var springEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.24 };
        var duration = TimeSpan.FromMilliseconds(ms);

        FanLayerCanvas.Opacity = 0.0;
        FanScale.ScaleX = 0.72;
        FanScale.ScaleY = 0.72;

        FanLayerCanvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = opEase });
        FanScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.72, 1.0, duration) { EasingFunction = springEase });
        FanScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.72, 1.0, duration) { EasingFunction = springEase });
    }

    private FrameworkElement CreateInnerSectorLabel(string? glyph, string text, double fontSize, TranslateTransform transform)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            RenderTransform = transform
        };

        if (!string.IsNullOrEmpty(glyph))
        {
            panel.Children.Add(new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = fontSize + 4.0,
                Foreground = _palette.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 3)
            });
        }

        panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = Math.Max(10.0, fontSize - 1.5),
            FontWeight = FontWeights.SemiBold,
            Foreground = _palette.TextPrimary,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 74
        });

        panel.Measure(new Size(120, 80));
        return panel;
    }

    private FrameworkElement CreateFanActionLabel(RadialAction action, double fontSize, TranslateTransform transform)
    {
        var badgeColor = GetActionBadgeColor(action);
        var panel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            RenderTransform = transform
        };

        // Colored category pill badge above format label
        var badgePill = new Border
        {
            Width = 18,
            Height = 4.5,
            CornerRadius = new CornerRadius(2.25),
            Background = new SolidColorBrush(badgeColor),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 4)
        };
        panel.Children.Add(badgePill);

        panel.Children.Add(new TextBlock
        {
            Text = action.ShortLabel,
            FontSize = Math.Max(10.5, fontSize - 0.5),
            FontWeight = FontWeights.Bold,
            Foreground = _palette.TextPrimary,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 68
        });

        panel.Measure(new Size(120, 80));
        return panel;
    }

    private static Color GetActionBadgeColor(RadialAction action)
    {
        return action.TargetExtension.ToLowerInvariant() switch
        {
            ".pdf" => Color.FromRgb(255, 94, 126),        // coral red
            ".docx" or ".rtf" => Color.FromRgb(79, 140, 255), // Word blue
            ".png" or ".jpg" or ".webp" or ".bmp" or ".ico" => Color.FromRgb(52, 199, 89), // image green
            ".mp4" or ".mkv" or ".webm" or ".avi" or ".mov" or ".gif" => Color.FromRgb(175, 107, 255), // video violet
            ".mp3" or ".wav" or ".ogg" or ".flac" or ".m4a" => Color.FromRgb(255, 159, 10), // audio amber
            ".zip" or ".7z" or ".tar.gz" => Color.FromRgb(50, 173, 230), // archive cyan
            ".html" or ".md" or ".txt" => Color.FromRgb(100, 210, 255), // text sky
            _ => action.CategoryId switch
            {
                "extract" => Color.FromRgb(50, 173, 230),
                "resize" => Color.FromRgb(52, 199, 89),
                _ => Color.FromRgb(160, 180, 215)
            }
        };
    }

    private static void PositionElementAtArcMidpoint(FrameworkElement element, Point center, double radius, double midDeg)
    {
        var pt = RadialGeometry.PointOnCircle(center, radius, midDeg);
        var size = element.DesiredSize;
        Canvas.SetLeft(element, pt.X - size.Width * 0.5);
        Canvas.SetTop(element, pt.Y - size.Height * 0.5);
    }

    private void RebuildParticles()
    {
        _particleTimer.Stop();
        ParticleCanvas.Children.Clear();
        _particles.Clear();

        var tag = _palette.SeasonTag;
        if (string.IsNullOrEmpty(tag))
        {
            return;
        }

        var count = tag == "winter" ? 20 : 14;
        var span = TotalDiameter;
        for (var i = 0; i < count; i++)
        {
            UIElement shape = tag switch
            {
                "winter" => new Ellipse
                {
                    Width = _rng.Next(3, 7),
                    Height = _rng.Next(3, 7),
                    Fill = Brushes.White,
                    Opacity = 0.35 + _rng.NextDouble() * 0.45
                },
                "spring" => new Ellipse
                {
                    Width = _rng.Next(6, 10),
                    Height = _rng.Next(4, 7),
                    Fill = new SolidColorBrush(_rng.Next(2) == 0 ? Color.FromRgb(255, 158, 208) : Color.FromRgb(210, 168, 255)),
                    Opacity = 0.45 + _rng.NextDouble() * 0.35
                },
                "autumn" => new Ellipse
                {
                    Width = _rng.Next(6, 11),
                    Height = _rng.Next(4, 7),
                    Fill = new SolidColorBrush(_rng.Next(2) == 0 ? Color.FromRgb(255, 138, 62) : Color.FromRgb(255, 188, 74)),
                    Opacity = 0.45 + _rng.NextDouble() * 0.35
                },
                "summer" => new Ellipse
                {
                    Width = _rng.Next(5, 9),
                    Height = _rng.Next(5, 9),
                    Fill = new SolidColorBrush(Color.FromRgb(255, 214, 102)),
                    Opacity = 0.30 + _rng.NextDouble() * 0.30
                },
                _ => new Ellipse { Width = 4, Height = 4, Fill = Brushes.White, Opacity = 0.4 }
            };

            var x = span * 0.12 + _rng.NextDouble() * span * 0.76;
            var y = span * 0.12 + _rng.NextDouble() * span * 0.76;
            Canvas.SetLeft(shape, x);
            Canvas.SetTop(shape, y);
            ParticleCanvas.Children.Add(shape);

            _particles.Add(new ParticleItem
            {
                Visual = shape,
                X = x,
                Y = y,
                Vx = (_rng.NextDouble() - 0.5) * 0.55,
                Vy = tag == "summer" ? -(0.35 + _rng.NextDouble() * 0.45) : (0.45 + _rng.NextDouble() * 0.65),
                Phase = _rng.NextDouble() * Math.PI * 2
            });
        }

        _particleTimer.Start();
    }

    private void OnParticleTick(object? sender, EventArgs e)
    {
        var minBound = TotalDiameter * 0.08;
        var maxBound = TotalDiameter * 0.92;
        foreach (var p in _particles)
        {
            p.Phase += 0.08;
            p.X += p.Vx + Math.Sin(p.Phase) * 0.35;
            p.Y += p.Vy;

            if (p.Y > maxBound) p.Y = minBound;
            if (p.Y < minBound) p.Y = maxBound;
            if (p.X > maxBound) p.X = minBound;
            if (p.X < minBound) p.X = maxBound;

            Canvas.SetLeft(p.Visual, p.X);
            Canvas.SetTop(p.Visual, p.Y);
        }
    }

    public void SetDragMode(bool enabled)
    {
        if (_isDragMode == enabled) return;
        _isDragMode = enabled;
        UpdateCenterText();
    }

    public void StartConversionProgress(string targetLabel)
    {
        _hoverTimer.Stop();
        _isConverting = true;
        _conversionProgress = 0;
        _conversionFormatLabel = targetLabel;

        RingLayerCanvas.Opacity = 0.42;
        FanLayerCanvas.Opacity = 0.42;
        ProgressTrackRing.Visibility = Visibility.Visible;
        ProgressArcPath.Visibility = Visibility.Visible;
        CenterTitleText.FontSize = Math.Max(15, _settings.FontSize + 3.5);

        SetConversionProgress(0);
    }

    public void SetConversionProgress(double percent)
    {
        if (!_isConverting) return;
        _conversionProgress = Math.Clamp(percent, 0, 100);

        var innerGridSize = Math.Max(24.0, _settings.InnerRadius * 2.0 - 3.0);
        var radius = Math.Max(8.0, (innerGridSize - 14.5) * 0.5);
        var center = new Point(innerGridSize * 0.5, innerGridSize * 0.5);

        if (_conversionProgress <= 0.1)
        {
            ProgressArcPath.Data = Geometry.Empty;
        }
        else
        {
            var sweepDeg = Math.Min(359.95, _conversionProgress / 100.0 * 360.0);
            const double startDeg = -90.0;
            var endDeg = startDeg + sweepDeg;

            var startPt = RadialGeometry.PointOnCircle(center, radius, startDeg);
            var endPt = RadialGeometry.PointOnCircle(center, radius, endDeg);

            var fig = new PathFigure { StartPoint = startPt, IsClosed = false, IsFilled = false };
            fig.Segments.Add(new ArcSegment(
                endPt,
                new Size(radius, radius),
                0,
                sweepDeg > 180.0,
                SweepDirection.Clockwise,
                true));

            var geom = new PathGeometry();
            geom.Figures.Add(fig);
            geom.Freeze();
            ProgressArcPath.Data = geom;
        }

        ProgressArcPath.Stroke = _conversionProgress >= 100.0
            ? new SolidColorBrush(Color.FromRgb(52, 199, 89))
            : _palette.AccentBrush;

        UpdateCenterText();
    }

    public void ResetConversionProgress()
    {
        _isConverting = false;
        _conversionProgress = 0;
        _conversionFormatLabel = "";

        RingLayerCanvas.Opacity = 1.0;
        FanLayerCanvas.Opacity = 1.0;
        ProgressTrackRing.Visibility = Visibility.Collapsed;
        ProgressArcPath.Visibility = Visibility.Collapsed;
        ProgressArcPath.Data = Geometry.Empty;
        CenterTitleText.FontSize = Math.Max(11.5, _settings.FontSize);
        UpdateCenterText();
    }

    public DragHoverResult HandleDragHover(Point pt) =>
        UpdateHoverAtPoint(pt, forceHoverOpen: true);

    public RadialAction? GetActionAtPoint(Point pt)
    {
        var center = CenterPoint;
        var dx = pt.X - center.X;
        var dy = pt.Y - center.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        var angle = RadialGeometry.AngleFromCenter(center, pt);

        var innerStart = _settings.InnerRadius + 2.0;
        var innerEnd = innerStart + RingGapFromHub - 2.0 + _settings.RingThickness;
        var fanStart = innerEnd;
        var fanEnd = innerEnd + FanGapFromRing + _settings.FanThickness + 24.0;

        if (dist <= _settings.InnerRadius)
        {
            return null;
        }

        if (_activeSectionIndex >= 0 && dist >= fanStart && dist <= fanEnd)
        {
            for (var i = 0; i < _fanVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _fanVisuals[i].Arc.StartDeg, _fanVisuals[i].Arc.EndDeg))
                {
                    return _fanVisuals[i].Action;
                }
            }

            if (_hoveredFanIndex >= 0 && _hoveredFanIndex < _fanVisuals.Count)
            {
                return _fanVisuals[_hoveredFanIndex].Action;
            }
        }

        if (dist >= innerStart && dist <= innerEnd)
        {
            for (var i = 0; i < _innerVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _innerVisuals[i].Arc.StartDeg, _innerVisuals[i].Arc.EndDeg))
                {
                    var actions = _innerVisuals[i].Section.Actions;
                    if (actions.Count == 1)
                    {
                        return actions[0];
                    }
                    break;
                }
            }
        }

        return null;
    }

    private void OnMouseMoveCanvas(object sender, MouseEventArgs e)
    {
        UpdateHoverAtPoint(e.GetPosition(RootGrid), forceHoverOpen: false);
    }

    private DragHoverResult UpdateHoverAtPoint(Point pt, bool forceHoverOpen)
    {
        if (_isConverting)
        {
            var c = CenterPoint;
            var cdx = pt.X - c.X;
            var cdy = pt.Y - c.Y;
            var overCenter = (cdx * cdx + cdy * cdy) <= _settings.InnerRadius * _settings.InnerRadius;
            if (_centerHovered != overCenter)
            {
                _centerHovered = overCenter;
                Cursor = overCenter ? Cursors.Hand : Cursors.Arrow;
                RefreshHighlights();
                UpdateCenterText();
            }
            return new DragHoverResult(overCenter ? DragHoverZone.CenterCancel : DragHoverZone.Outside);
        }

        var center = CenterPoint;
        var dx = pt.X - center.X;
        var dy = pt.Y - center.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        var angle = RadialGeometry.AngleFromCenter(center, pt);

        var innerStart = forceHoverOpen ? _settings.InnerRadius + 2.0 : _settings.InnerRadius + RingGapFromHub;
        var innerEnd = _settings.InnerRadius + RingGapFromHub + _settings.RingThickness;
        var fanStart = forceHoverOpen ? innerEnd : innerEnd + FanGapFromRing;
        var fanEnd = innerEnd + FanGapFromRing + _settings.FanThickness + (forceHoverOpen ? 24.0 : 0.0);

        if (dist <= _settings.InnerRadius)
        {
            if (!_centerHovered || _hoveredSectionIndex != -1 || _hoveredFanIndex != -1)
            {
                _centerHovered = true;
                _hoveredSectionIndex = -1;
                _hoveredFanIndex = -1;
                _hoverTimer.Stop();
                Cursor = Cursors.Hand;
                RefreshHighlights();
                UpdateCenterText();
            }
            return new DragHoverResult(DragHoverZone.CenterCancel);
        }

        _centerHovered = false;

        if (_activeSectionIndex >= 0 && dist >= fanStart && dist <= fanEnd)
        {
            for (var i = 0; i < _fanVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _fanVisuals[i].Arc.StartDeg, _fanVisuals[i].Arc.EndDeg))
                {
                    if (_hoveredFanIndex != i)
                    {
                        _hoveredFanIndex = i;
                        _hoveredSectionIndex = _activeSectionIndex;
                        Cursor = Cursors.Hand;
                        RefreshHighlights();
                        UpdateCenterText();
                    }
                    return new DragHoverResult(DragHoverZone.ActionSlice, _fanVisuals[i].Action);
                }
            }
        }

        if (_hoveredFanIndex != -1)
        {
            _hoveredFanIndex = -1;
            RefreshHighlights();
            UpdateCenterText();
        }

        if (dist >= innerStart && dist <= innerEnd)
        {
            for (var i = 0; i < _innerVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _innerVisuals[i].Arc.StartDeg, _innerVisuals[i].Arc.EndDeg))
                {
                    Cursor = Cursors.Hand;
                    if (_hoveredSectionIndex != i)
                    {
                        _hoveredSectionIndex = i;
                        RefreshHighlights();
                        UpdateCenterText();

                        if ((forceHoverOpen || _settings.FanTriggerMode == FanTriggerMode.HoverOrClick) && _activeSectionIndex != i)
                        {
                            ScheduleFanOpen(i, immediate: forceHoverOpen);
                        }
                    }
                    var actions = _innerVisuals[i].Section.Actions;
                    return new DragHoverResult(DragHoverZone.InnerSection, actions.Count == 1 ? actions[0] : null);
                }
            }
        }

        if (_hoveredSectionIndex != -1 || _centerHovered)
        {
            _hoveredSectionIndex = -1;
            _hoverTimer.Stop();
            Cursor = Cursors.Arrow;
            RefreshHighlights();
            UpdateCenterText();
        }

        return new DragHoverResult(DragHoverZone.Outside);
    }

    private void OnMouseLeaveCanvas(object sender, MouseEventArgs e)
    {
        _hoverTimer.Stop();
        _centerHovered = false;
        _hoveredSectionIndex = -1;
        _hoveredFanIndex = -1;
        RefreshHighlights();
        UpdateCenterText();
    }

    private void OnMouseLeftButtonUpCanvas(object sender, MouseButtonEventArgs e)
    {
        var pt = e.GetPosition(RootGrid);
        var center = CenterPoint;
        var dx = pt.X - center.X;
        var dy = pt.Y - center.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        if (_isConverting)
        {
            if (dist <= _settings.InnerRadius)
            {
                DismissRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
            return;
        }

        var angle = RadialGeometry.AngleFromCenter(center, pt);

        var innerStart = _settings.InnerRadius + RingGapFromHub;
        var innerEnd = innerStart + _settings.RingThickness;
        var fanStart = innerEnd + FanGapFromRing;
        var fanEnd = fanStart + _settings.FanThickness;

        if (dist <= _settings.InnerRadius)
        {
            DismissRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (_activeSectionIndex >= 0 && dist >= fanStart && dist <= fanEnd)
        {
            for (var i = 0; i < _fanVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _fanVisuals[i].Arc.StartDeg, _fanVisuals[i].Arc.EndDeg))
                {
                    ActionSelected?.Invoke(this, _fanVisuals[i].Action);
                    e.Handled = true;
                    return;
                }
            }
        }

        if (dist >= innerStart && dist <= innerEnd)
        {
            for (var i = 0; i < _innerVisuals.Count; i++)
            {
                if (RadialGeometry.IsAngleInSector(angle, _innerVisuals[i].Arc.StartDeg, _innerVisuals[i].Arc.EndDeg))
                {
                    _hoverTimer.Stop();
                    if (_activeSectionIndex != i)
                    {
                        _activeSectionIndex = i;
                        RebuildOuterFan(animate: true);
                        RefreshHighlights();
                        UpdateCenterText();
                    }
                    e.Handled = true;
                    return;
                }
            }
        }

        DismissRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ScheduleFanOpen(int sectionIndex, bool immediate = false)
    {
        _pendingHoverSectionIndex = sectionIndex;
        if (immediate || _settings.HoverDelayMs <= 0)
        {
            _hoverTimer.Stop();
            _activeSectionIndex = sectionIndex;
            RebuildOuterFan(animate: true);
            RefreshHighlights();
            return;
        }

        _hoverTimer.Stop();
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(_settings.HoverDelayMs);
        _hoverTimer.Start();
    }

    private void OnHoverTimerTick(object? sender, EventArgs e)
    {
        _hoverTimer.Stop();
        if (_pendingHoverSectionIndex >= 0 &&
            _pendingHoverSectionIndex < _innerVisuals.Count &&
            _hoveredSectionIndex == _pendingHoverSectionIndex &&
            _activeSectionIndex != _pendingHoverSectionIndex)
        {
            _activeSectionIndex = _pendingHoverSectionIndex;
            RebuildOuterFan(animate: true);
            RefreshHighlights();
            UpdateCenterText();
        }
    }

    private void RefreshHighlights()
    {
        RefreshInnerRingHighlights(immediate: false);
        RefreshFanHighlights(immediate: false);

        CenterHubBorder.BorderBrush = _centerHovered ? _palette.AccentBrush : _palette.HubBorder;
        AmbientGlowEllipse.Opacity = (_hoveredFanIndex >= 0 || _activeSectionIndex >= 0) ? 0.65 : 0.42;
    }

    private void RefreshInnerRingHighlights(bool immediate)
    {
        for (var i = 0; i < _innerVisuals.Count; i++)
        {
            var v = _innerVisuals[i];
            var isSelected = i == _activeSectionIndex;
            var isHovered = i == _hoveredSectionIndex;

            v.Shape.Fill = (isSelected || isHovered) ? _palette.SectorHoverBackground : _palette.SectorBackground;
            v.Shape.Stroke = isSelected ? _palette.AccentBrush : _palette.SectorBorder;
            v.Shape.StrokeThickness = isSelected ? 1.9 : 1.25;

            var popPx = isSelected ? 5.5 : (isHovered ? 3.5 : 0.0);
            var offset = RadialGeometry.PointOnCircle(new Point(0, 0), popPx, v.Arc.MidDeg);
            AnimateShift(v.ShapeShift, v.LabelShift, offset, immediate);
        }
    }

    private void RefreshFanHighlights(bool immediate)
    {
        for (var i = 0; i < _fanVisuals.Count; i++)
        {
            var v = _fanVisuals[i];
            var isHovered = i == _hoveredFanIndex;

            v.Shape.Fill = isHovered ? _palette.FanHoverBackground : _palette.FanBackground;
            v.Shape.Stroke = isHovered ? _palette.TextPrimary : _palette.FanBorder;
            v.Shape.StrokeThickness = isHovered ? 2.0 : 1.4;

            var popPx = isHovered ? 6.5 : 0.0;
            var offset = RadialGeometry.PointOnCircle(new Point(0, 0), popPx, v.Arc.MidDeg);
            AnimateShift(v.ShapeShift, v.LabelShift, offset, immediate);
        }
    }

    private static void AnimateShift(TranslateTransform shapeShift, TranslateTransform labelShift, Point target, bool immediate)
    {
        if (immediate)
        {
            shapeShift.BeginAnimation(TranslateTransform.XProperty, null);
            shapeShift.BeginAnimation(TranslateTransform.YProperty, null);
            labelShift.BeginAnimation(TranslateTransform.XProperty, null);
            labelShift.BeginAnimation(TranslateTransform.YProperty, null);
            shapeShift.X = target.X;
            shapeShift.Y = target.Y;
            labelShift.X = target.X;
            labelShift.Y = target.Y;
            return;
        }

        var dur = TimeSpan.FromMilliseconds(160);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 };
        var ax = new DoubleAnimation(target.X, dur) { EasingFunction = ease };
        var ay = new DoubleAnimation(target.Y, dur) { EasingFunction = ease };

        shapeShift.BeginAnimation(TranslateTransform.XProperty, ax);
        shapeShift.BeginAnimation(TranslateTransform.YProperty, ay);
        labelShift.BeginAnimation(TranslateTransform.XProperty, ax);
        labelShift.BeginAnimation(TranslateTransform.YProperty, ay);
    }

    private void UpdateCenterText()
    {
        if (_isConverting)
        {
            if (_centerHovered && _conversionProgress < 100.0)
            {
                CenterTitleText.Text = "Отменить";
                CenterSubtitleText.Text = $"{Math.Round(_conversionProgress):0}%";
                return;
            }

            CenterTitleText.Text = $"{Math.Round(_conversionProgress):0}%";
            CenterSubtitleText.Text = _conversionProgress >= 100.0
                ? "Готово!"
                : $"→ {_conversionFormatLabel}";
            return;
        }

        if (_centerHovered)
        {
            CenterTitleText.Text = _isDragMode ? "Отмена" : "Закрыть";
            CenterSubtitleText.Text = _isDragMode ? "Отпустите тут" : "Нажмите или Esc";
            return;
        }

        if (_hoveredFanIndex >= 0 && _hoveredFanIndex < _fanVisuals.Count)
        {
            var action = _fanVisuals[_hoveredFanIndex].Action;
            CenterTitleText.Text = _isDragMode ? $"→ {action.ShortLabel}" : action.ShortLabel;
            CenterSubtitleText.Text = _isDragMode ? "Отпустите файл" : action.Description;
            return;
        }

        if (_hoveredSectionIndex >= 0 && _hoveredSectionIndex < _innerVisuals.Count)
        {
            var sec = _innerVisuals[_hoveredSectionIndex].Section;
            CenterTitleText.Text = sec.Title;
            CenterSubtitleText.Text = _isDragMode ? "Наведите на формат" : $"{sec.Actions.Count} вар.";
            return;
        }

        CenterTitleText.Text = _model.CenterTitle;
        CenterSubtitleText.Text = _isDragMode ? "Тяните на формат" : _model.CenterSubtitle;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace RadialConvert.Settings;

/// <summary>
/// Apple-style "liquid droplet" segmented track: a glass lens slides between options,
/// with the leading edge running ahead and the trailing edge catching up so it stretches like a drop of water.
/// Usage: wrap a UniformGrid of RadioButtons.
/// </summary>
public sealed class DropletTrack : Grid
{
    public static readonly DependencyProperty LeftEdgeProperty = DependencyProperty.Register(
        nameof(LeftEdge), typeof(double), typeof(DropletTrack), new PropertyMetadata(0.0, OnEdgeChanged));

    public static readonly DependencyProperty RightEdgeProperty = DependencyProperty.Register(
        nameof(RightEdge), typeof(double), typeof(DropletTrack), new PropertyMetadata(0.0, OnEdgeChanged));

    public double LeftEdge
    {
        get => (double)GetValue(LeftEdgeProperty);
        set => SetValue(LeftEdgeProperty, value);
    }

    public double RightEdge
    {
        get => (double)GetValue(RightEdgeProperty);
        set => SetValue(RightEdgeProperty, value);
    }

    private readonly Border _lens;
    private readonly ScaleTransform _lensScale = new(1, 1);
    private UniformGrid? _items;
    private bool _hooked;
    private int _currentIndex = -1;

    public DropletTrack()
    {
        var fill = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF), 0.0));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF), 0.45));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 0.8));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF), 1.0));
        fill.Freeze();

        var rim = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF), 0.0));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.55));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), 1.0));
        rim.Freeze();

        _lens = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Background = fill,
            BorderBrush = rim,
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _lensScale,
            Opacity = 0,
            Effect = new DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.38,
                Color = Colors.Black
            }
        };

        Loaded += OnLoaded;
        SizeChanged += (_, _) => SnapToCurrent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!Children.Contains(_lens))
        {
            Children.Insert(0, _lens);
        }

        _items ??= Children.OfType<UniformGrid>().FirstOrDefault();
        if (_items is null)
        {
            return;
        }

        var radios = _items.Children.OfType<RadioButton>().ToList();
        if (!_hooked)
        {
            foreach (var rb in radios)
            {
                rb.Checked += OnItemChecked;
            }
            _hooked = true;
        }

        _currentIndex = radios.FindIndex(r => r.IsChecked == true);
        SnapToCurrent();
    }

    private void OnItemChecked(object sender, RoutedEventArgs e)
    {
        if (_items is null || sender is not RadioButton rb)
        {
            return;
        }

        var radios = _items.Children.OfType<RadioButton>().ToList();
        var idx = radios.IndexOf(rb);
        if (idx < 0 || idx == _currentIndex)
        {
            return;
        }

        var movingRight = idx > _currentIndex;
        var hadPrevious = _currentIndex >= 0;
        _currentIndex = idx;

        if (!IsLoaded || _items.ActualWidth <= 0 || !hadPrevious || _lens.Opacity < 0.5)
        {
            SnapToCurrent();
            return;
        }

        var (targetL, targetR) = ComputeEdges(idx, radios.Count);

        // Leading edge darts ahead with a little overshoot; trailing edge follows later -> liquid stretch.
        var lead = new DoubleAnimation(movingRight ? targetR : targetL, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
        };
        var trail = new DoubleAnimation(movingRight ? targetL : targetR, TimeSpan.FromMilliseconds(400))
        {
            BeginTime = TimeSpan.FromMilliseconds(55),
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 }
        };

        if (movingRight)
        {
            BeginAnimation(RightEdgeProperty, lead);
            BeginAnimation(LeftEdgeProperty, trail);
        }
        else
        {
            BeginAnimation(LeftEdgeProperty, lead);
            BeginAnimation(RightEdgeProperty, trail);
        }

        // Surface tension: the drop squashes vertically while it travels, then settles.
        var squash = new DoubleAnimation(1.0, 0.82, TimeSpan.FromMilliseconds(150))
        {
            AutoReverse = true,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _lensScale.BeginAnimation(ScaleTransform.ScaleYProperty, squash);
    }

    private (double L, double R) ComputeEdges(int idx, int count)
    {
        var w = (_items?.ActualWidth ?? 0) / Math.Max(1, count);
        var l = idx * w + 1;
        return (l, l + w - 2);
    }

    private void SnapToCurrent()
    {
        if (_items is null || _items.ActualWidth <= 0 || _currentIndex < 0)
        {
            _lens.Opacity = 0;
            return;
        }

        var count = _items.Children.OfType<RadioButton>().Count();
        var (l, r) = ComputeEdges(_currentIndex, count);
        BeginAnimation(LeftEdgeProperty, null);
        BeginAnimation(RightEdgeProperty, null);
        LeftEdge = l;
        RightEdge = r;
        _lens.Opacity = 1;
    }

    private static void OnEdgeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DropletTrack t)
        {
            t._lens.Margin = new Thickness(t.LeftEdge, 0, 0, 0);
            t._lens.Width = Math.Max(10, t.RightEdge - t.LeftEdge);
        }
    }
}

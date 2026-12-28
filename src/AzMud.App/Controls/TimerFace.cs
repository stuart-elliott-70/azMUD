using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AzMud.App.Controls;

/// <summary>
/// A timer's name and time. Its children are the name, the time, and an invisible text as wide as the time can be (so the
/// size doesn't change with every second). At their font size they stand side by side; with <see cref="Fit"/> they are made
/// as large as the room allows, side by side or the time under the name, whichever is larger.
/// </summary>
public sealed class TimerFace : Panel
{
    public static readonly StyledProperty<bool> FitProperty = AvaloniaProperty.Register<TimerFace, bool>(nameof(Fit));

    private const double Spacing = 8;

    private double _scale = 1;
    private bool _stacked;

    static TimerFace() => AffectsMeasure<TimerFace>(FitProperty);

    /// <summary>The text fills the room the face has.</summary>
    public bool Fit
    {
        get => GetValue(FitProperty);
        set => SetValue(FitProperty, value);
    }

    /// <summary>How much larger than its font size the text is drawn.</summary>
    public double Scale => _scale;

    /// <summary>The time is under the name.</summary>
    public bool IsStacked => _stacked;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(Size.Infinity);
        if (Children.Count < 3) return default;
        var (name, time) = (Children[0].DesiredSize, Children[2].DesiredSize);
        var row = new Size(name.Width + Spacing + time.Width, Math.Max(name.Height, time.Height));
        var stack = new Size(Math.Max(name.Width, time.Width), name.Height + time.Height);
        (_scale, _stacked) = (1, false);
        if (!Fit || double.IsInfinity(availableSize.Width) || double.IsInfinity(availableSize.Height)) return row;
        var (rowScale, stackScale) = (ScaleTo(row, availableSize), ScaleTo(stack, availableSize));
        _stacked = stackScale > rowScale;
        _scale = Math.Max(rowScale, stackScale);
        return (_stacked ? stack : row) * _scale;
    }

    private static double ScaleTo(Size size, Size room) =>
        size.Width <= 0 || size.Height <= 0 ? 1 : Math.Max(0.1, Math.Min(room.Width / size.Width, room.Height / size.Height));

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count < 3) return finalSize;
        var (name, time) = (Children[0].DesiredSize, Children[1].DesiredSize);
        var at = _stacked ? new Point(0, name.Height) : new Point(name.Width + Spacing, 0);
        Place(Children[0], default, name);
        Place(Children[1], at, time);
        Place(Children[2], at, Children[2].DesiredSize);
        return finalSize;
    }

    private void Place(Control child, Point at, Size size)
    {
        child.RenderTransformOrigin = RelativePoint.TopLeft;
        child.RenderTransform = _scale == 1 ? null : new ScaleTransform(_scale, _scale);
        child.Arrange(new Rect(at * _scale, size));
    }
}

/// <summary>A window's timers: with <see cref="Fit"/> one above the other, each an equal share of the height; else in rows as wide as they are.</summary>
public sealed class TimersPanel : WrapPanel
{
    public static readonly StyledProperty<bool> FitProperty = AvaloniaProperty.Register<TimersPanel, bool>(nameof(Fit));

    static TimersPanel() => AffectsMeasure<TimersPanel>(FitProperty);

    public bool Fit
    {
        get => GetValue(FitProperty);
        set => SetValue(FitProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!Fit || Children.Count == 0 || double.IsInfinity(constraint.Height)) return base.MeasureOverride(constraint);
        var share = constraint.WithHeight(constraint.Height / Children.Count);
        foreach (var child in Children) child.Measure(share);
        return new Size(Children.Max(c => c.DesiredSize.Width), constraint.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!Fit || Children.Count == 0) return base.ArrangeOverride(finalSize);
        var height = finalSize.Height / Children.Count;
        for (var i = 0; i < Children.Count; i++) Children[i].Arrange(new Rect(0, i * height, finalSize.Width, height));
        return finalSize;
    }
}

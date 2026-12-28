using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>
/// The dotted branch lines before an entry of a nested list, as classic Windows trees (and zMUD's zone list) draw them: a
/// vertical line for each level that goes on below the row, and a branch to the entry. Takes no space at the top level.
/// </summary>
public sealed class TreeGuides : Control
{
    /// <summary>One entry per level: whether the line at that level goes on below this row.</summary>
    public static readonly StyledProperty<IReadOnlyList<bool>?> GuidesProperty =
        AvaloniaProperty.Register<TreeGuides, IReadOnlyList<bool>?>(nameof(Guides));

    private const double Step = 18, LineAt = 14, Gap = 3;

    static TreeGuides()
    {
        AffectsMeasure<TreeGuides>(GuidesProperty);
        AffectsRender<TreeGuides>(GuidesProperty, TextElement.ForegroundProperty);
    }

    public IReadOnlyList<bool>? Guides { get => GetValue(GuidesProperty); set => SetValue(GuidesProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(Guides is { Count: > 0 } g ? LineAt + g.Count * Step : 0, 0);

    public override void Render(DrawingContext context)
    {
        if (Guides is not { Count: > 0 } guides) return;
        var brush = GetValue(TextElement.ForegroundProperty) ?? Brushes.Gray;
        double height = Bounds.Height, middle = Math.Floor(height / 2);
        using var _ = context.PushOpacity(0.7);
        for (var level = 0; level < guides.Count; level++)
        {
            var x = LineAt + level * Step;
            var last = level == guides.Count - 1;
            if (!last && !guides[level]) continue;
            for (var y = 0.0; y < (guides[level] ? height : middle + 1); y += 2) context.FillRectangle(brush, new Rect(x, y, 1, 1));
            if (last)
                for (var dx = 2.0; dx < Step - Gap; dx += 2) context.FillRectangle(brush, new Rect(x + dx, middle, 1, 1));
        }
    }
}

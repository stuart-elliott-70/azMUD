using AzMud.App.Docking;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Controls.ProportionalStackPanel;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace AzMud.App.Views;

/// <summary>
/// Keeps a button bar or the status strip docked above or below the output exactly as high as its rows: when its buttons
/// or the window's size change, its dock takes the height it needs and the output's dock takes up the difference. A bar
/// sharing its dock with other tabs, at a side of the output or in its own window is left alone. Such a strip keeps its
/// height when a splitter beside it is dragged: the drag resizes the docks on either side of the strip.
/// </summary>
internal sealed class StripFit
{
    private const double Tolerance = 1.5;
    private readonly Control _view;
    private double _needed;
    private (double Needed, double Height, double Extent) _tried;
    private bool _posted;

    public StripFit(Control view)
    {
        _view = view;
        view.SizeChanged += (_, _) => Post();
        view.AttachedToVisualTree += (_, _) => { _tried = default; Post(); };
    }

    /// <summary>The view measured: the height its content wants at its width.</summary>
    public void Measured(double needed)
    {
        if (Math.Abs(needed - _needed) < 0.5) return;
        _needed = needed;
        Post();
    }

    private void Post()
    {
        if (_posted) return;
        _posted = true;
        Dispatcher.UIThread.Post(() => { _posted = false; Fit(); }, DispatcherPriority.Loaded);
    }

    private void Fit()
    {
        if (_needed <= 0 || !_view.IsEffectivelyVisible) return;
        if (_view.FindAncestorOfType<ProportionalStackPanel>() is not { Orientation: Avalonia.Layout.Orientation.Vertical } panel) return;
        var dock = _view.GetVisualAncestors().OfType<Control>().TakeWhile(c => !ReferenceEquals(c, panel))
            .Select(c => c.DataContext).OfType<IToolDock>().FirstOrDefault();
        if (dock is not { VisibleDockables.Count: 1, Owner: IProportionalDock split }) return;
        var siblings = (split.VisibleDockables ?? []).Where(d => d is not IProportionalDockSplitter && !ReferenceEquals(d, dock)).ToList();
        if (siblings.FirstOrDefault(HoldsDocuments) is not { } output) return;

        var extent = Extent(panel);
        var now = (_needed, _view.Bounds.Height, extent);
        if (extent <= 0 || now == _tried || Math.Abs(_needed - _view.Bounds.Height) <= Tolerance) return;
        _tried = now;
        if (!double.IsFinite(dock.Proportion) || !double.IsFinite(output.Proportion)) return;
        // The output keeps at least a tenth.
        var change = Math.Min((_needed - _view.Bounds.Height) / extent, output.Proportion - 0.1);
        if (dock.Proportion + change <= 0) return;
        output.Proportion -= change;
        dock.Proportion += change;
    }

    // ------------------------------------------------------------------ dragging a splitter beside a strip

    private const double MinimumHeight = 75; // as the library's own
    private static (ProportionalStackPanelSplitter Splitter, IDockable Above, IDockable Below, double Start, double AboveShare, double BelowShare)? _drag;

    static StripFit()
    {
        InputElement.PointerEnteredEvent.AddClassHandler<ProportionalStackPanelSplitter>((splitter, _) =>
            splitter.IsResizingEnabled = Around(splitter) is not { } around || around is { Above: not null, Below: not null });
        InputElement.PointerPressedEvent.AddClassHandler<ProportionalStackPanelSplitter>(Pressed, RoutingStrategies.Tunnel);
        InputElement.PointerMovedEvent.AddClassHandler<ProportionalStackPanelSplitter>(Moved, RoutingStrategies.Tunnel);
        InputElement.PointerReleasedEvent.AddClassHandler<ProportionalStackPanelSplitter>(Released, RoutingStrategies.Tunnel);
        InputElement.PointerCaptureLostEvent.AddClassHandler<ProportionalStackPanelSplitter>((_, _) => _drag = null);

        InputElement.PointerPressedEvent.AddClassHandler<ProportionalStackPanelSplitter>((splitter, e) =>
        {
            if (e.GetCurrentPoint(splitter).Properties.IsLeftButtonPressed && splitter.IsResizingEnabled) Hold(splitter);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<ProportionalStackPanelSplitter>((_, _) => Hold(null),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerCaptureLostEvent.AddClassHandler<ProportionalStackPanelSplitter>((_, _) => Hold(null), handledEventsToo: true);
    }

    // ------------------------------------------------------------------ any splitter between docks

    /// <summary>On a splitter for as long as the mouse holds it: the pointer may run ahead of the thin line, so :pointerover comes and goes.</summary>
    internal const string HeldClass = "held";
    private static ProportionalStackPanelSplitter? _held;

    /// <summary>Whether the mouse holds a splitter between docks, so that the sizes of the windows beside it are not final.</summary>
    internal static bool IsSplitterHeld => _held is { } held && TopLevel.GetTopLevel(held) is not null;

    private static void Hold(ProportionalStackPanelSplitter? splitter)
    {
        _held?.Classes.Remove(HeldClass);
        _held = splitter;
        splitter?.Classes.Add(HeldClass);
    }

    /// <summary>The docks a splitter beside a strip resizes, past the strips (null: none there); null when it is not beside a strip.</summary>
    private static (ProportionalStackPanel Panel, IDockable? Above, IDockable? Below)? Around(ProportionalStackPanelSplitter splitter)
    {
        if (splitter.FindAncestorOfType<ProportionalStackPanel>() is not { Orientation: Avalonia.Layout.Orientation.Vertical } panel) return null;
        var docks = panel.Children.Where(c => c.IsVisible && !ProportionalStackPanel.GetIsCollapsed(c)).ToList();
        var at = docks.FindIndex(c => ReferenceEquals(c, splitter) || c.IsVisualAncestorOf(splitter));
        if (at < 0) return null;
        var above = docks.Take(at).Reverse().Select(c => c.DataContext).OfType<IDockable>().Where(d => d is not IProportionalDockSplitter).ToList();
        var below = docks.Skip(at + 1).Select(c => c.DataContext).OfType<IDockable>().Where(d => d is not IProportionalDockSplitter).ToList();
        if (!above.Concat(below).Any(HoldsDocuments) || !(above.Take(1).Any(IsStrip) || below.Take(1).Any(IsStrip))) return null;
        return (panel, above.FirstOrDefault(d => !IsStrip(d)), below.FirstOrDefault(d => !IsStrip(d)));
    }

    private static void Pressed(ProportionalStackPanelSplitter splitter, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(splitter).Properties.IsLeftButtonPressed || Around(splitter) is not { } around) return;
        e.Handled = true;
        if (around.Above is not { } above || around.Below is not { } below) return;
        _drag = (splitter, above, below, e.GetPosition(around.Panel).Y, above.Proportion, below.Proportion);
        e.Pointer.Capture(splitter);
    }

    private static void Moved(ProportionalStackPanelSplitter splitter, PointerEventArgs e)
    {
        if (_drag is not { } drag || !ReferenceEquals(drag.Splitter, splitter) || splitter.FindAncestorOfType<ProportionalStackPanel>() is not { } panel) return;
        e.Handled = true;
        var extent = Extent(panel);
        if (extent <= 0 || !double.IsFinite(drag.AboveShare) || !double.IsFinite(drag.BelowShare)) return;
        var both = drag.AboveShare + drag.BelowShare;
        var least = Math.Min(MinimumHeight / extent, both / 2);
        var above = Math.Clamp(drag.AboveShare + (e.GetPosition(panel).Y - drag.Start) / extent, least, both - least);
        drag.Above.Proportion = above;
        drag.Below.Proportion = both - above;
    }

    private static void Released(ProportionalStackPanelSplitter splitter, PointerReleasedEventArgs e)
    {
        if (_drag is null) return;
        _drag = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private static double Extent(ProportionalStackPanel panel) =>
        panel.Bounds.Height - panel.Children.Where(c => (c is ContentPresenter p ? p.Child : c) is ProportionalStackPanelSplitter).Sum(c => c.Bounds.Height);

    private static bool IsStrip(IDockable dockable) =>
        dockable is IToolDock { VisibleDockables: { Count: 1 } tools } && tools[0] is (ButtonBarTool or StatusStripTool);

    private static bool HoldsDocuments(IDockable dockable) =>
        dockable is IDocumentDock || dockable is IDock { VisibleDockables: { } children } && children.Any(HoldsDocuments);
}

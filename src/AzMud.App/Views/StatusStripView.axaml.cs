using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Views;

/// <summary>The gauges and status items (a dock tool). A click on a gauge with a command runs it.</summary>
public partial class StatusStripView : UserControl
{
    private readonly StripFit _fit;

    public StatusStripView()
    {
        InitializeComponent();
        _fit = new StripFit(this);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Control)?.DataContext is GaugeViewModel { HasCommand: true } gauge)
            {
                gauge.ClickCommand.Execute(null);
                e.Handled = true;
            }
        });
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // What it wants without a limit first: under a limit a measured height never exceeds it.
        _fit.Measured(base.MeasureOverride(availableSize.WithHeight(double.PositiveInfinity)).Height);
        return base.MeasureOverride(availableSize);
    }

    /// <summary>The strip's border (tests, screenshot tour).</summary>
    public Border StripBorder => Strip;
}

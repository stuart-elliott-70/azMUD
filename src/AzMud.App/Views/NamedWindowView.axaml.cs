using System.ComponentModel;
using AzMud.App.Controls;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>A named window's output (a dock tool), in the window's own colours when it has them.</summary>
public partial class NamedWindowView : UserControl
{
    private NamedWindowViewModel? _subscribed;

    public NamedWindowView()
    {
        InitializeComponent();
    }

    /// <summary>The window's own font (Window Options), else the session's output font.</summary>
    public static IMultiValueConverter FontConverter { get; } = new FuncMultiValueConverter<object?, FontFamily>(values =>
        values.OfType<string>().FirstOrDefault() is { Length: > 0 } own ? new FontFamily(own)
            : values.OfType<FontFamily>().FirstOrDefault() ?? FontFamily.Default);

    /// <summary>The window's own font size, else the session's.</summary>
    public static IMultiValueConverter FontSizeConverter { get; } = new FuncMultiValueConverter<object?, double>(values =>
        values.OfType<double>().FirstOrDefault(size => size > 0, 13));

    public MudOutputView Output => OutputView;

    /// <summary>The window's own command line (shown with Window Options › Show Command Line).</summary>
    public CommandTextBox CommandInput => CommandLine;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old) old.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribed = DataContext as NamedWindowViewModel;
        if (_subscribed is { } vm) vm.PropertyChanged += OnViewModelPropertyChanged;
        ApplyColors();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NamedWindowViewModel.WindowForeground) or nameof(NamedWindowViewModel.WindowBackground)) ApplyColors();
    }

    private void ApplyColors()
    {
        var vm = _subscribed;
        foreach (var view in new[] { OutputView.Main, OutputView.Live }) Set(view, MudTextView.ForegroundProperty, vm?.WindowForeground);
        Set(OutputView.Main, MudTextView.BackgroundProperty, vm?.WindowBackground);
        Set(OutputView, BackgroundProperty, vm?.WindowBackground);
        Set(TimersArea, Border.BackgroundProperty, vm?.WindowBackground);
        Set(TimersArea, TextElement.ForegroundProperty, vm?.WindowForeground);
    }

    private static void Set(AvaloniaObject target, StyledProperty<IBrush?> property, IBrush? value)
    {
        if (value is null) target.ClearValue(property);
        else target.SetValue(property, value);
    }
}

using AzMud.App.ViewModels;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>The session's timers: add, change, start and delete them. Stays open beside the main window.</summary>
public partial class TimersWindow : Window
{
    public TimersWindow()
    {
        InitializeComponent();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        (DataContext as TimersViewModel)?.OnClosed();
    }
}

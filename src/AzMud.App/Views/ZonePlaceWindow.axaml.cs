using Avalonia.Controls;

namespace AzMud.App.Views;

public partial class ZonePlaceWindow : Window
{
    public ZonePlaceWindow()
    {
        InitializeComponent();
        Opened += (_, _) => (NameBox.IsEffectivelyVisible ? (Control)NameBox : ParentBox).Focus();
    }
}

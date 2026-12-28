using System.Globalization;
using AzMud.App.Preferences;
using Avalonia;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// The main window's position and size across launches (cMUD's <c>WindowLeft</c>, <c>WindowTop</c>,
/// <c>WindowWidth</c>, <c>WindowHeight</c>; azMUD's <c>RestoreWindow</c> switches it off): saved as the window closes. The
/// window always opens maximised on the primary monitor; the saved size is the one it has when it is restored.
/// </summary>
public static class WindowPlacement
{
    /// <summary>The saved bounds (pixels: left, top, width, height), or null when there are none.</summary>
    public static (int Left, int Top, int Width, int Height)? Saved(PreferenceService prefs)
    {
        var v = PreferenceCatalog.WindowBoundsIds.Select(id => prefs.GetInt(id, null)).ToArray();
        return v[2] < 200 || v[3] < 150 ? null : (v[0], v[1], v[2], v[3]);
    }

    /// <summary>
    /// Opens <paramref name="window"/> (before it is shown) maximised on the primary monitor, whichever monitor it was on
    /// when azMUD last closed. Its size when it is restored is the saved one, if any, centred on that monitor.
    /// </summary>
    public static bool Restore(Window window, PreferenceService prefs)
    {
        if (!prefs.GetBool("RestoreWindow", null)) return false;
        if (Saved(prefs) is { } b)
        {
            window.Width = Math.Max(window.MinWidth, b.Width);
            window.Height = Math.Max(window.MinHeight, b.Height);
        }
        if (window.Screens?.Primary is { } primary)
        {
            // Windows maximises a window on the monitor its normal position is on.
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = CentredOn(primary.WorkingArea, window.Width, window.Height, primary.Scaling);
        }
        window.WindowState = WindowState.Maximized;
        return true;
    }

    /// <summary>The position (pixels) that centres a window of this size (DIPs) in <paramref name="area"/>, its title bar inside it.</summary>
    internal static PixelPoint CentredOn(PixelRect area, double width, double height, double scaling) => new(
        area.X + Math.Max(0, (area.Width - (int)(width * scaling)) / 2),
        area.Y + Math.Max(0, (area.Height - (int)(height * scaling)) / 2));

    /// <summary>Saves <paramref name="window"/>'s bounds (as it closes). A maximised window keeps its normal bounds.</summary>
    public static void Save(Window window, PreferenceService prefs)
    {
        var maximized = window.WindowState is WindowState.Maximized or WindowState.FullScreen;
        var edits = new List<PreferenceEdit> { new(prefs.Definition("WindowMaximized"), null, maximized ? "1" : "0") };
        if (window.WindowState == WindowState.Normal)
        {
            var values = new[] { window.Position.X, window.Position.Y, (int)Math.Round(window.Width), (int)Math.Round(window.Height) };
            for (var i = 0; i < 4; i++)
                edits.Add(new PreferenceEdit(prefs.Definition(PreferenceCatalog.WindowBoundsIds[i]), null, values[i].ToString(CultureInfo.InvariantCulture)));
        }
        prefs.Apply(edits);
    }
}

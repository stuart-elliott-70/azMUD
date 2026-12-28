using System.Text.RegularExpressions;
using AzMud.App.Preferences;
using AzMud.App.Services;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Shortcuts are named as the platform names them: ⌘S on a Mac, Ctrl+S on Windows and Linux.</summary>
public class PlatformKeyNamesTests
{
    [Theory]
    [InlineData("Save (⌘S)", "Save (Ctrl+S)")]
    [InlineData("Redo (⇧⌘Z)", "Redo (Ctrl+Shift+Z)")]
    [InlineData("Previous match (⇧Enter)", "Previous match (Shift+Enter)")]
    [InlineData("Aliases (⌘-click to combine)", "Aliases (Ctrl+click to combine)")]
    [InlineData("Back (⌘[)", "Back (Ctrl+[)")]
    [InlineData("Move up (⌘↑)", "Move up (Ctrl+↑)")]
    [InlineData("⌃⌥+key, ⌘⇧↩", "Ctrl+Alt+key, Ctrl+Shift+Enter")]
    [InlineData("Nothing here", "Nothing here")]
    public void Key_signs_become_names_except_on_a_Mac(string text, string elsewhere)
    {
        Assert.Equal(elsewhere, PlatformInfo.Keys(text, mac: false));
        Assert.Equal(text, PlatformInfo.Keys(text, mac: true));
    }

    /// <summary>No text in a view's XAML shows a Mac key sign to everyone: it goes through {svc:Keys} (or PerPlatform).</summary>
    [Fact]
    public void Views_show_no_Mac_key_signs_of_their_own()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "AzMud.App"))) root = Path.GetDirectoryName(root)!;
        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.axaml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(Regex.Replace(File.ReadAllText(f), "<!--.*?-->", "", RegexOptions.Singleline), "\"[^\"]*[⌃⌥⇧⌘][^\"]*\"")
                .Select(m => Path.GetFileName(f) + ": " + m.Value))
            .Where(t => !t.Contains("\"{svc:"));
        Assert.Empty(found);
    }

    [Fact]
    public void Preference_help_names_the_keys_of_this_platform()
    {
        if (PlatformInfo.IsMacOS) return;
        Assert.DoesNotContain(PreferenceCatalog.Default.Definitions, p => Regex.IsMatch(p.Help ?? "", "[⌃⌥⇧⌘]"));
    }
}

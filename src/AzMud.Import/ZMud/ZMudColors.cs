using System.Globalization;
using AzMud.Core.Model;

namespace AzMud.Import.ZMud;

/// <summary>zMUD colour attributes: the text colour (0 to 15) plus 16 × the background (0 to 7).</summary>
internal static class ZMudColors
{
    /// <summary>
    /// Sets the text and background colour extensions the button bar draws from a zMUD attribute. 0 is the default colour;
    /// only the low byte is the colour (<c>#BUTTON</c>'s 32803 is 35 with another option set).
    /// </summary>
    public static void SetButtonColor(SettingItem item, int attribute, string backKey)
    {
        attribute &= 0xFF;
        if (attribute == 0) return;
        item.SetExtension("button.textColor", (attribute & 15).ToString(CultureInfo.InvariantCulture));
        item.SetExtension(backKey, ((attribute >> 4) & 7).ToString(CultureInfo.InvariantCulture));
    }
}

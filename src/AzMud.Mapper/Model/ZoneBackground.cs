using System.Globalization;

namespace AzMud.Mapper.Model;

/// <summary>
/// The picture behind a zone (<c>ZoneTbl.Background</c>): the image file, how strongly it is drawn and where. cMUD keeps
/// only the file name in the field; azMUD adds <c>|strength</c> and <c>|fit</c> when they are not the defaults (a
/// <c>|</c> can't be part of a file name).
/// </summary>
/// <param name="File">The image: a full path, or one relative to the map file's folder. Empty: no picture.</param>
/// <param name="Strength">How strongly the picture is drawn, in percent: 100 covers the background colour, less lets it through.</param>
/// <param name="Fit">One picture stretched behind the whole zone, instead of repeated as tiles.</param>
public readonly record struct ZoneBackground(string File, int Strength = 100, bool Fit = false)
{
    /// <summary>The faintest strength there is.</summary>
    public const int MinStrength = 5;

    /// <summary>The strength offered for a new picture: visible, but well behind the rooms.</summary>
    public const int NewStrength = 35;

    /// <summary>The image types that can be drawn (an animated GIF shows its first frame).</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];

    public bool IsEmpty => string.IsNullOrWhiteSpace(File);

    public static ZoneBackground Parse(string? text)
    {
        var parts = (text ?? "").Split('|');
        var strength = 100;
        var fit = false;
        foreach (var p in parts.Skip(1))
        {
            if (int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) strength = Math.Clamp(n, MinStrength, 100);
            else if (p.Trim().Equals("fit", StringComparison.OrdinalIgnoreCase)) fit = true;
        }
        return new ZoneBackground(parts[0].Trim(), strength, fit);
    }

    /// <summary>The value of the <c>Background</c> field.</summary>
    public override string ToString() => IsEmpty ? ""
        : File + (Strength is < 100 ? "|" + Strength.ToString(CultureInfo.InvariantCulture) : "") + (Fit ? "|fit" : "");

    /// <summary>The image's full path; a relative one is looked up in <paramref name="mapFolder"/>.</summary>
    public string? FullPath(string? mapFolder)
    {
        if (IsEmpty) return null;
        if (Path.IsPathFullyQualified(File)) return File;
        return mapFolder is { Length: > 0 } ? Path.Combine(mapFolder, File) : null;
    }
}

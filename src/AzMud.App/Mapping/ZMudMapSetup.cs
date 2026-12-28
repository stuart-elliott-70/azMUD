using System.Text;
using AzMud.App.ViewModels;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Storage;
using AzMud.Mapper.Tracking;

namespace AzMud.App.Mapping;

/// <summary>What comes with a zMUD map besides the rooms: its mapper configuration (<c>.zfg</c>) and how its rooms are named.</summary>
public static class ZMudMapSetup
{
    /// <summary>
    /// Puts what <paramref name="zfg"/> says about the MUD's rooms into <paramref name="settings"/>: the exit line keyword
    /// and the prompt pattern. Returns what was taken, for a message, and the error of a pattern that is not valid.
    /// </summary>
    public static (IReadOnlyList<string> Imported, string? Error) ApplyConfiguration(CmudMapperConfigFile zfg, MapperSettings settings)
    {
        var imported = new List<string>();
        string? error = null;
        if (zfg.ExitPattern is { } exits)
        {
            settings.ExitPattern = exits;
            imported.Add($"the exit keyword '{zfg.ExitKeyword}'");
        }
        if (zfg.PromptPattern.Trim().Length > 0)
        {
            (var regex, error) = ScriptAnalysis.CompilePattern(zfg.PromptPattern, zfg.PromptIsRegex);
            if (regex is not null)
            {
                settings.PromptPattern = regex;
                imported.Add($"the prompt pattern {zfg.PromptPattern}");
            }
        }
        return (imported, error);
    }

    /// <summary>
    /// The mapper settings for the zMUD map <paramref name="mdbPath"/>, converted to <paramref name="map"/>:
    /// <paramref name="current"/> with the <c>.zfg</c> of the same name next to the map, if any, and without room names when
    /// zMUD named the rooms by the first sentence of their descriptions, as it does for a MUD that shows no names.
    /// </summary>
    public static MapperSettings SettingsFor(string mdbPath, MapDatabase map, MapperSettings current)
    {
        var settings = current.Clone();
        var stem = Path.GetFileNameWithoutExtension(mdbPath);
        var zfg = Beside(mdbPath, "*.zfg").FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase));
        if (zfg is not null && CmudMapperConfigFile.Load(zfg) is { IsDecoded: true } config) ApplyConfiguration(config, settings);

        int described = 0, bySentence = 0;
        foreach (var room in map.Rooms)
        {
            if (room.IsDeleted || room.Name.Length == 0 || room.Description.Length == 0) continue;
            described++;
            if (room.Name == ParagraphRoomCapture.FirstSentence(room.Description)) bySentence++;
        }
        if (bySentence * 2 > described) settings.CaptureName = false;
        return settings;
    }

    /// <summary>
    /// The zMUD map that belongs to the settings file <paramref name="mudPath"/>: the <c>.mdb</c> in the same folder that
    /// the settings name, else the one named after them (<c>Name.mdb</c>, <c>Name_map.mdb</c>). Null when there is none.
    /// </summary>
    public static string? FindMap(string mudPath)
    {
        var maps = Beside(mudPath, "*.mdb").ToList();
        if (maps.Count == 0) return null;
        try
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(mudPath));
            var stem = Path.GetFileNameWithoutExtension(mudPath);
            var found = maps.FirstOrDefault(m => text.Contains("\\" + Path.GetFileName(m), StringComparison.OrdinalIgnoreCase))
                        ?? maps.FirstOrDefault(m => Path.GetFileNameWithoutExtension(m) is var n &&
                            (n.Equals(stem, StringComparison.OrdinalIgnoreCase) || n.Equals(stem + "_map", StringComparison.OrdinalIgnoreCase)));
            return found is not null && ZMudMapImporter.IsZMudMap(found) ? found : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Beside(string path, string pattern) =>
        Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder && Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, pattern, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            : [];
}

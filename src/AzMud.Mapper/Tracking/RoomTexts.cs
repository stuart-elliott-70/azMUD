using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AzMud.Mapper.Tracking;

/// <summary>
/// Every description <c>#REREAD</c> has seen in each room, in a file next to the map (<c>name.texts.json</c>). Some MUDs show a room
/// in other words by day than by night; the map holds one description, and <c>#FINDROOM</c> compares with all of these.
/// </summary>
public sealed class RoomTexts(string? file)
{
    /// <summary>A place whose text never comes back must not grow the file forever: the oldest text goes.</summary>
    public const int MaxPerRoom = 12;

    private static readonly RoomTextsJson Json = new(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private Dictionary<int, List<string>>? _texts;

    /// <summary>The texts seen in a room.</summary>
    public IReadOnlyList<string> Of(int roomId) => Texts.TryGetValue(roomId, out var t) ? t : [];

    /// <summary>Keeps a text, and says whether the room had it already.</summary>
    public bool Add(int roomId, string text)
    {
        text = Plain(text);
        if (text.Length == 0) return true;
        if (!Texts.TryGetValue(roomId, out var own)) Texts[roomId] = own = [];
        if (own.Any(t => Plain(t) == text)) return true;
        own.Add(text);
        if (own.Count > MaxPerRoom) own.RemoveAt(0);
        Save();
        return false;
    }

    /// <summary>The text without the line breaks, which depend on the window's width.</summary>
    internal static string Plain(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private Dictionary<int, List<string>> Texts => _texts ??= Load();

    private Dictionary<int, List<string>> Load()
    {
        try
        {
            if (file is not null && File.Exists(file))
                return JsonSerializer.Deserialize(File.ReadAllText(file), Json.DictionaryInt32ListString) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable: start again, the map itself is not touched.
        }
        return [];
    }

    private void Save()
    {
        if (file is null) return;
        try
        {
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(Texts, Json.DictionaryInt32ListString));
            File.Move(file + ".tmp", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this session only.
        }
    }
}

[JsonSerializable(typeof(Dictionary<int, List<string>>))]
internal sealed partial class RoomTextsJson : JsonSerializerContext;

using System.Globalization;
using System.Text.Json;
using AzMud.Core.Scripting;

namespace AzMud.App.Session;

/// <summary>A countdown timer as it is kept in the session's folder.</summary>
public sealed record SavedCountdown(string Name, string Duration, string Action, string Window, CountdownState State, double RemainingSeconds, DateTimeOffset? EndsAt);

/// <summary>The session's timers in <c>timers.json</c> in its folder, so a running timer goes on after azMUD is restarted.</summary>
public static class CountdownStore
{
    public const string FileName = "timers.json";

    /// <summary>The timers in <paramref name="file"/>; none when there is no such file.</summary>
    /// <exception cref="JsonException">The file is damaged.</exception>
    public static IReadOnlyList<SavedCountdown> Load(string file)
    {
        if (!File.Exists(file)) return [];
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        var timers = new List<SavedCountdown>();
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("timers", out var list)
            || list.ValueKind != JsonValueKind.Array) return timers;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "name") is not { Length: > 0 } name) continue;
            timers.Add(new SavedCountdown(name, Text(item, "duration"), Text(item, "action"), Text(item, "window"),
                Enum.TryParse<CountdownState>(Text(item, "state"), true, out var state) ? state : CountdownState.Stopped,
                item.TryGetProperty("remaining", out var left) && left.TryGetDouble(out var seconds) ? seconds : 0,
                DateTimeOffset.TryParse(Text(item, "endsAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var ends) ? ends : null));
        }
        return timers;

        static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    /// <summary>Writes the timers (through a temporary file, so a crash leaves the old file).</summary>
    public static void Save(string file, IEnumerable<SavedCountdown> timers)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        using (var stream = File.Create(temporary))
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartArray("timers");
            foreach (var timer in timers)
            {
                json.WriteStartObject();
                json.WriteString("name", timer.Name);
                json.WriteString("duration", timer.Duration);
                json.WriteString("action", timer.Action);
                json.WriteString("window", timer.Window);
                json.WriteString("state", timer.State.ToString().ToLowerInvariant());
                json.WriteNumber("remaining", timer.RemainingSeconds);
                if (timer.EndsAt is { } ends) json.WriteString("endsAt", ends.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        File.Move(temporary, file, overwrite: true);
    }
}

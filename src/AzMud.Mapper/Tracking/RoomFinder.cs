using System.Text.RegularExpressions;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Tracking;

/// <summary>What <see cref="RoomFinder.Find"/> found.</summary>
/// <param name="Room">The room, or null when no room of the map fits.</param>
/// <param name="Candidates">How many rooms fit equally well (the nearest one is <paramref name="Room"/>).</param>
public readonly record struct RoomMatch(MapRoom? Room, int Candidates);

/// <summary>A room the MUD showed, and the exit (<see cref="RoomFinder.Key"/>) that led there from the one before (null: none known).</summary>
public readonly record struct RoomStep(string? Direction, RoomObservation Room);

/// <summary>
/// Actions › Find Location on MUD for MUDs without room numbers: finds the room that fits the MUD's text, its exits and
/// the last rooms walked through.
/// <list type="bullet">
/// <item>The text is compared sentence by sentence, so it may differ from the stored description by the weather, the time of
/// day or a festival, and may have other output in front of it (people arriving, chat). Sentences that few rooms have count
/// most; with the same exits, the same last words count for more than all the rest.</item>
/// <item>The exits count by themselves, and so do the directions the text names ("a chasm to the north and northwest"):
/// wide open land has the same scenery dealt out anew at every visit, and only these stay.</item>
/// <item>The rooms walked through before must be on the map too, in the same directions. This is what tells the rooms of
/// open land apart.</item>
/// </list>
/// Of rooms that fit equally well, the one the fewest steps from where the map thinks we are is taken.
/// </summary>
public static partial class RoomFinder
{
    /// <summary>How many rooms walked through are worth remembering.</summary>
    public const int MaxSteps = 13;

    /// <summary>The least the text (with the exits) of the room we are in must resemble the map's for a room to be taken...</summary>
    public const double MinLikeness = 0.2;

    /// <summary>
    /// ...or else the least it must score, as the average over the rooms walked through. The same exits and named directions alone
    /// (<see cref="SameExits"/> + <see cref="NamedDirections"/>) are not enough: some of the text must fit.
    /// </summary>
    public const double MinScore = 0.55;

    private const double SameExits = 0.25;
    private const double NamedDirections = 0.25;

    /// <summary>What each room further back counts for, compared to the one after it.</summary>
    private const double Fade = 0.9;

    /// <summary>Rooms this close to the best one fit equally well.</summary>
    private const double Tie = 0.02;

    /// <summary>How many words the end of a description is.</summary>
    private const int EndingWords = 10;

    /// <summary>A sentence that no more rooms than this have tells where we are.</summary>
    private const int FewRooms = 5;

    /// <summary>A room of the map as it is compared.</summary>
    private sealed record Known(MapRoom Room, string Text, HashSet<string> Sentences, string[] Words, HashSet<string> Exits, HashSet<int> Named);

    /// <param name="db">The map.</param>
    /// <param name="steps">The rooms walked through, the oldest first; the last one is where we are.</param>
    /// <param name="nearRoomId">Where the map thinks we are.</param>
    public static RoomMatch Find(MapDatabase db, IReadOnlyList<RoomStep> steps, int nearRoomId)
    {
        if (steps.Count == 0) return default;
        var rooms = new List<Known>();
        var index = new Dictionary<int, int>();
        var count = new Dictionary<string, int>(); // how many rooms have each sentence
        foreach (var r in db.Rooms)
        {
            if (r.IsDeleted) continue;
            var own = Sentences(r.Description);
            own.UnionWith(Sentences(r.Name));
            if (own.Count == 0) continue;
            foreach (var s in own) count[s] = count.GetValueOrDefault(s) + 1;
            index[r.Id] = rooms.Count;
            rooms.Add(new Known(r, r.Description, own, Words(r.Description), db.ExitsFrom(r.Id).Select(ExitKey).ToHashSet(), Named(own)));
        }
        if (rooms.Count == 0) return default;

        // Each room's score for being the last of the steps so far: its own fit, and the best of the rooms that lead to it.
        double[] score = [];
        double[] likeness = [];
        double full = 0; // the score of a room that fits by 1 at every step
        foreach (var step in steps)
        {
            (var next, likeness) = Fit(rooms, count, step.Room);
            if (score.Length == 0 || step.Direction is not { } direction) full = 1;
            else
            {
                var before = new double[next.Length];
                for (var i = 0; i < rooms.Count; i++)
                {
                    if (score[i] == 0 || !rooms[i].Exits.Contains(direction)) continue;
                    foreach (var e in db.ExitsFrom(rooms[i].Room.Id))
                        if (!e.IsStub && ExitKey(e) == direction && index.TryGetValue(e.ToId, out var to)) before[to] = Math.Max(before[to], score[i]);
                }
                for (var i = 0; i < next.Length; i++) next[i] += Fade * before[i];
                full = 1 + Fade * full;
            }
            score = next;
        }
        var best = score.Max();
        if (best < MinScore * full && !likeness.Where((l, i) => l >= MinLikeness && score[i] >= best - Tie).Any()) return default;
        var fits = rooms.Where((_, i) => score[i] >= best - Tie).Select(r => r.Room).ToList();
        return new RoomMatch(fits.Count == 1 ? fits[0] : Nearest(db, fits, nearRoomId), fits.Count);
    }

    /// <summary>
    /// The rooms that fit a description and its exits, the best first, for a place that is not ours (a room seen in a
    /// crystal ball): with the same exits, the same named directions and the same last words when there are any, else the
    /// ones whose text is most alike.
    /// </summary>
    /// <returns>
    /// The rooms, how much of each fits (0 to 1), and whether it is more than a guess: the same exits, and nearly all of the
    /// text or the same landmark at its end ("... a chasm to the north."). The scenery of open land is dealt out anew all the time.
    /// </returns>
    public static List<(MapRoom Room, double Likeness, bool Sure)> Rank(MapDatabase db, RoomObservation seen, int max, RoomTexts? texts = null)
    {
        var rooms = new List<Known>();
        var count = new Dictionary<string, int>();
        foreach (var r in db.Rooms)
        {
            if (r.IsDeleted) continue;
            // The map's text, and the others the room is known to have at times (#REREAD).
            var all = new List<string> { r.Description };
            if (texts?.Of(r.Id) is { Count: > 0 } more) all.AddRange(more.Where(t => t != RoomTexts.Plain(r.Description)));
            HashSet<string>? exitKeys = null;
            var ofRoom = new HashSet<string>();
            foreach (var text in all)
            {
                var own = Sentences(text);
                if (own.Count == 0) continue;
                ofRoom.UnionWith(own);
                rooms.Add(new Known(r, text, own, Words(text), exitKeys ??= db.ExitsFrom(r.Id).Select(ExitKey).ToHashSet(), Named(own)));
            }
            foreach (var s in ofRoom) count[s] = count.GetValueOrDefault(s) + 1;
        }
        var (fit, likeness) = Fit(rooms, count, seen);
        var exits = seen.Exits?.Select(e => Key(e.Direction)).ToHashSet() ?? [];
        var exact = Enumerable.Range(0, rooms.Count).Any(i => fit[i] >= 0.9 && likeness[i] >= 0.9);
        var landmark = Split(seen.Description ?? "").LastOrDefault() is { } last && DirectionWord().IsMatch(last) ? last : null;
        // The MUD may word a landmark in another way ("a wall to the north", "a rampart northwards"), but not turn it:
        // the directions of the sentences at the end that name any count too.
        var ends = Ends(seen.Description ?? "");
        var turned = new int[rooms.Count]; // how many of them are the same, from the last back
        if (exits.Count > 0 && ends.Length > 0)
            for (var i = 0; i < rooms.Count; i++)
                if (likeness[i] > 0 && rooms[i].Exits.SetEquals(exits) && Ends(rooms[i].Text) is { Length: > 0 } own && own[0] == ends[0])
                {
                    turned[i] = own.SequenceEqual(ends) ? 2 : 1;
                    fit[i] += turned[i] == 2 ? 0.75 : 0.25;
                }
        var alone = Enumerable.Range(0, rooms.Count).Where(i => turned[i] == 2).Select(i => rooms[i].Room.Id).Distinct().Count() == 1;
        return Enumerable.Range(0, rooms.Count).Where(i => turned[i] == 2 || likeness[i] >= MinLikeness || fit[i] >= 1)
            .OrderByDescending(i => fit[i]).ThenByDescending(i => rooms[i].Text == rooms[i].Room.Description) // of equals, the text seen last
            .DistinctBy(i => rooms[i].Room.Id).Take(max).Select(i => (rooms[i].Room, likeness[i], Sure(i))).ToList();

        // One landmark is not much: another room that shares some of the text may have it too.
        // The same scenery all over is chance in open land, unless something in it is found in hardly any other room.
        bool Telling(int i) => ends.Length > 0 || rooms[i].Sentences.Any(s => count[s] <= FewRooms);
        bool Sure(int i) => exact ? likeness[i] >= 0.9 && Telling(i)
            : turned[i] == 2 && (ends.Length > 1 || alone) || landmark is not null && rooms[i].Exits.SetEquals(exits) && Split(rooms[i].Text).LastOrDefault() == landmark;
    }

    /// <summary>How well each room by itself fits what the MUD showed, and how much of that is the text.</summary>
    private static (double[] Fit, double[] Likeness) Fit(List<Known> rooms, Dictionary<string, int> count, RoomObservation obs)
    {
        var fit = new double[rooms.Count];
        var likenesses = new double[rooms.Count];
        var text = obs.Description is { Length: > 0 } d ? d : obs.Name;
        if (text is null) return (fit, likenesses);
        var seen = Observed(text);
        if (obs.Name is { Length: > 0 } name) seen.UnionWith(Sentences(name));
        double Weight(string s) => 1 / (1 + Math.Sqrt(count[s]));
        var known = seen.Where(count.ContainsKey).Sum(Weight); // other output is in no room, and does not count
        var words = Words(text);
        var named = Named(Sentences(text));
        var exits = obs.Exits?.Select(e => Key(e.Direction)).ToHashSet();
        for (var i = 0; i < fit.Length; i++)
        {
            var room = rooms[i];
            double shared = 0, own = 0;
            foreach (var s in room.Sentences)
            {
                var w = Weight(s);
                own += w;
                if (seen.Contains(s)) shared += w;
            }
            var likeness = shared / (known + own - shared);
            if (exits is not { Count: > 0 }) // the MUD showed no exits: the text alone decides
            {
                fit[i] = shared > 0 ? likeness + SameExits + NamedDirections : 0;
                likenesses[i] = likeness;
                continue;
            }
            var agreement = Agreement(exits, room.Exits);
            likenesses[i] = agreement * likeness;
            fit[i] = agreement * (likeness + NamedDirections * Agreement(named, room.Named));
            if (agreement == 1) fit[i] += SameExits + (shared > 0 && SameEnding(room.Words, words) ? 1 : 0);
        }
        return (fit, likenesses);
    }

    internal static HashSet<string> ExitKeys(MapDatabase db, int roomId) => db.ExitsFrom(roomId).Select(ExitKey).ToHashSet();

    private static string ExitKey(MapExit e) => MapDirs.IsStandard(e.Direction) ? e.Direction.ToString().ToLowerInvariant() : Key(e.Command);

    /// <summary>The end of a description hardly ever changes.</summary>
    private static bool SameEnding(string[] own, string[] seen)
    {
        var n = Math.Min(EndingWords, own.Length);
        return n > 0 && seen.Length >= n && own.AsSpan(own.Length - n).SequenceEqual(seen.AsSpan(seen.Length - n), StringComparer.OrdinalIgnoreCase);
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The name exits and moves are compared by: <c>northeast</c>, or an exit's own command.</summary>
    public static string Key(string direction) =>
        MapDirs.TryParse(direction, out var dir) && MapDirs.IsStandard(dir) ? dir.ToString().ToLowerInvariant() : direction.Trim().ToLowerInvariant();

    [GeneratedRegex(@"\b(?:(?:north|south)(?:east|west)?|east|west)(?=(?:wards?)?\b)")]
    private static partial Regex DirectionWord();

    /// <summary>
    /// The directions named by the last sentence that names any (a bit for each), and by the one before it when that names
    /// some too. The landmarks stand together at the end; a direction further up is scenery ("a chill wind from the east").
    /// </summary>
    private static int[] Ends(string text) =>
        Split(text).Select(l => Named([l]).FirstOrDefault()).Reverse().SkipWhile(n => n == 0).TakeWhile(n => n != 0).Take(2).ToArray();

    /// <summary>The directions each sentence names (a bit for each), for the sentences that name any.</summary>
    private static HashSet<int> Named(IEnumerable<string> sentences)
    {
        var all = new HashSet<int>();
        foreach (var s in sentences)
        {
            var set = 0;
            foreach (var m in DirectionWord().EnumerateMatches(s))
                if (MapDirs.TryParse(s.Substring(m.Index, m.Length), out var dir)) set |= 1 << (int)dir;
            if (set != 0) all.Add(set);
        }
        return all;
    }

    private static double Agreement<T>(HashSet<T> a, HashSet<T> b)
    {
        if (a.Count == 0 && b.Count == 0) return 1;
        var both = a.Count(b.Contains);
        return (double)both / (a.Count + b.Count - both);
    }

    /// <summary>The room the fewest links from <paramref name="from"/>, or the first when none can be reached.</summary>
    private static MapRoom Nearest(MapDatabase db, List<MapRoom> rooms, int from)
    {
        var wanted = rooms.ToDictionary(r => r.Id);
        var visited = new HashSet<int> { from };
        var queue = new Queue<int>(visited);
        while (queue.TryDequeue(out var id))
        {
            if (wanted.TryGetValue(id, out var room)) return room;
            foreach (var e in db.ExitsFrom(id))
                if (!e.IsStub && visited.Add(e.ToId)) queue.Enqueue(e.ToId);
        }
        return rooms[0];
    }

    /// <summary>
    /// The sentences of the MUD's text. The room may start on any line of it, after a line that does not end a sentence,
    /// so the sentence starting at each line counts too.
    /// </summary>
    private static HashSet<string> Observed(string text)
    {
        var lines = text.Split('\n');
        var all = Sentences(text);
        for (var i = 1; i < lines.Length; i++)
            if (Split(string.Join(' ', lines.Skip(i))).FirstOrDefault() is { } first) all.Add(first);
        return all;
    }

    private static HashSet<string> Sentences(string text) => Split(text).ToHashSet();

    private static IEnumerable<string> Split(string text) =>
        text.Split(['.', '!', '?'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant())
            .Where(s => s.Length > 3);
}

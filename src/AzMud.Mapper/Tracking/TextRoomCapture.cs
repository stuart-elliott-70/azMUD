using System.Text.RegularExpressions;
using AzMud.Core.Text;

namespace AzMud.Mapper.Tracking;

/// <summary>
/// Pluggable detection of rooms in plain MUD text (for MUDs without GMCP/MXP room data). The session feeds every
/// displayed line (after triggers, skipping lines marked with <c>#NOMAP</c>); the capture raises
/// <see cref="RoomDetected"/> when it recognises a room. Attach it with <see cref="RoomTrackerExtensions.Attach"/>.
/// </summary>
public interface IRoomTextCapture
{
    /// <summary>Processes one received line. <paramref name="isPrompt"/> is true for prompts / partial lines (GA/EOR).</summary>
    void ProcessLine(string text, bool isPrompt = false);

    /// <summary>Processes one received line with its colours (used for the room-name colour). Defaults to the text.</summary>
    void ProcessLine(StyledLine line, bool isPrompt = false) => ProcessLine(line.Text, isPrompt);

    /// <summary>Discards any partially captured room.</summary>
    void Reset();

    /// <summary>Raised when a complete room was recognised.</summary>
    event EventHandler<RoomObservation>? RoomDetected;

    /// <summary>
    /// <c>#NOMAP</c>: the line must not be used. A trigger may run before or after the line reached the capture: the line
    /// is removed if it was the last one captured, otherwise it is skipped when it arrives.
    /// </summary>
    void IgnoreLine(string text) { }
}

/// <summary>
/// Configuration for <see cref="ParagraphRoomCapture"/>: the equivalent of cMUD's mapper configuration (help,
/// "Manual Mapper configuration": Room Name, Room Description, Room Exits and MUD Prompt pages).
/// </summary>
public sealed class TextCaptureOptions
{
    /// <summary>The default exit-line pattern: <c>[Exits: n e]</c>, <c>Obvious exits: north, south</c>, <c>Exits: none</c>...</summary>
    public const string DefaultExitPattern = @"^\s*[\[(<{]?\s*(?:obvious\s+)?exits?\s*[:\-]\s*(.*?)\s*[\])>}]?\s*\.?\s*$";

    /// <summary>
    /// Regex for the exit line; group 1 (if present) is the exit list. Default <see cref="DefaultExitPattern"/>. This is
    /// cMUD's exit keyword ("Exit Line Contains Key", default <c>exit</c>).
    /// </summary>
    public Regex ExitLine { get; set; } = new(DefaultExitPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>cMUD "Room Name": the MUD shows a room name. Off for MUDs that show only a description (LPmud full mode): the room is then named by its first sentence.</summary>
    public bool CaptureName { get; set; } = true;

    /// <summary>Optional regex identifying the room-name line (group 1 = name). If null, <see cref="NameColor"/> or <see cref="NameLineIndex"/> decides.</summary>
    public Regex? NameLine { get; set; }

    /// <summary>
    /// Colour of room names: when set, the name is the first line of the paragraph whose first visible character has this
    /// foreground colour (e.g. the bold yellow room names of many Diku MUDs). A paragraph without such a line is no room.
    /// </summary>
    public RgbColor? NameColor { get; set; }

    /// <summary>cMUD's name "line number within the paragraph" (0 = first line), used when neither pattern nor colour is set.</summary>
    public int NameLineIndex { get; set; }

    /// <summary>
    /// cMUD's "match room names at the end of the line": a prompt printed in front of the name on the same line
    /// (<c>&lt;100hp&gt; Market Street</c>) is removed from the name.
    /// </summary>
    public bool NameAfterPrompt { get; set; } = true;

    /// <summary>cMUD "Name ends with period": only lines ending with a period are room names.</summary>
    public bool NameEndsWithPeriod { get; set; }

    /// <summary>cMUD "Room Name uses Proper case": only lines starting with a capital letter are room names.</summary>
    public bool NameProperCase { get; set; }

    /// <summary>Optional regex extracting a vnum from the name line (group 1), cMUD's "Parse vNUM".</summary>
    public Regex? VnumInName { get; set; }

    /// <summary>Capture the description (lines between the name and the exits).</summary>
    public bool CaptureDescription { get; set; } = true;

    /// <summary>Exits come before the description (some MUDs show exits right after the name).</summary>
    public bool ExitsBeforeDescription { get; set; }

    /// <summary>
    /// cMUD's "Multiline Exits": the exit list goes on over the lines after the exit line, as a list wrapped onto the next
    /// line (an opening bracket not closed yet: <c>[Exits: north east</c> / <c>south west]</c>) or one exit per line
    /// (<c>Obvious exits:</c> / <c>North - Town Square</c>: the first word of each line that starts with a direction). The
    /// exit line then does not end the room; the paragraph's end does (a prompt or a blank line).
    /// </summary>
    public bool MultiLineExits { get; set; }

    /// <summary>
    /// cMUD's "Exit in Prompt": the exits are in the MUD prompt that ends the room (<c>&lt;100hp Exits: NE&gt;</c>), found
    /// with <see cref="PromptExits"/>. A paragraph without an exit line is then a room when its prompt shows exits.
    /// </summary>
    public bool ExitsInPrompt { get; set; }

    /// <summary>The exits in a prompt (group 1 = the exit list); <see cref="DefaultPromptExitPattern"/> by default.</summary>
    public Regex PromptExits { get; set; } = new(DefaultPromptExitPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The default <see cref="PromptExits"/>: the word "exit" or "exits", then the list up to a closing bracket.</summary>
    public const string DefaultPromptExitPattern = @"\bexits?\s*[:\-]?\s*([^>\])}|]*)";

    /// <summary>
    /// cMUD's "Exit in Room Name": the exits are at the end of the room name line, in brackets
    /// (<c>Market Street (n, e, s)</c>, <c>Market Street [Exits: n e]</c>), found with <see cref="NameExits"/> and taken
    /// off the name. A paragraph without an exit line is then a room when its name line shows exits.
    /// </summary>
    public bool ExitsInName { get; set; }

    /// <summary>The exits at the end of a name line (group 1 = the exit list); <see cref="DefaultNameExitPattern"/> by default.</summary>
    public Regex NameExits { get; set; } = new(DefaultNameExitPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The default <see cref="NameExits"/>: a bracketed list at the end of the line, "Exits:" optional.</summary>
    public const string DefaultNameExitPattern = @"\s*[\[(<{]\s*(?:obvious\s+)?(?:exits?\s*[:\-]?\s*)?([^\])>}]*?)\s*[\])>}]\s*\.?\s*$";

    /// <summary>Optional explicit prompt regex. If null, <c>isPrompt</c> and cMUD's prompt heuristic are used.</summary>
    public Regex? Prompt { get; set; }

    /// <summary>cMUD "Prompt Char": a line starting with this character is a prompt.</summary>
    public char? PromptChar { get; set; }

    /// <summary>Use cMUD's default prompt heuristic (punctuation-heavy, more digits than letters, or <c>[text]</c>/<c>text&gt;</c>).</summary>
    public bool AutoPromptDetect { get; set; } = true;

    /// <summary>Treat a blank line as a paragraph end (cMUD <c>BlankPrompt</c>).</summary>
    public bool BlankLineEndsParagraph { get; set; } = true;

    /// <summary>
    /// Only report rooms while the tracker expects one (a move is queued). Set by <see cref="RoomTrackerExtensions.Attach"/>.
    /// </summary>
    public Func<bool>? IsExpectingRoom { get; set; }

    /// <summary>
    /// True for the first sentence of a room on the map. Without room names it helps to tell where a room starts among the lines
    /// before it. Set by <see cref="RoomTrackerExtensions.Attach"/>.
    /// </summary>
    public Func<string, bool>? IsKnownSentence { get; set; }
}

/// <summary>
/// cMUD-style text capture: lines are grouped into paragraphs (ended by a prompt or blank line); a paragraph containing
/// an exit line is a room. The room name is the first line (or the line matching <see cref="TextCaptureOptions.NameLine"/>,
/// or the first line in <see cref="TextCaptureOptions.NameColor"/>), the description is the lines between name and exits.
/// </summary>
public sealed class ParagraphRoomCapture(TextCaptureOptions? options = null) : IRoomTextCapture
{
    private readonly List<(string Text, RgbColor? Color)> _paragraph = new();
    private readonly List<string> _ignore = new();

    public TextCaptureOptions Options { get; } = options ?? new TextCaptureOptions();

    public event EventHandler<RoomObservation>? RoomDetected;

    /// <summary>Colour of the name line of the last room detected (for "use the colour of the last room name").</summary>
    public RgbColor? LastNameColor { get; private set; }

    public void ProcessLine(string text, bool isPrompt = false) => Process(text, null, isPrompt);

    public void ProcessLine(StyledLine line, bool isPrompt = false) => Process(line.Text, FirstColor(line), isPrompt);

    /// <summary>Processes one line given as its text and the colour of its first visible character (<see cref="FirstColor"/>).</summary>
    public void ProcessLine(string text, RgbColor? color, bool isPrompt) => Process(text, color, isPrompt);

    private void Process(string text, RgbColor? color, bool isPrompt)
    {
        var line = text.TrimEnd('\r', '\n');
        var skip = _ignore.FindIndex(l => l == line);
        if (skip >= 0)
        {
            _ignore.RemoveAt(skip);
            return;
        }
        // Without room names the text decides which room it is, so a prompt left in front of it (an LPmud's "> " when
        // the command was not echoed) ends the paragraph before it and is not part of the room.
        if (!isPrompt && !Options.CaptureName && WithoutPrompt(line) is var rest && rest.Length < line.Length)
        {
            EndParagraph(line[..^rest.Length]);
            line = rest;
        }
        if (!isPrompt && Options.ExitLine.IsMatch(line))
        {
            _paragraph.Add((line, color));
            // Multiline Exits: the list may go on over the next lines; the paragraph's end ends the room.
            if (!Options.ExitsBeforeDescription && !Options.MultiLineExits) EndParagraph();
            return;
        }
        var prompt = isPrompt || IsPromptLine(line);
        if (prompt || (Options.BlankLineEndsParagraph && line.Trim().Length == 0))
        {
            // A prompt line may carry text before the prompt; the paragraph ends here either way (with Exit in Prompt,
            // the prompt's exits are the room's).
            EndParagraph(prompt ? line : null);
            return;
        }
        _paragraph.Add((line, color));
        _lengths.Enqueue(line.Length);
        if (_lengths.Count > 300) _lengths.Dequeue();
    }

    /// <summary>The lengths of the last lines, to see how wide the MUD wraps its text.</summary>
    private readonly Queue<int> _lengths = new();

    /// <summary>The width the MUD wraps its text at: several recent lines come close to it, and hardly any is longer. 0 when unknown.</summary>
    private int WrapWidth()
    {
        const int slack = 12, enough = 3, least = 60;
        var longest = _lengths.Where(l => l >= least).OrderDescending().ToList();
        for (var i = 0; i + enough <= longest.Count; i++)
            if (longest[i] - longest[i + enough - 1] <= slack) return longest[i];
        return 0;
    }

    /// <summary>
    /// Without room names nothing marks the start of a room, and the lines before it (the command typed after the prompt,
    /// people arriving, chat) are in the same paragraph. The room starts at the first line that the MUD wrapped (the next
    /// word did not fit on it), unless only a later text is on the map. Without a wrapped line, it starts after the short lines.
    /// </summary>
    private int RoomStart(IReadOnlyList<(string Text, RgbColor? Color)> lines, int from, int to)
    {
        if (to - from < 2 || WrapWidth() is not (> 0 and var width)) return from;
        bool Wrapped(int i) => i + 1 < to && lines[i].Text.TrimEnd().Length + 1 + lines[i + 1].Text.TrimStart().Split(' ', 2)[0].Length > width - 4;
        bool Known(int i) => FirstSentence(lines[i].Text) is { } sentence && Options.IsKnownSentence?.Invoke(sentence) == true;
        var start = from;
        while (start < to && !Wrapped(start)) start++;
        if (start < to && Known(start)) return start;
        // The wrapped text can be a long chat line: a room the map knows that starts after it goes first.
        for (var i = from; i < to; i++)
            if ((i == from || !Wrapped(i - 1)) && Known(i)) return i;
        if (start < to) return start;
        while (from < to - 1 && lines[from].Text.Length < Math.Min(60, width / 2)) from++;
        return from;
    }

    /// <summary>Forgets the lines so far. When they stop in the middle of a wrapped text, the rest of it is not a room either.</summary>
    public void Reset()
    {
        _skipRest = _paragraph.Count > 0 && WrapWidth() is > 0 and var width && _paragraph[^1].Text.TrimEnd() is var last
            && last.Length > width - 20 && !last.EndsWith('.') && !last.EndsWith('!') && !last.EndsWith('?');
        _paragraph.Clear();
    }

    /// <summary>The paragraph under way began before <see cref="Reset"/>.</summary>
    private bool _skipRest;

    public void IgnoreLine(string text)
    {
        var line = text.TrimEnd('\r', '\n');
        if (_paragraph.Count > 0 && _paragraph[^1].Text == line) _paragraph.RemoveAt(_paragraph.Count - 1);
        else
        {
            _ignore.Add(line);
            if (_ignore.Count > 20) _ignore.RemoveAt(0);
        }
    }

    private void EndParagraph(string? prompt = null)
    {
        if (_skipRest)
        {
            _skipRest = false;
            _paragraph.Clear();
            return;
        }
        if (_paragraph.Count == 0) return;
        var lines = _paragraph.ToList();
        _paragraph.Clear();
        if (Options.IsExpectingRoom is { } expecting && !expecting()) return;
        var obs = Parse(lines, prompt);
        if (obs is not null) RoomDetected?.Invoke(this, obs);
    }

    /// <summary>
    /// Parses a paragraph into a room, or null when it has no exits: no exit line, and (with
    /// <see cref="TextCaptureOptions.ExitsInName"/> / <see cref="TextCaptureOptions.ExitsInPrompt"/>) none in the name line
    /// or in <paramref name="prompt"/>, the prompt that ended the paragraph.
    /// </summary>
    public RoomObservation? Parse(IReadOnlyList<string> lines, string? prompt = null) =>
        Parse(lines.Select(l => (l, (RgbColor?)null)).ToList(), prompt);

    private RoomObservation? Parse(IReadOnlyList<(string Text, RgbColor? Color)> lines, string? prompt)
    {
        var exitIndex = -1;
        Match? exitMatch = null;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var m = Options.ExitLine.Match(lines[i].Text);
            if (!m.Success) continue;
            exitIndex = i;
            exitMatch = m;
            break;
        }
        // Multiline Exits: the lines after the exit line that go on with the list.
        var exitEnd = exitIndex + 1;
        string? exitText = null;
        if (exitIndex >= 0)
        {
            exitText = exitMatch!.Groups.Count > 1 && exitMatch.Groups[1].Success ? exitMatch.Groups[1].Value : lines[exitIndex].Text;
            if (Options.MultiLineExits)
            {
                var open = Unclosed(lines[exitIndex].Text);
                for (; exitEnd < lines.Count; exitEnd++)
                {
                    var next = lines[exitEnd].Text.Trim();
                    if (next.Length == 0) break;
                    if (open)
                    {
                        exitText += " " + next;
                        open = Unclosed(lines[exitIndex].Text + " " + string.Join(" ", lines.Skip(exitIndex + 1).Take(exitEnd - exitIndex).Select(l => l.Text)));
                        continue;
                    }
                    if (FirstDirectionWord(next) is not { } word) break;
                    exitText += " " + word;
                }
                // The bracket that closes the wrapped list (not a door's own brackets).
                exitText = exitText.Trim().TrimEnd('.').Trim();
                while (exitText.Length > 0 && exitText[^1] is ']' or ')' or '>' or '}' && Balance(exitText) < 0) exitText = exitText[..^1].TrimEnd();
            }
        }
        // Exit in Prompt: a paragraph without an exit line takes the prompt's exits.
        if (exitText is null && Options.ExitsInPrompt && prompt is not null && Options.PromptExits.Match(prompt) is { Success: true } pm)
            exitText = pm.Groups.Count > 1 ? pm.Groups[1].Value : pm.Value;
        if (exitText is null && !Options.ExitsInName) return null;

        var nameIndex = -1;
        string? name = null;
        if (Options.CaptureName)
        {
            if (Options.NameLine is { } nameRegex)
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    if (i == exitIndex) continue;
                    var m = nameRegex.Match(lines[i].Text);
                    if (!m.Success) continue;
                    nameIndex = i;
                    name = m.Groups.Count > 1 && m.Groups[1].Success ? m.Groups[1].Value.Trim() : lines[i].Text.Trim();
                    break;
                }
            }
            else if (Options.NameColor is { } nameColor)
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    if (i == exitIndex || lines[i].Color is not { } c || !SameColor(c, nameColor)) continue;
                    nameIndex = i;
                    name = lines[i].Text.Trim();
                    break;
                }
            }
            else
            {
                var index = Math.Max(0, Options.NameLineIndex);
                // The exit line itself cannot be the name; the name comes before the exits unless exits lead.
                if (index < lines.Count && index != exitIndex) nameIndex = index;
                if (nameIndex >= 0) name = lines[nameIndex].Text.Trim();
            }
            if (nameIndex < 0 || string.IsNullOrWhiteSpace(name)) return null;
            // Exit in Room Name: the bracketed list at the end of the name line is the exits (when there is no exit
            // line), and is taken off the name either way.
            if (Options.ExitsInName && Options.NameExits.Match(name!) is { Success: true, Index: > 0 } nm)
            {
                exitText ??= nm.Groups.Count > 1 ? nm.Groups[1].Value : nm.Value;
                name = name![..nm.Index].Trim();
            }
            if (Options.NameAfterPrompt) name = StripLeadingPrompt(name!);
            if (Options.NameEndsWithPeriod && !name!.EndsWith('.')) return null;
            if (Options.NameProperCase && !char.IsUpper(name![0])) return null;
        }

        if (exitText is null) return null; // no exits anywhere: not a room

        int? vnum = null;
        if (Options.VnumInName is { } vr && name is not null && vr.Match(lines[nameIndex].Text) is { Success: true } vm &&
            int.TryParse(vm.Groups[1].Value, out var v))
        {
            vnum = v;
            name = vr.Replace(name, "").Trim();
        }

        string? desc = null;
        if (Options.CaptureDescription)
        {
            var (from, to) = exitIndex < 0 ? (nameIndex + 1, lines.Count)
                : Options.ExitsBeforeDescription ? (exitEnd, lines.Count) : (nameIndex + 1, exitIndex);
            // Blank lines around the description (a MUD that leaves a blank line before its exit line, with
            // BlankLineEndsParagraph off) are not part of it.
            while (from < to && lines[from].Text.Trim().Length == 0) from++;
            while (to > from && lines[to - 1].Text.Trim().Length == 0) to--;
            if (!Options.CaptureName && !Options.ExitsBeforeDescription) from = RoomStart(lines, from, to);
            if (to > from) desc = string.Join("\r\n", lines.Skip(from).Take(to - from).Select(l => l.Text));
        }
        if (!Options.CaptureName) name = FirstSentence(desc);
        if (nameIndex >= 0) LastNameColor = lines[nameIndex].Color;
        return new RoomObservation
        {
            Name = name, Description = desc, Vnum = vnum, Exits = ExitParser.Parse(exitText), Source = "Text",
        };
    }

    /// <summary>
    /// The name zMUD and cMUD give a room of a MUD without room names: its description up to the first period, on one
    /// line. Null when there is no description.
    /// </summary>
    public static string? FirstSentence(string? description)
    {
        if (description is null) return null;
        var text = string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var end = text.IndexOf('.', StringComparison.Ordinal);
        if (end >= 0) text = text[..end].TrimEnd();
        return text.Length > 0 ? text : null;
    }

    /// <summary>True when <paramref name="text"/> opens more brackets than it closes (a list that goes on).</summary>
    private static bool Unclosed(string text) => Balance(text) > 0;

    /// <summary>Brackets opened minus brackets closed.</summary>
    private static int Balance(string text)
    {
        var depth = 0;
        foreach (var c in text)
        {
            if (c is '[' or '(' or '{' or '<') depth++;
            else if (c is ']' or ')' or '}' or '>') depth--;
        }
        return depth;
    }

    /// <summary>The first word of a line when it is a direction (one exit per line: <c>North - Town Square</c>), else null.</summary>
    private static string? FirstDirectionWord(string line)
    {
        var word = line.TrimStart('-', '*', ' ', '\t').Split([' ', '\t', '-', ':', ',', '.'], 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return word is not null && AzMud.Mapper.Model.MapDirs.TryParse(word, out var dir) && AzMud.Mapper.Model.MapDirs.IsStandard(dir) ? word : null;
    }

    /// <summary>A line without the prompt (<see cref="TextCaptureOptions.Prompt"/>) that starts it; a line that is all prompt as it is.</summary>
    public string WithoutPrompt(string line) =>
        Options.Prompt?.Match(line) is { Success: true, Index: 0, Length: > 0 } m && m.Length < line.Length ? line[m.Length..] : line;

    /// <summary>Removes a prompt printed in front of the room name on the same line.</summary>
    private string StripLeadingPrompt(string name)
    {
        if (Options.Prompt is { } p && p.Match(name) is { Success: true, Index: 0, Length: > 0 } pm && pm.Length < name.Length)
            return name[pm.Length..].Trim();
        var close = name.IndexOfAny(['>', ']']);
        if (close <= 0 || close >= name.Length - 1 || name[0] is not ('<' or '[')) return name;
        var head = name[..(close + 1)];
        return LooksLikePrompt(head) ? name[(close + 1)..].Trim() : name;
    }

    /// <summary>True when <paramref name="line"/> is a MUD prompt per the options (prompt char, pattern or cMUD's heuristic).</summary>
    public bool IsPromptLine(string line)
    {
        if (Options.PromptChar is { } pc && line.Length > 0 && line.TrimStart().StartsWith(pc)) return true;
        if (Options.Prompt is { } p) return p.IsMatch(line);
        return Options.AutoPromptDetect && LooksLikePrompt(line);
    }

    /// <summary>The foreground colour of the first visible character of a line (null for the default colour).</summary>
    public static RgbColor? FirstColor(StyledLine line)
    {
        foreach (var run in line.Runs)
        {
            if (run.Text.Trim().Length == 0) continue;
            var fg = run.Style.Has(TextAttributes.Reverse) ? run.Style.Background : run.Style.Foreground;
            return fg.IsDefault ? null : fg;
        }
        return null;
    }

    private static bool SameColor(RgbColor a, RgbColor b) => a.R == b.R && a.G == b.G && a.B == b.B;

    /// <summary>
    /// cMUD's default prompt heuristic: "a line with several punctuation characters, more numbers than letters, or a
    /// simple text string surrounded by brackets".
    /// </summary>
    public static bool LooksLikePrompt(string line)
    {
        var s = line.Trim();
        if (s.Length == 0) return false;
        int letters = 0, digits = 0, punct = 0;
        foreach (var c in s)
        {
            if (char.IsLetter(c)) letters++;
            else if (char.IsDigit(c)) digits++;
            else if (!char.IsWhiteSpace(c)) punct++;
        }
        if (digits > letters && digits > 0) return true;
        if (s.Length < 40 && (s.EndsWith('>') || (s.StartsWith('<') && s.EndsWith('>'))) && !s.Contains(' ', StringComparison.Ordinal)) return true;
        if (s.Length < 60 && ((s.StartsWith('<') && s.EndsWith('>')) || (s.StartsWith('[') && s.EndsWith(']')))) return true;
        return punct >= 4 && punct > letters / 2;
    }
}

/// <summary>
/// cMUD's "you can't go that way" handling (<c>#TRIGGER {You can't go that direction} {#NODIR}</c>): when a line
/// matches one of the failure patterns while moves are queued, the oldest queued move is cancelled: the MUD answers in order.
/// </summary>
public sealed class MoveFailureDetector
{
    /// <summary>Failure messages of common MUD codebases (Diku/Merc/ROM, Aardwolf, LP, IRE).</summary>
    public static IReadOnlyList<string> DefaultPatterns { get; } =
    [
        .. EarlierDefaults,
        @"^You (?:[\w ]+ and )?bump into (?:a|an|the) (?:\w+ )?(?:hedge|wall|rock|door|gate|tree|bush|fence|ice)\b",
        @"^The (?:\w+ )?walls? resists? your push",
        @"\bimpossible to proceed in that direction",
        @"^There is no way through\b",
        @"\bthe wall hasn.t moved\b",
        @"^You hover your foot over\b",
        @"^(?:The|A|An) .+ blocks you(?:r (?:way|path))?[.!]?$",
        @"\bfearsome in that direction",
    ];

    /// <summary>The defaults of earlier versions: settings that saved them unchanged get the new ones.</summary>
    internal static IReadOnlyList<string> EarlierDefaults =>
    [
        @"^(?:Alas, )?You can(?:not|'t) go that way",
        @"^You can(?:not|'t) go that direction",
        @"^There is no exit (?:in )?that (?:way|direction)",
        @"^You can't move in that direction",
        @"^The \w+(?: \w+)? (?:is|are) closed\.",
    ];

    private readonly List<Regex> _patterns = new();

    public MoveFailureDetector(IEnumerable<string>? patterns = null)
    {
        foreach (var p in patterns ?? DefaultPatterns)
            if (Compile(p) is { } r) _patterns.Add(r);
    }

    /// <summary>The compiled patterns (invalid regular expressions are matched literally).</summary>
    public IReadOnlyList<Regex> Patterns => _patterns;

    /// <summary>True when <paramref name="line"/> is a failure message.</summary>
    public bool IsFailure(string line)
    {
        foreach (var p in _patterns)
            if (p.IsMatch(line)) return true;
        return false;
    }

    /// <summary>Cancels the oldest queued move of <paramref name="tracker"/> when <paramref name="line"/> is a failure message. Returns true if it did.</summary>
    public bool Process(string line, RoomTracker tracker)
    {
        if (tracker.Queue.Count == 0 || !IsFailure(line)) return false;
        tracker.FailMove();
        return true;
    }

    /// <summary>Compiles a pattern case-insensitively; text that is not a valid regular expression is matched literally.</summary>
    public static Regex? Compile(string pattern)
    {
        var p = pattern.Trim();
        if (p.Length == 0) return null;
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        try
        {
            return new Regex(p, options, TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            return new Regex(Regex.Escape(p), options, TimeSpan.FromMilliseconds(100));
        }
    }
}

/// <summary>Wiring helpers.</summary>
public static class RoomTrackerExtensions
{
    /// <summary>
    /// Connects a text capture to a tracker: detected rooms are fed to <see cref="RoomTracker.OnRoomInfo"/> (those
    /// <paramref name="accept"/> lets through, when given; the host can feed the others later).
    /// </summary>
    public static IDisposable Attach(this RoomTracker tracker, IRoomTextCapture capture, Func<RoomObservation, bool>? accept = null)
    {
        void Handler(object? s, RoomObservation o)
        {
            if (accept is null || accept(o)) tracker.OnRoomInfo(o);
        }
        capture.RoomDetected += Handler;
        tracker.AddCapture(capture);
        if (capture is ParagraphRoomCapture pc && pc.Options.IsExpectingRoom is null)
            pc.Options.IsExpectingRoom = () => tracker.Queue.Count > 0 || tracker.PendingLook is not null;
        if (capture is ParagraphRoomCapture c && c.Options.IsKnownSentence is null)
            c.Options.IsKnownSentence = s => tracker.Database.Rooms.Any(r => !r.IsDeleted && r.Name.Equals(s, StringComparison.OrdinalIgnoreCase));
        return new Detach(() =>
        {
            capture.RoomDetected -= Handler;
            tracker.RemoveCapture(capture);
        });
    }

    private sealed class Detach(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

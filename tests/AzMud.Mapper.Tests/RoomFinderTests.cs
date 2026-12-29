using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>Find Location on MUD for a MUD without room names or numbers, whose descriptions change with the weather.</summary>
public sealed class RoomFinderTests
{
    private const string Meadow = "This is a grassy meadow. Birds sing in the trees. ";
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
    private readonly List<RoomMatch> _found = [];

    public RoomFinderTests()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, Meadow + "Nothing of note is in place " + r.Id + ".");
        _map.Tracker.LocationSought += (_, m) => _found.Add(m);
    }

    private void Describe(int id, string text)
    {
        var room = _map.Database.GetRoom(id)!;
        room.Description = text;
        room.Name = ParagraphRoomCapture.FirstSentence(text)!;
    }

    private string[] Exits(int id) => _map.Database.ExitsFrom(id).Select(e => e.Direction.ToString()).ToArray();

    private TrackResult Find(string text, params string[] exits)
    {
        _map.ExpectLook(MapLookMode.Find);
        return _map.Tracker.OnRoomInfo(new RoomObservation
        {
            Name = ParagraphRoomCapture.FirstSentence(text), Description = text,
            Exits = exits.Select(e => new ObservedExit(e)).ToList(), Source = "Text",
        });
    }

    [Fact]
    public void Finds_the_room_with_other_output_before_it_and_changed_scenery()
    {
        Describe(5, Meadow + "A stone bridge crosses the brook to the east.");
        _map.SetCurrentRoom(1);
        var r = Find("Two travellers are here.\r\nCHAT:Somebody: hello\r\nThis is a grassy meadow. The sun is\r\nsetting. A stone bridge crosses the brook\r\nto the east.", Exits(5));
        Assert.Equal(TrackOutcome.Relocated, r.Outcome);
        Assert.Equal(5, _map.CurrentRoomId);
        Assert.Equal(1, Assert.Single(_found).Candidates);
    }

    [Fact]
    public void Ranks_the_rooms_that_fit_a_picture_of_another_place()
    {
        Describe(5, Meadow + "A stone bridge crosses the brook to the east.");
        _map.SetCurrentRoom(1);
        var exits = "There are some obvious exits : " + string.Join(", ", Exits(5));
        var r = _map.FindRooms("In the crystal ball you see:\n   This is a grassy meadow. It rains. A stone bridge crosses the brook to the east.", exits, 3);
        Assert.Equal(5, r[0].RoomId);
        Assert.True(r[0].Likeness > 0.4);
        Assert.True(r[0].Sure);
        Assert.False(_map.FindRooms("This is a grassy meadow. Birds sing in the trees. Bees hum.", exits, 3)[0].Sure);
        Assert.Equal(1, _map.CurrentRoomId); // the marker stays
        Assert.Empty(_map.FindRooms("A cave full of bats.", "Exits: up", 3));
    }

    [Fact]
    public void Ranks_a_room_whose_landmarks_are_worded_in_another_way()
    {
        Describe(5, "The grass is tall. A wood begins to the north. An old dome lies to the southeast.");
        Describe(2, "The grass is tall. A wood begins to the south. An old dome lies to the southeast.");
        var r = _map.FindRooms("The grass is tall. A fence bars the wood northwards. To the southeast, a ruined mill rises.", "Exits: " + string.Join(", ", Exits(5)), 3);
        Assert.Equal(5, r[0].RoomId);
        Assert.True(r[0].Sure);
        // A last sentence without a direction does not hide them.
        r = _map.FindRooms("The grass is tall. A fence bars the wood northwards. To the southeast, a lake fills the view. Fish swim in it.", "Exits: " + string.Join(", ", Exits(5)), 3);
        Assert.Equal(5, r[0].RoomId);
        Assert.True(r[0].Sure);
    }

    [Fact]
    public void Scenery_that_many_rooms_have_is_only_a_guess()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "Sand lies all around. The sun burns.");
        Describe(5, "Sand lies all around. The sun burns. A cactus stands here.");
        var exits = "Exits: " + string.Join(", ", Exits(5));
        Assert.True(_map.FindRooms("Sand lies all around. The sun burns. A cactus stands here.", exits, 3)[0].Sure);
        var guess = _map.FindRooms("Sand lies all around. The sun burns.", exits, 3);
        Assert.NotEmpty(guess);
        Assert.DoesNotContain(guess, g => g.Sure);
    }

    [Fact]
    public void Of_rooms_that_look_the_same_takes_the_nearest_and_says_how_many()
    {
        foreach (var id in new[] { 2, 5 }) Describe(id, "A dark wood.");
        _map.SetCurrentRoom(2);
        Find("A traveller waves.\r\nA dark wood.");
        Assert.Equal(2, _map.CurrentRoomId);
        Assert.Equal(2, Assert.Single(_found).Candidates);
    }

    [Fact]
    public void The_same_exits_and_last_words_come_first()
    {
        const string end = "The last few words of this long description of a room never change.";
        Describe(5, "It is a sunny day. Birds sing loudly. " + end);
        Describe(2, "It is raining hard. Thunder rolls above. The path is a river of mud.");
        _map.SetCurrentRoom(1);
        Find("It is raining hard. Thunder rolls above. " + end, Exits(5));
        Assert.Equal(5, _map.CurrentRoomId);
    }

    [Fact]
    public void Look_reloads_the_room_without_the_lines_before_it_or_a_waiting_move()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions { CaptureName = false });
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        _map.Tracker.NotifyMove("e");
        capture.ProcessLine("A stray dog wanders in.");
        _map.ExpectLook(MapLookMode.Reload);
        capture.ProcessLine("You are standing in a square. It is busy.");
        capture.ProcessLine("Exits: north");
        var room = _map.Database.GetRoom(5)!;
        Assert.Equal(5, _map.CurrentRoomId);
        Assert.Equal("You are standing in a square", room.Name);
        Assert.Equal("You are standing in a square. It is busy.", room.Description);
    }

    /// <summary>A MUD that wraps at 100: the typed command and other output before the room are not part of it.</summary>
    [Theory]
    [InlineData("> look")]
    [InlineData("> look", "[ Somebody has lost their link ]", "A stray dog wanders in.")]
    [InlineData("look", "An enormous BULL comes charging across the meadow towards you!")]
    [InlineData("> look", null, "look")]
    public void Look_leaves_out_the_typed_command_and_what_happens_before_the_room(string typed, string? other = null, string? more = null)
    {
        const string one = "This is a well-kept road that runs east and west through a peaceful meadow. The land is flat, and a";
        const string two = "walled city lies in the distance.";
        var capture = Capture();
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        _map.ExpectLook(MapLookMode.Reload);
        foreach (var l in new[] { typed, other, more, one, two, "Exits: north" }) if (l is not null) capture.ProcessLine(l);
        var room = _map.Database.GetRoom(5)!;
        Assert.Equal("This is a well-kept road that runs east and west through a peaceful meadow", room.Name);
        Assert.Equal(one + "\r\n" + two, room.Description);
    }

    [Theory]
    [InlineData("This is a bench. It is made of wood.")] // not on the map
    [InlineData("A dark wood.")]
    public void Look_reads_a_room_of_one_line_without_the_lines_before_it(string text)
    {
        Describe(2, "A dark wood.");
        var capture = Capture();
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        _map.ExpectLook(MapLookMode.Reload);
        foreach (var l in new[] { "> look", "A stray dog wanders in.", text, "Exits: north" }) capture.ProcessLine(l);
        Assert.Equal(text, _map.Database.GetRoom(5)!.Description);
    }

    [Fact]
    public void Look_leaves_out_a_long_chat_line_before_a_room_the_map_knows()
    {
        Describe(5, "This is a grassy meadow. The old text.");
        var capture = Capture();
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        _map.ExpectLook(MapLookMode.Reload);
        foreach (var l in new[] { "CHAT:Somebody: this is a rather long story about the time that all of us went to the abyss together and", "never came back.", "> look",
            "This is a grassy meadow. A patch of bare ground lies here with a few loose rocks scattered around and", "a road to the north.", "Exits: north" }) capture.ProcessLine(l);
        Assert.StartsWith("This is a grassy meadow. A patch", _map.Database.GetRoom(5)!.Description);
    }

    [Fact]
    public void Look_does_not_take_the_rest_of_a_room_that_was_still_coming_in()
    {
        var capture = Capture();
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        capture.ProcessLine("This is a grassy meadow with a thousand buttercups, and tufts of tall grass that rustle in the salty");
        _map.ExpectLook(MapLookMode.Reload);
        foreach (var l in new[] { "sea air. A forest lies to the north.", "Exits: east", "> look", "This is a dirt track.", "Exits: north" }) capture.ProcessLine(l);
        Assert.Equal("This is a dirt track.", _map.Database.GetRoom(5)!.Description);
    }

    [Fact]
    public void Look_removes_unexplored_exits_the_MUD_does_not_list_and_keeps_links()
    {
        _map.Editor.AddStub(5, MapDir.NorthEast);
        _map.Editor.AddStub(5, MapDir.Other, "climb");
        var links = _map.Database.ExitsFrom(5).Where(e => !e.IsStub).Select(e => e.Id).ToArray();
        Assert.NotEmpty(links);
        var capture = Capture();
        using var link = _map.Tracker.Attach(capture);
        _map.SetCurrentRoom(5);
        _map.ExpectLook(MapLookMode.Reload);
        foreach (var l in new[] { "> look", "This is a dirt track.", "Exits: north, southwest" }) capture.ProcessLine(l);
        Assert.Equal([MapDir.SouthWest], _map.Database.ExitsFrom(5).Where(e => e.IsStub).Select(e => e.Direction));
        Assert.Equal(links, _map.Database.ExitsFrom(5).Where(e => !e.IsStub).Select(e => e.Id));
        _map.Editor.Undo();
        Assert.Contains(_map.Database.ExitsFrom(5), e => e.IsStub && e.Direction == MapDir.NorthEast);
    }

    /// <summary>A capture without room names that has seen enough wrapped text to know the width.</summary>
    private static ParagraphRoomCapture Capture()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions { CaptureName = false, Prompt = new System.Text.RegularExpressions.Regex(@"^>\s+") });
        foreach (var n in new[] { 99, 97, 100, 98 }) capture.ProcessLine(new string('x', n));
        capture.ProcessLine("");
        return capture;
    }

    [Fact]
    public void A_place_that_is_not_on_the_map_leaves_the_marker_where_it_is()
    {
        _map.SetCurrentRoom(1);
        Assert.Equal(TrackOutcome.Lost, Find("You float in the void. There is nothing here.", "north").Outcome);
        Assert.Equal(1, _map.CurrentRoomId);
        Assert.Null(Assert.Single(_found).Room);
    }

    /// <summary>Open land: every room has the same exits, and scenery that says nothing about where we are.</summary>
    [Fact]
    public void The_rooms_walked_through_tell_rooms_with_the_same_exits_apart()
    {
        var db = _map.Database;
        var from = db.Rooms.First(r => !r.IsDeleted && db.ExitsFrom(r.Id).Count(e => !e.IsStub && MapDirs.IsStandard(e.Direction)) > 1);
        var way = db.ExitsFrom(from.Id).First(e => !e.IsStub && MapDirs.IsStandard(e.Direction));
        foreach (var r in db.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "Sand lies all around. The sun burns.");
        Describe(from.Id, "A lone palm tree stands here.");
        var here = Exits(way.ToId);
        _map.SetCurrentRoom(-1);
        Show("A lone palm tree stands here.", Exits(from.Id));
        var blocked = Enum.GetValues<MapDir>().First(d => MapDirs.IsStandard(d) && !Exits(from.Id).Contains(d.ToString()));
        _map.Tracker.NotifyMove(blocked.ToString().ToLowerInvariant()); // no such exit: it shows no room
        _map.Tracker.NotifyMove(way.Direction.ToString().ToLowerInvariant());
        Show("Sand lies all around. The wind howls.", here);
        Find("Sand lies all around. The wind howls.", here);
        Assert.Equal(way.ToId, _map.CurrentRoomId);
        Assert.Equal(1, Assert.Single(_found).Candidates);
    }

    /// <summary>A room the MUD shows without being asked by <c>#FIND</c>.</summary>
    private void Show(string text, string[] exits) => _map.Tracker.OnRoomInfo(new RoomObservation
    {
        Name = ParagraphRoomCapture.FirstSentence(text), Description = text,
        Exits = exits.Select(e => new ObservedExit(e)).ToList(), Source = "Text",
    });

    [Fact]
    public void The_directions_the_text_names_count_when_the_scenery_is_dealt_out_anew()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "Sand lies all around. A road leads to the east.");
        Describe(5, "Cacti grow here. A chasm opens to the north and northwest.");
        _map.SetCurrentRoom(1);
        Find("Cacti grow here. The heat is unbearable. Sheer drops bar the way to the north and northwest.", Exits(5));
        Assert.Equal(5, _map.CurrentRoomId);
    }

    [Fact]
    public void Only_the_landmarks_at_the_end_are_compared_not_the_direction_of_the_wind()
    {
        var db = _map.Database;
        var twins = new[] { 40, 50 }.Select(x => _map.Editor.AddRoom(db.GetRoom(1)!.ZoneId, x * 100, 0, 0)).ToArray();
        foreach (var t in twins) _map.Editor.AddExit(t.Id, 1, MapDir.West);
        foreach (var r in db.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "A cellar.");
        Describe(twins[0].Id, "Fields all around. The grass is wet. Dense trees stand to the south. A steep slope rises to the southwest.");
        Describe(twins[1].Id, "A cold wind blows from the east. The grass is wet. A steep slope rises to the southwest.");
        var found = _map.FindRooms("Fields lie here, rocky to the south. The grass is wet. The ground climbs to the southwest.", "Exits: " + string.Join(", ", Exits(twins[1].Id)), 4);
        Assert.Equal((twins[1].Id, true), (found[0].RoomId, found[0].Sure));
    }

    [Fact]
    public void A_room_that_has_the_text_now_comes_before_one_that_had_it_once()
    {
        var db = _map.Database;
        var twins = new[] { 40, 50 }.Select(x => _map.Editor.AddRoom(db.GetRoom(1)!.ZoneId, x * 100, 0, 0)).ToArray();
        foreach (var t in twins) _map.Editor.AddExit(t.Id, 1, MapDir.West);
        Describe(twins[0].Id, "Dunes lie here. It is hot.");
        Describe(twins[1].Id, "Cacti grow here. The wind sings.");
        _map.Tracker.Texts.Add(twins[0].Id, "Cacti grow here. The wind sings.");
        Assert.Equal([twins[1].Id, twins[0].Id], _map.FindRooms("Cacti grow here. The wind sings.", "Exits: west", 4).Take(2).Select(f => f.RoomId));
    }

    [Fact]
    public void Moves_still_waiting_for_their_room_do_not_take_the_answer()
    {
        Describe(5, "A stone bridge crosses the brook.");
        _map.SetCurrentRoom(1);
        Assert.True(_map.Tracker.NotifyMove("e"));
        Find("A stone bridge crosses the brook.", Exits(5));
        Assert.Empty(_map.Tracker.Queue);
        Assert.Equal(5, _map.CurrentRoomId);
    }
}

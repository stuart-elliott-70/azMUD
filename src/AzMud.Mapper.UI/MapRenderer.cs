using System.Globalization;
using AzMud.Mapper.Model;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace AzMud.Mapper.UI;

/// <summary>What to draw: a level of a zone at a given scale and centre, plus highlights.</summary>
public sealed class MapRenderState
{
    public required ZoneGeometry Geometry { get; init; }
    public int Level { get; init; }

    /// <summary>Pixels per map unit.</summary>
    public double Scale { get; init; } = 0.1;

    /// <summary>Map coordinates shown at the centre of the viewport.</summary>
    public Point Center { get; init; }

    public int CurrentRoomId { get; init; } = -1;
    public IReadOnlyCollection<int> SelectedRoomIds { get; init; } = [];
    public int HoverRoomId { get; init; } = -1;

    /// <summary>Rooms of a speedwalk path to highlight (cMUD ShowPath).</summary>
    public IReadOnlyCollection<int> PathRoomIds { get; init; } = [];

    public required MapRenderSettings Settings { get; init; }

    /// <summary>Edit mode: the grid is always drawn (rooms snap to it).</summary>
    public bool EditMode { get; init; }

    public IReadOnlyCollection<int> SelectedExitIds { get; init; } = [];
    public IReadOnlyCollection<int> SelectedLabelIds { get; init; } = [];

    /// <summary>A drag in progress (moved rooms, a link being drawn, a selection box).</summary>
    public MapInteraction? Interaction { get; init; }

    /// <summary>The link under the mouse in edit mode (its bend handles are drawn), or -1.</summary>
    public int HoverExitId { get; init; } = -1;

    /// <summary>The selected bend (drawn exit id, index), drawn filled.</summary>
    public (int ExitId, int Index)? SelectedBend { get; init; }

    /// <summary>Location markers (<c>#LOCATION</c>); those on rooms of the drawn level are drawn.</summary>
    public IReadOnlyList<MapLocationMarker> Locations { get; init; } = [];
}

/// <summary>
/// Draws a <see cref="ZoneGeometry"/> level onto an Avalonia <see cref="DrawingContext"/>. Only items intersecting the
/// viewport are drawn. Used by <see cref="MapView"/> and <see cref="MapImageExporter"/>.
/// </summary>
public sealed class MapRenderer
{
    private readonly Dictionary<(string, string, double, int, uint), CachedText> _textCache = new();
    private readonly Dictionary<uint, IBrush> _brushes = new();

    /// <summary>Converts map coordinates to viewport pixels.</summary>
    public static Point ToScreen(Point map, MapRenderState s, Size viewport) =>
        new((map.X - s.Center.X) * s.Scale + viewport.Width / 2, (map.Y - s.Center.Y) * s.Scale + viewport.Height / 2);

    /// <summary>Converts viewport pixels to map coordinates.</summary>
    public static Point ToMap(Point screen, MapRenderState s, Size viewport) =>
        new((screen.X - viewport.Width / 2) / s.Scale + s.Center.X, (screen.Y - viewport.Height / 2) / s.Scale + s.Center.Y);

    /// <summary>Renders the state into a viewport of the given size.</summary>
    public void Render(DrawingContext ctx, MapRenderState s, Size viewport)
    {
        NextTriangleFrame();
        var zone = s.Geometry.Zone;
        var settings = s.Settings.ForZone(zone);
        var bg = zone is not null && !zone.Color.IsNone ? MapRenderSettings.ToColor(zone.Color) : settings.Background;
        ctx.FillRectangle(Brush(bg), new Rect(viewport));
        if (ZoneBackground.Parse(zone?.BackgroundPreview ?? zone?.Background) is { IsEmpty: false } picture)
        {
            var area = s.Geometry.Bounds.Inflate(MapZone.DefaultRoomSize);
            ZoneBackgroundPainter.Draw(ctx, picture, s.Geometry.MapFolder, ToScreen(area, s, viewport),
                ToScreen(new Point(), s, viewport), viewport);
        }

        var visible = new Rect(ToMap(new Point(0, 0), s, viewport), ToMap(new Point(viewport.Width, viewport.Height), s, viewport));
        var margin = 200 / Math.Max(s.Scale, 0.0001) * 0.1;
        var cull = visible.Inflate(Math.Max(margin, 240));

        if (settings.ShowGrid) DrawGrid(ctx, s, viewport, visible, zone, settings);

        // Shadows of adjacent levels (cMUD FillBelow / FillAbove).
        if (settings.FillBelow && s.Geometry.GetLevel(s.Level - 1) is { } below) DrawShadow(ctx, s, viewport, below, cull, visible, settings.BelowColor);
        if (settings.FillAbove && s.Geometry.GetLevel(s.Level + 1) is { } above) DrawShadow(ctx, s, viewport, above, cull, visible, settings.AboveColor);

        var level = s.Geometry.GetLevel(s.Level);
        if (level is null) return;

        // Large parts of big levels on screen (zone overview): rooms and links are drawn from cached geometry, one
        // path per colour, under the view transform, instead of one draw call per item.
        // zMUD 7 look (RaisedRoomEdges): links are crisp 1-pixel lines, centred on a pixel so they are not blurred over two.
        // Its lines and raised edges sit on whole pixels, which a path in map units can't give: it is always drawn item by
        // item, or the look would change as more or less of a big level comes into view.
        var crisp = settings.RaisedRoomEdges;
        var cache = !crisp && UseBatch(level, visible, s.Scale) ? CacheFor(level) : null;
        var scaledLinePx = Math.Clamp(s.Scale * 10, 1, 2.5);
        var linePx = crisp ? 1 : scaledLinePx;
        Point Px(Point p) => crisp ? new Point(Math.Floor(p.X) + 0.5, Math.Floor(p.Y) + 0.5) : p;
        var defaultLinePen = new Pen(Brush(settings.LineColor), linePx);
        var pathSet = s.PathRoomIds.Count > 0 ? s.PathRoomIds as ISet<int> ?? s.PathRoomIds.ToHashSet() : null;

        // Links first, rooms on top. Link labels that would overlap an earlier one are skipped (zone edges of
        // continuous maps otherwise print the neighbour zone's name on every room). Arrowheads and door markers are
        // collected into one path per colour and drawn after the lines.
        var labelGrid = new LabelGrid();
        var linkLabels = new List<(CachedText Text, Point At)>();
        var linkLabelPx = FontSizePx(crisp ? settings.FontSize : settings.FontSize * 0.85, s);
        HashSet<string> namedZones = [];
        List<Rect> taken = []; // zMUD 7 look: what the map's own labels keep clear of, besides rooms
        var arrows = new Dictionary<IBrush, (StreamGeometry G, StreamGeometryContext C)>();
        var doors = new Dictionary<(uint Fill, uint Border), (StreamGeometry G, StreamGeometryContext C)>();
        var pens = new Dictionary<(LinkLook, double), (IPen? Outer, IPen? Inner)>();
        (IPen? Outer, IPen? Inner) PensOf(LinkLook look, double px)
        {
            if (look.InnerWidth > 0 && crisp) px *= scaledLinePx; // double lines keep their scaled width
            if (!pens.TryGetValue((look, px), out var p)) pens[(look, px)] = p = LinkPens(look, px, settings, bg);
            return p;
        }
        if (cache is not null)
        {
            using (ctx.PushTransform(MapToScreen(s, viewport)))
                foreach (var (look, geometry) in cache.Links)
                {
                    var (outer, inner) = PensOf(look, linePx / s.Scale);
                    if (outer is not null) ctx.DrawGeometry(null, outer, geometry);
                    if (inner is not null) ctx.DrawGeometry(null, inner, geometry);
                }
        }
        // zMUD 7 look: no smoothing on links, so diagonals stay one pixel wide as in zMUD.
        DrawingContext.PushedState? aliased = crisp ? ctx.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased }) : null;
        foreach (var link in level.Links)
        {
            if (!link.Bounds.Intersects(cull)) continue;
            var (pen, innerPen) = PensOf(LinkLook.Of(link), linePx);
            var highlighted = false;
            if (pathSet is not null && pathSet.Contains(link.Exit.FromId) && pathSet.Contains(link.Exit.ToId))
            {
                pen = new Pen(Brush(settings.PathColor), linePx * 2);
                innerPen = null;
                highlighted = true;
            }
            var pts = link.Points;
            // cMUD: the links of the selected room are drawn in the selection colour too.
            if (s.SelectedExitIds.Count > 0 && (s.SelectedExitIds.Contains(link.Exit.Id) || link.Exit.ReverseId >= 0 && s.SelectedExitIds.Contains(link.Exit.ReverseId)) ||
                s.SelectedRoomIds.Count > 0 && (s.SelectedRoomIds.Contains(link.Exit.FromId) || !link.IsStub && s.SelectedRoomIds.Contains(link.Exit.ToId)))
            {
                pen = new Pen(Brush(settings.SelectColor), linePx); // the link's own thickness, in red
                innerPen = null;
                highlighted = true;
            }
            if (cache is null || highlighted)
                foreach (var linePen in new[] { pen, innerPen })
                {
                    if (linePen is null) continue;
                    for (var i = 0; i + 1 < pts.Length; i++)
                        if (innerPen is null && crisp && linePen.DashStyle is null && linePen.Brush is { } pixelBrush)
                            DrawPixelLine(ctx, pixelBrush, ToScreen(pts[i], s, viewport), ToScreen(pts[i + 1], s, viewport));
                        else if (innerPen is null)
                            ctx.DrawLine(linePen, Px(ToScreen(pts[i], s, viewport)), Px(ToScreen(pts[i + 1], s, viewport)));
                        else ctx.DrawLine(linePen, ToScreen(pts[i], s, viewport), ToScreen(pts[i + 1], s, viewport));
                }
            if (link.OneWay && pts.Length >= 2 && pen?.Brush is { } arrowBrush)
                AddArrow(Batch(arrows, arrowBrush), ToScreen(pts[^2], s, viewport), ToScreen(pts[^1], s, viewport), s.Scale);
            foreach (var (at, fill, _, border) in link.Doors)
                AddDoor(Batch(doors, (fill.ToUInt32(), (border ?? settings.LineColor).ToUInt32())), ToScreen(at, s, viewport), s.Scale);
            // zMUD 7 marks a link to another zone with a solid square at its end, and labels it "to <zone>".
            Rect? zoneSquare = null;
            if (crisp && link is { IsStub: true, TargetZoneId: not null })
            {
                var box = ZoneSquare(link, level, s, viewport);
                if (pen?.Brush is { } squareBrush) ctx.FillRectangle(squareBrush, box);
                taken.Add(box);
                zoneSquare = box;
            }
            if (link.Label is { Length: > 0 } label && (link.TargetZoneId is null || settings.ShowZoneLinkLabels) && linkLabelPx >= MinTextPixels)
            {
                var end = ToScreen(pts[^1], s, viewport);
                if (end.X < -200 || end.Y < -50 || end.X > viewport.Width + 200 || end.Y > viewport.Height + 50) continue;
                var text = Text(zoneSquare is not null && link.Exit.Label.Length == 0 ? "to " + label : label, settings.FontFamily, linkLabelPx, MapFontStyle(settings), MapFontWeight(settings), settings.TextColor);
                var dir = (link.IsStub ? link.Outward : link.Exit.Direction).Delta();
                if (zoneSquare is { } square)
                {
                    // zMUD 7: beyond the square, level with the text above or below the square's row.
                    var at = new Point(dir.Dx < 0 ? square.Left - text.Width - 3 : dir.Dx > 0 ? square.Right + 3 : square.Center.X - text.Width / 2,
                                       dir.Dy < 0 ? square.Top - text.Height : dir.Dy > 0 ? square.Bottom : square.Center.Y - text.Height / 2);
                    var box = new Rect(at, new Size(text.Width, text.Height));
                    if (!labelGrid.TryAdd(box))
                    {
                        // Between the names of its neighbours (north between northwest and northeast): one row further
                        // out, unless this zone's name is on the map already.
                        if (dir.Dx != 0 || dir.Dy == 0 || namedZones.Contains(label)) continue;
                        at = new Point(at.X, at.Y + Math.Sign(dir.Dy) * text.Height);
                        box = new Rect(at, box.Size);
                        if (!labelGrid.TryAdd(box)) continue;
                    }
                    namedZones.Add(label);
                    linkLabels.Add((text, at));
                    taken.Add(box);
                    continue;
                }
                var pos = new Point(end.X + (dir.Dx < 0 ? -text.Width - 2 : dir.Dx > 0 ? 2 : -text.Width / 2),
                                    end.Y + (dir.Dy < 0 ? -text.Height : dir.Dy > 0 ? 0 : -text.Height / 2));
                if (labelGrid.TryAdd(new Rect(pos, new Size(text.Width, text.Height)))) linkLabels.Add((text, pos));
            }
        }
        aliased?.Dispose();
        foreach (var (brush, (g, gc)) in arrows)
        {
            gc.Dispose();
            ctx.DrawGeometry(brush, null, g);
        }
        foreach (var ((fill, border), (g, gc)) in doors)
        {
            gc.Dispose();
            ctx.DrawGeometry(Brush(Color.FromUInt32(fill)), new Pen(Brush(Color.FromUInt32(border)), linePx), g);
        }
        if (!crisp) foreach (var (text, at) in linkLabels) text.Draw(ctx, at);

        var borderPen = new Pen(Brush(settings.RoomBorderColor), Math.Clamp(s.Scale * 8, 0.75, 2));
        // The selection is the room's outline in cMUD's red, as thick as any room's; the room you are in is a dot, not a box.
        var selectPen = new Pen(Brush(settings.SelectColor), borderPen.Thickness);
        var hoverPen = new Pen(Brush(Color.FromArgb(160, settings.SelectColor.R, settings.SelectColor.G, settings.SelectColor.B)), 1);
        var roomLabelPx = FontSizePx(settings.FontSize, s);
        RoomVisual? current = null;
        var markersByRoom = s.Locations.Count > 0 ? MarkersByRoom(s.Locations) : null;
        List<(RoomVisual Room, List<MapLocationMarker> Markers)>? markedRooms = null;
        if (cache is not null)
        {
            using (ctx.PushTransform(MapToScreen(s, viewport)))
            {
                var pen = settings.RaisedRoomEdges ? new Pen(Brush(settings.RoomEdgeDark), 1 / s.Scale)
                    : new Pen(Brush(settings.RoomBorderColor), borderPen.Thickness / s.Scale);
                foreach (var (fill, geometry) in cache.Rooms) ctx.DrawGeometry(Brush(Color.FromUInt32(fill)), pen, geometry);
            }
        }
        foreach (var room in level.Rooms)
        {
            if (!room.Bounds.Intersects(cull)) continue;
            var r = ToScreen(room.Bounds, s, viewport);
            if (cache is null)
            {
                if (settings.RaisedRoomEdges) DrawRaisedRoom(ctx, Brush(room.Fill), r, settings);
                else ctx.DrawRectangle(Brush(room.Fill), borderPen, r);
            }
            if (pathSet is not null && pathSet.Contains(room.Room.Id))
                ctx.DrawRectangle(null, new Pen(Brush(settings.PathColor), 2), r.Inflate(1));
            DrawMarkers(ctx, room, r, s, settings);
            foreach (var (side, exit) in room.Loops)
                ctx.DrawEllipse(null, IsSelectedLink(s, exit) ? new Pen(Brush(settings.SelectColor), linePx) : defaultLinePen, LoopCentre(r, side), LoopRadius(r), LoopRadius(r));
            if (room.Label is { Length: > 0 } && roomLabelPx >= MinTextPixels) DrawRoomLabel(ctx, room, r, s, settings);
            if (settings.ShowRoomNumbers && r.Width > 18)
            {
                var num = Text(room.Room.Vnum.ToString(CultureInfo.InvariantCulture), settings.FontFamily, Math.Max(6, r.Height * 0.35), MapFontStyle(settings), MapFontWeight(settings), settings.TextColor);
                num.Draw(ctx, new Point(r.Center.X - num.Width / 2, r.Center.Y - num.Height / 2));
            }
            if (s.SelectedRoomIds.Contains(room.Room.Id)) ctx.DrawRectangle(null, selectPen, r);
            else if (room.Room.Id == s.HoverRoomId) ctx.DrawRectangle(null, hoverPen, r.Inflate(1.5));
            if (room.Room.Id == s.CurrentRoomId) current = room;
            if (markersByRoom is not null && markersByRoom.TryGetValue(room.Room.Id, out var marks)) (markedRooms ??= []).Add((room, marks));
        }

        if (crisp) foreach (var (text, at) in linkLabels) text.Draw(ctx, at); // zMUD 7: over the rooms

        foreach (var label in level.Labels)
        {
            var p = ToScreen(label.Position, s, viewport);
            if (p.X > viewport.Width + 50 || p.Y > viewport.Height + 50) continue;
            var st = label.Style;
            var color = LabelColor(st, settings);
            var family = st is not null && st.FontName.Length > 0 ? st.FontName + ", " + settings.FontFamily : settings.FontFamily;
            var text = Text(label.Label.Text, family, FontSizePx(st?.FontSize > 0 ? st.FontSize : settings.FontSize, s),
                st?.IsItalic == true ? FontStyle.Italic : FontStyle.Normal, st?.IsBold == true ? FontWeight.Bold : FontWeight.Normal, color);
            if (crisp)
            {
                p = ClassicLabelAt(p, new Size(text.Width, text.Height), s);
                if (!s.SelectedLabelIds.Contains(label.Label.Id)) p = KeepClear(p, new Size(text.Width, text.Height), level, taken, s, viewport);
                taken.Add(new Rect(p, new Size(text.Width, text.Height)));
            }
            if (p.X + text.Width < -50 || p.Y + text.Height < -50) continue;
            if (st is not null && !st.Color2.IsNone)
                ctx.FillRectangle(Brush(MapRenderSettings.ToColor(st.Color2)), new Rect(p, new Size(text.Width, text.Height)));
            text.Draw(ctx, p);
            if (s.SelectedLabelIds.Contains(label.Label.Id))
                ctx.DrawRectangle(null, selectPen, new Rect(p, new Size(text.Width, text.Height)).Inflate(2));
        }

        if (s.EditMode) DrawLinkHandles(ctx, s, viewport, level, cull, settings, bg);
        if (s.Interaction is { } interaction) DrawInteraction(ctx, s, viewport, level, interaction, settings);

        // Location markers (#LOCATION), then the tracked location last so it is never hidden.
        if (markedRooms is not null)
            foreach (var (room, marks) in markedRooms)
                DrawLocationMarkers(ctx, ToScreen(room.Bounds, s, viewport), marks, room.Room.Id == s.CurrentRoomId);
        if (current is not null)
        {
            var r = ToScreen(current.Bounds, s, viewport);
            var dot = Math.Max(3, Math.Min(r.Width, r.Height) * 0.28);
            ctx.DrawEllipse(Brush(settings.CurrentRoomColor), null, r.Center, dot, dot);
        }
    }

    private static Dictionary<int, List<MapLocationMarker>> MarkersByRoom(IReadOnlyList<MapLocationMarker> locations)
    {
        var map = new Dictionary<int, List<MapLocationMarker>>();
        foreach (var l in locations)
        {
            if (l.RoomId < 0) continue;
            if (!map.TryGetValue(l.RoomId, out var list)) map[l.RoomId] = list = [];
            list.Add(l);
        }
        return map;
    }

    /// <summary>
    /// Draws the location markers of one room: a single marker as a ring and a dot in its colour, centred; several
    /// markers (or any marker on the current room, whose own marker is drawn over the centre) as small rings with dots in
    /// the room's corners, then in a row to the right of the room.
    /// </summary>
    private void DrawLocationMarkers(DrawingContext ctx, Rect r, List<MapLocationMarker> markers, bool isCurrent)
    {
        var size = Math.Min(r.Width, r.Height);
        var ring = Math.Clamp(size * 0.08, 1.5, 3);
        if (markers.Count == 1 && !isCurrent)
        {
            var c = markers[0].Color;
            var radius = Math.Max(3.5, size * 0.42);
            ctx.DrawEllipse(null, new Pen(Brush(c), ring), r.Center, radius, radius);
            var dot = Math.Max(2, size * 0.2);
            ctx.DrawEllipse(Brush(c), null, r.Center, dot, dot);
            return;
        }
        var small = Math.Max(2.5, size * 0.2);
        var inset = small + ring / 2 + 0.5;
        Point[] corners =
        [
            new(r.Right - inset, r.Top + inset), new(r.Left + inset, r.Top + inset),
            new(r.Right - inset, r.Bottom - inset), new(r.Left + inset, r.Bottom - inset),
        ];
        var halo = new Pen(Brush(Colors.White), ring + 1);
        for (var i = 0; i < markers.Count; i++)
        {
            var c = markers[i].Color;
            var at = i < corners.Length ? corners[i] : new Point(r.Right + small * (2 * (i - corners.Length) + 1) + ring + 2, r.Top + inset);
            ctx.DrawEllipse(Brush(Colors.White), halo, at, small, small);
            ctx.DrawEllipse(null, new Pen(Brush(c), ring), at, small, small);
            var dot = Math.Max(1.25, small * 0.45);
            ctx.DrawEllipse(Brush(c), null, at, dot, dot);
        }
    }

    /// <summary>
    /// Edit-mode handles: the bends (circles) and ends (squares) of selected links, and the bends of the hovered link.
    /// The selected bend is filled.
    /// </summary>
    private void DrawLinkHandles(DrawingContext ctx, MapRenderState s, Size viewport, LevelGeometry level, Rect cull, MapRenderSettings settings, Color bg)
    {
        if (s.SelectedExitIds.Count == 0 && s.HoverExitId < 0) return;
        var select = Brush(settings.SelectColor);
        var background = Brush(bg);
        var pen = new Pen(select, 1.5);
        foreach (var link in level.Links)
        {
            if (link.IsStub || !link.Bounds.Intersects(cull)) continue;
            var selected = s.SelectedExitIds.Contains(link.Exit.Id) || link.Exit.ReverseId >= 0 && s.SelectedExitIds.Contains(link.Exit.ReverseId);
            if (!selected && link.Exit.Id != s.HoverExitId) continue;
            var pts = link.Points;
            for (var i = 1; i < pts.Length - 1; i++)
            {
                var filled = selected && s.SelectedBend is { } b && b.ExitId == link.Exit.Id && b.Index == i - 1;
                ctx.DrawEllipse(filled ? select : background, pen, ToScreen(pts[i], s, viewport), BendHandleRadius, BendHandleRadius);
            }
            if (!selected) continue;
            foreach (var end in new[] { pts[0], pts[^1] })
            {
                var c = ToScreen(end, s, viewport);
                ctx.DrawRectangle(select, null, new Rect(c.X - EndHandleSize / 2, c.Y - EndHandleSize / 2, EndHandleSize, EndHandleSize));
            }
        }
    }

    /// <summary>Radius of a bend handle, and size of a link-end handle, in pixels.</summary>
    public const double BendHandleRadius = 3.5, EndHandleSize = 5;

    /// <summary>Drag previews: moved rooms and labels as outlines at their new place, a link being drawn, a selection box.</summary>
    private void DrawInteraction(DrawingContext ctx, MapRenderState s, Size viewport, LevelGeometry level, MapInteraction i, MapRenderSettings settings)
    {
        var select = settings.SelectColor;
        var ghostPen = new Pen(Brush(select), 1.5) { DashStyle = new DashStyle([3, 2], 0) };
        var ghostFill = Brush(Color.FromArgb(70, select.R, select.G, select.B));
        if (i.DraggedRoomIds.Count > 0)
        {
            var ids = i.DraggedRoomIds as ISet<int> ?? i.DraggedRoomIds.ToHashSet();
            foreach (var room in level.Rooms)
            {
                if (!ids.Contains(room.Room.Id)) continue;
                var moved = new Rect(room.Bounds.X + i.DragOffset.X, room.Bounds.Y + i.DragOffset.Y, room.Bounds.Width, room.Bounds.Height);
                ctx.DrawRectangle(ghostFill, ghostPen, ToScreen(moved, s, viewport));
            }
        }
        if (i.DraggedLabelIds.Count > 0)
        {
            foreach (var label in level.Labels)
            {
                if (!i.DraggedLabelIds.Contains(label.Label.Id)) continue;
                var p = ToScreen(new Point(label.Position.X + i.DragOffset.X, label.Position.Y + i.DragOffset.Y), s, viewport);
                var text = Text(label.Label.Text, settings.FontFamily, FontSizePx(label.Style?.FontSize > 0 ? label.Style.FontSize : settings.FontSize, s),
                    FontStyle.Normal, FontWeight.Normal, select);
                if (settings.RaisedRoomEdges) p = ClassicLabelAt(p, new Size(text.Width, text.Height), s);
                text.Draw(ctx, p);
            }
        }
        if (i.LinkPreview is { } link)
        {
            var pen = new Pen(Brush(select), 2) { DashStyle = new DashStyle([4, 3], 0) };
            ctx.DrawLine(pen, ToScreen(link.From, s, viewport), ToScreen(link.To, s, viewport));
        }
        if (i.LinkPath is { Count: >= 2 } path)
        {
            var pen = new Pen(Brush(select), 2) { DashStyle = new DashStyle([4, 3], 0) };
            for (var k = 0; k + 1 < path.Count; k++) ctx.DrawLine(pen, ToScreen(path[k], s, viewport), ToScreen(path[k + 1], s, viewport));
            for (var k = 1; k < path.Count - 1; k++) ctx.DrawEllipse(null, pen, ToScreen(path[k], s, viewport), BendHandleRadius, BendHandleRadius);
        }
        if (i.SelectionBox is { } box)
        {
            var r = new Rect(ToScreen(box.TopLeft, s, viewport), ToScreen(box.BottomRight, s, viewport)).Normalize();
            ctx.DrawRectangle(Brush(Color.FromArgb(40, select.R, select.G, select.B)), new Pen(Brush(select), 1), r);
        }
    }

    /// <summary>
    /// A room as zMUD 7 draws it: the fill, snapped to whole pixels, with a 1-pixel white edge at the top and left and
    /// a grey one at the bottom and right.
    /// </summary>
    private void DrawRaisedRoom(DrawingContext ctx, IBrush fill, Rect r, MapRenderSettings settings)
    {
        double x0 = Math.Round(r.Left), y0 = Math.Round(r.Top), x1 = Math.Round(r.Right), y1 = Math.Round(r.Bottom);
        if (x1 - x0 < 2 || y1 - y0 < 2)
        {
            ctx.FillRectangle(fill, r);
            return;
        }
        double w = x1 - x0, h = y1 - y0;
        ctx.FillRectangle(fill, new Rect(x0, y0, w, h));
        var light = Brush(settings.RoomEdgeLight);
        var dark = Brush(settings.RoomEdgeDark);
        ctx.FillRectangle(light, new Rect(x0, y0, w - 1, 1));
        ctx.FillRectangle(light, new Rect(x0, y0, 1, h - 1));
        ctx.FillRectangle(dark, new Rect(x0, y1 - 1, w, 1));
        ctx.FillRectangle(dark, new Rect(x1 - 1, y0, 1, h));
    }

    /// <summary>
    /// A solid line exactly one pixel wide, as zMUD draws it (Bresenham's line, one pixel per step). An aliased 1-pixel
    /// stroke is not enough: a diagonal stroke is about 1.4 pixels across, so at some zooms it covers two pixels per row.
    /// Runs of pixels in a row or column are filled as one rectangle.
    /// </summary>
    internal static void DrawPixelLine(DrawingContext ctx, IBrush brush, Point from, Point to)
    {
        int x0 = (int)Math.Floor(from.X), y0 = (int)Math.Floor(from.Y), x1 = (int)Math.Floor(to.X), y1 = (int)Math.Floor(to.Y);
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        if (dx > 20000 || -dy > 20000) return; // far off screen
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            void Rect(int x, int y, int w, int h)
            {
                g.BeginFigure(new Point(x, y), true);
                g.LineTo(new Point(x + w, y));
                g.LineTo(new Point(x + w, y + h));
                g.LineTo(new Point(x, y + h));
                g.EndFigure(true);
            }
            var horizontal = dx >= -dy;
            int runX = x0, runY = y0, runLength = 0, err = dx + dy, x = x0, y = y0;
            while (true)
            {
                // Extend the run while the line keeps to its row (mostly horizontal) or column (mostly vertical).
                if (runLength == 0) { runX = x; runY = y; runLength = 1; }
                else if (horizontal ? y == runY : x == runX) runLength++;
                else
                {
                    if (horizontal) Rect(Math.Min(runX, runX + sx * (runLength - 1)), runY, runLength, 1);
                    else Rect(runX, Math.Min(runY, runY + sy * (runLength - 1)), 1, runLength);
                    runX = x; runY = y; runLength = 1;
                }
                if (x == x1 && y == y1) break;
                var e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
            if (horizontal) Rect(Math.Min(runX, runX + sx * (runLength - 1)), runY, runLength, 1);
            else Rect(runX, Math.Min(runY, runY + sy * (runLength - 1)), 1, runLength);
        }
        ctx.DrawGeometry(brush, null, geometry);
    }

    internal static Rect ToScreen(Rect map, MapRenderState s, Size viewport)
    {
        var tl = ToScreen(map.TopLeft, s, viewport);
        return new Rect(tl.X, tl.Y, Math.Max(2, map.Width * s.Scale), Math.Max(2, map.Height * s.Scale));
    }

    private static double FontSizePx(double points, MapRenderState s) => FontSizePx(points, s.Scale, s.Settings);

    /// <summary>
    /// A font size in pixels at a zoom. cMUD's text grows with the map; in the zMUD 7 look it stays at its own size when
    /// the map is zoomed in, so zooming in gives labels room.
    /// </summary>
    internal static double FontSizePx(double points, double scale, MapRenderSettings settings)
    {
        var zoom = scale / settings.ReferenceScale;
        return Math.Max(1, points * 96.0 / 72.0 * (settings.RaisedRoomEdges ? Math.Min(1, zoom) : zoom));
    }

    /// <summary>zMUD 7 places a label as it does a room: its point is the centre of a cell, the text starts at the cell's left side.</summary>
    internal const double ClassicLabelInset = 60;

    /// <summary>Where a label of this size is drawn in the zMUD 7 look: from half a cell left of its point, centred on it vertically.</summary>
    private static Point ClassicLabelAt(Point p, Size size, MapRenderState s) => new(p.X - ClassicLabelInset * s.Scale, p.Y - size.Height / 2);

    /// <summary>
    /// The zMUD 7 look: text keeps its size when the map is zoomed out, so a label placed beside a room can run into it.
    /// Moves such a label by the shortest way that is clear of rooms and other text; it stays when there is none.
    /// </summary>
    private static Point KeepClear(Point at, Size size, LevelGeometry level, List<Rect> taken, MapRenderState s, Size viewport)
    {
        var box = new Rect(at, size);
        var near = box.Inflate(new Thickness(size.Width + 40, size.Height * 2 + 40));
        if (!near.Intersects(new Rect(viewport))) return at;
        var rooms = level.Rooms.Select(r => ToScreen(r.Bounds, s, viewport)).Where(near.Intersects).Concat(taken.Where(near.Intersects)).ToList();
        if (!rooms.Any(box.Intersects)) return at;
        Point? best = null;
        var shortest = double.MaxValue;
        foreach (var r in rooms)
            foreach (var to in new[] { new Point(at.X, r.Top - size.Height - 1), new Point(at.X, r.Bottom + 1), new Point(r.Left - size.Width - 3, at.Y), new Point(r.Right + 3, at.Y) })
            {
                var way = Math.Abs(to.X - at.X) + Math.Abs(to.Y - at.Y);
                if (way >= shortest || way > size.Width + size.Height || rooms.Any(new Rect(to, size).Intersects)) continue;
                shortest = way;
                best = to;
            }
        return best ?? at;
    }

    private void DrawGrid(DrawingContext ctx, MapRenderState s, Size viewport, Rect visible, MapZone? zone, MapRenderSettings settings)
    {
        double incX = zone?.GridXInc > 0 ? zone.GridXInc : 120, incY = zone?.GridYInc > 0 ? zone.GridYInc : 120;
        double offX = (zone?.GridXOff ?? 0) + incX / 2, offY = (zone?.GridYOff ?? 0) + incY / 2;
        if (incX * s.Scale < 4) incX *= Math.Ceiling(4 / (incX * s.Scale));
        if (incY * s.Scale < 4) incY *= Math.Ceiling(4 / (incY * s.Scale));
        var gridColor = zone is not null && !zone.GridColor.IsNone && zone.GridColor.Value != 0
            ? MapRenderSettings.ToColor(zone.GridColor)
            : settings.GridColor;
        var pen = new Pen(Brush(gridColor), s.EditMode ? 1 : 0.5);
        for (var x = Math.Floor((visible.Left - offX) / incX) * incX + offX; x <= visible.Right; x += incX)
        {
            var sx = ToScreen(new Point(x, 0), s, viewport).X;
            ctx.DrawLine(pen, new Point(sx, 0), new Point(sx, viewport.Height));
        }
        for (var y = Math.Floor((visible.Top - offY) / incY) * incY + offY; y <= visible.Bottom; y += incY)
        {
            var sy = ToScreen(new Point(0, y), s, viewport).Y;
            ctx.DrawLine(pen, new Point(0, sy), new Point(viewport.Width, sy));
        }
    }

    private void DrawShadow(DrawingContext ctx, MapRenderState s, Size viewport, LevelGeometry level, Rect cull, Rect visible, Color color)
    {
        if (s.Settings.RaisedRoomEdges)
        {
            // zMUD 7: thin outlines, which leave the text over them legible.
            foreach (var room in level.Rooms)
                if (room.Bounds.Intersects(cull)) DrawOutline(ctx, Brush(color), ToScreen(room.Bounds, s, viewport));
            return;
        }
        var brush = Brush(Color.FromArgb(110, color.R, color.G, color.B));
        if (UseBatch(level, visible, s.Scale))
        {
            using (ctx.PushTransform(MapToScreen(s, viewport)))
                ctx.DrawGeometry(brush, null, CacheFor(level).AllRooms);
            return;
        }
        foreach (var room in level.Rooms)
            if (room.Bounds.Intersects(cull)) ctx.FillRectangle(brush, ToScreen(room.Bounds, s, viewport));
    }

    /// <summary>A crisp 1-pixel outline.</summary>
    private static void DrawOutline(DrawingContext ctx, IBrush brush, Rect r)
    {
        double x = Math.Round(r.Left), y = Math.Round(r.Top), w = Math.Round(r.Right) - x, h = Math.Round(r.Bottom) - y;
        if (w < 3 || h < 3)
        {
            ctx.FillRectangle(brush, new Rect(x, y, Math.Max(1, w), Math.Max(1, h)));
            return;
        }
        ctx.FillRectangle(brush, new Rect(x, y, w, 1));
        ctx.FillRectangle(brush, new Rect(x, y + h - 1, w, 1));
        ctx.FillRectangle(brush, new Rect(x, y + 1, 1, h - 2));
        ctx.FillRectangle(brush, new Rect(x + w - 1, y + 1, 1, h - 2));
    }

    // ------------------------------------------------------------------ batched drawing (large levels)

    /// <summary>Levels with at least this many rooms are drawn in batches when much of them is on screen.</summary>
    public const int BatchThreshold = 300;

    // Per level geometry, shared by every renderer (views of one map showing the same zone share the geometry, see
    // ZoneGeometryCache): the paths are immutable once built, and go with their level when no view shows it any more.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LevelGeometry, LevelCache> Caches = new();

    /// <summary>Rooms and link lines of a level as paths in map units, one per colour (built once per geometry).</summary>
    private sealed class LevelCache
    {
        public readonly List<(LinkLook Look, StreamGeometry Geometry)> Links = new();
        public readonly List<(uint Fill, StreamGeometry Geometry)> Rooms = new();
        public StreamGeometry AllRooms = new();
    }

    /// <summary>The transform from map units to viewport pixels.</summary>
    private static Matrix MapToScreen(MapRenderState s, Size viewport) =>
        Matrix.CreateTranslation(-s.Center.X, -s.Center.Y) * Matrix.CreateScale(s.Scale, s.Scale) *
        Matrix.CreateTranslation(viewport.Width / 2, viewport.Height / 2);

    private static bool UseBatch(LevelGeometry level, Rect visible, double scale)
    {
        if (level.Rooms.Count < BatchThreshold || scale * MapZone.DefaultRoomSize < 2) return false;
        var b = level.Bounds;
        if (b.Width <= 0 || b.Height <= 0) return false;
        var shown = visible.Intersect(b);
        return shown.Width * shown.Height >= 0.15 * b.Width * b.Height;
    }

    private static LevelCache CacheFor(LevelGeometry level)
    {
        if (Caches.TryGetValue(level, out var cache)) return cache;
        cache = new LevelCache();
        var links = new Dictionary<LinkLook, StreamGeometryContext>();
        var linkGeometries = new Dictionary<LinkLook, StreamGeometry>();
        foreach (var link in level.Links)
        {
            var key = LinkLook.Of(link);
            if (!links.TryGetValue(key, out var gc))
            {
                var g = new StreamGeometry();
                linkGeometries[key] = g;
                links[key] = gc = g.Open();
            }
            var pts = link.Points;
            gc.BeginFigure(pts[0], false);
            for (var i = 1; i < pts.Length; i++) gc.LineTo(pts[i]);
            gc.EndFigure(false);
        }
        foreach (var (key, gc) in links)
        {
            gc.Dispose();
            cache.Links.Add((key, linkGeometries[key]));
        }

        var rooms = new Dictionary<uint, (StreamGeometry G, StreamGeometryContext C)>();
        using (var all = cache.AllRooms.Open())
        {
            foreach (var room in level.Rooms)
            {
                var fill = room.Fill.ToUInt32();
                if (!rooms.TryGetValue(fill, out var entry))
                {
                    var g = new StreamGeometry();
                    rooms[fill] = entry = (g, g.Open());
                }
                AddRect(entry.C, room.Bounds);
                AddRect(all, room.Bounds);
            }
        }
        foreach (var (fill, (g, c)) in rooms)
        {
            c.Dispose();
            cache.Rooms.Add((fill, g));
        }
        Caches.AddOrUpdate(level, cache);
        return cache;
    }

    private static void AddRect(StreamGeometryContext gc, Rect r)
    {
        gc.BeginFigure(r.TopLeft, true);
        gc.LineTo(r.TopRight);
        gc.LineTo(r.BottomRight);
        gc.LineTo(r.BottomLeft);
        gc.EndFigure(true);
    }

    /// <summary>A link that is selected, or a link of a selected room (either end).</summary>
    private static bool IsSelectedLink(MapRenderState s, MapExit exit) =>
        s.SelectedExitIds.Contains(exit.Id) || exit.ReverseId >= 0 && s.SelectedExitIds.Contains(exit.ReverseId) ||
        s.SelectedRoomIds.Contains(exit.FromId) || s.SelectedRoomIds.Contains(exit.ToId);

    /// <summary>The radius of an "other" link's circle (on a side, or the dot off the lower-right corner).</summary>
    private static double OtherRadius(Rect room) => Math.Max(2, Math.Min(room.Width, room.Height) * 0.22);

    /// <summary>The circle of an "other" link with a side: just outside that side of the room.</summary>
    private static Point OtherSideCentre(Rect r, MapDir side)
    {
        var rad = OtherRadius(r);
        var edge = ZoneGeometry.Edge(r, side);
        var (dx, dy, _) = side.Delta();
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length > 0 ? new Point(edge.X + dx / length * rad, edge.Y + dy / length * rad) : edge;
    }

    /// <summary>The dot of the "other" links without a side: a little off the lower-right corner, diagonally.</summary>
    private static Point OtherDotCentre(Rect r)
    {
        var off = OtherRadius(r) * 1.35 / Math.Sqrt(2);
        return new Point(r.Right + off, r.Bottom + off);
    }

    private static double LoopRadius(Rect r) => Math.Max(2, r.Width * 0.18);

    private static Point LoopCentre(Rect r, MapDir side)
    {
        var e = ZoneGeometry.Edge(r, side);
        var (dx, dy, _) = side.Delta();
        return new Point(e.X + dx * LoopRadius(r), e.Y + dy * LoopRadius(r));
    }

    /// <summary>
    /// The box of the up or down arrow. cMUD: up and down links are small arrows just left of the room, up by its top and
    /// down by its bottom. zMUD 7: larger, and clear of the row of a link west (or its zone square).
    /// </summary>
    private static Rect ArrowBox(Rect r, bool up, bool classic)
    {
        var arrow = Math.Max(2, Math.Min(r.Width, r.Height) * (classic ? 0.2 : 0.11));
        var x = r.Left - arrow * (classic ? 1.5 : 1.6);
        var top = classic ? up ? r.Center.Y - r.Height * 0.25 - arrow : r.Center.Y + r.Height * 0.25
            : up ? r.Top + r.Height * 0.2 : r.Bottom - r.Height * 0.2 - arrow;
        return new Rect(x - arrow, top, arrow * 2, arrow);
    }

    /// <summary>The square at the end of a link to another zone (the zMUD 7 look).</summary>
    internal static Rect ZoneSquare(LinkVisual link, LevelGeometry level, MapRenderState s, Size viewport)
    {
        var end = ToScreen(link.Points[^1], s, viewport);
        var side = Math.Max(3, Math.Round((level.Rooms.Count > 0 ? level.Rooms[0].Bounds.Width : 120) * s.Scale * 0.46));
        return new Rect(Math.Round(end.X - side / 2), Math.Round(end.Y - side / 2), side, side);
    }

    /// <summary>
    /// The links drawn as a mark beside a room instead of a line, with the box of each mark on the screen: up and down
    /// arrows, the circles of "other" links and loops. The "other" links without a side share one dot.
    /// </summary>
    internal static IEnumerable<(Rect Box, IReadOnlyList<MapExit> Exits)> MarkedLinks(RoomVisual room, Rect r, MapRenderSettings settings)
    {
        static Rect Around(Point c, double rad) => new(c.X - rad, c.Y - rad, rad * 2, rad * 2);
        foreach (var up in new[] { true, false })
        {
            var exits = room.VerticalExits.Where(x => x.Direction == MapDir.Up == up).OrderBy(x => x.IsStub).ToList();
            if (exits.Count > 0) yield return (ArrowBox(r, up, settings.RaisedRoomEdges), exits);
        }
        foreach (var (side, exit) in room.OtherSides) yield return (Around(OtherSideCentre(r, side), OtherRadius(r)), [exit]);
        foreach (var (side, exit) in room.Loops) yield return (Around(LoopCentre(r, side), LoopRadius(r)), [exit]);
        if (room.OtherExits.Count > 0) yield return (Around(OtherDotCentre(r), OtherRadius(r)), room.OtherExits);
    }

    private void DrawMarkers(DrawingContext ctx, RoomVisual room, Rect r, MapRenderState s, MapRenderSettings settings)
    {
        foreach (var (side, exit) in room.OtherSides)
            ctx.DrawEllipse(Brush(IsSelectedLink(s, exit) ? settings.SelectColor : settings.LineColor), null, OtherSideCentre(r, side), OtherRadius(r), OtherRadius(r));
        var m = room.Markers;
        if (m == RoomMarkers.None) return;
        // The up/down arrows and the "other" dot sit on the map background: link colour. A stub's arrow is an outline.
        foreach (var up in new[] { true, false })
        {
            var (link, stub) = up ? (RoomMarkers.Up, RoomMarkers.UpStub) : (RoomMarkers.Down, RoomMarkers.DownStub);
            if ((m & (link | stub)) == 0) continue;
            var ink = Brush(room.VerticalExits.Any(x => x.Direction == MapDir.Up == up && IsSelectedLink(s, x)) ? settings.SelectColor : settings.LineColor);
            var box = ArrowBox(r, up, settings.RaisedRoomEdges);
            var tri = up ? Triangle(box.BottomLeft, box.BottomRight, new Point(box.Center.X, box.Top)) : Triangle(box.TopLeft, box.TopRight, new Point(box.Center.X, box.Bottom));
            ctx.DrawGeometry((m & link) != 0 ? ink : null, new Pen(ink, 1), tri);
        }
        if ((m & RoomMarkers.Other) != 0)
        {
            var selected = room.OtherExits.Any(x => IsSelectedLink(s, x));
            ctx.DrawEllipse(Brush(selected ? settings.SelectColor : settings.LineColor), null, OtherDotCentre(r), OtherRadius(r), OtherRadius(r));
        }
        if ((m & RoomMarkers.DoNotEnter) != 0 && settings.DrawDoNotEnter)
        {
            var pen = new Pen(Brushes.Red, Math.Max(1, r.Width * 0.08));
            var inset = r.Deflate(r.Width * 0.2);
            ctx.DrawLine(pen, inset.TopLeft, inset.BottomRight);
            ctx.DrawLine(pen, inset.TopRight, inset.BottomLeft);
        }
    }

    // ------------------------------------------------------------------ link kinds (ExitKindTbl)

    /// <summary>What a link is drawn with: its kind's colour, line style and inner line, and whether it is untested.</summary>
    private readonly record struct LinkLook(uint? Color, bool Untested, LinkLineStyle Style, int InnerWidth, uint? InnerColor)
    {
        public static LinkLook Of(LinkVisual link) =>
            new(link.Color?.ToUInt32(), link.Untested, link.Style, link.InnerWidth, link.InnerColor?.ToUInt32());
    }

    /// <summary>
    /// The pens of a link kind at a line thickness: the line in the kind's colour and style (dashed while untested, with
    /// ShowTested; none for a clear line), and for a kind with an inner line, a wider line with the inner line over it.
    /// </summary>
    private (IPen? Outer, IPen? Inner) LinkPens(LinkLook look, double thickness, MapRenderSettings settings, Color background)
    {
        if (look.Style == LinkLineStyle.Clear) return (null, null);
        var color = look.Color is { } c ? Color.FromUInt32(c) : settings.LineColor;
        var dashes = look.Untested && settings.ShowTested ? [3, 3] : DashesOf(look.Style);
        if (look.InnerWidth <= 0)
            return (new Pen(Brush(color), thickness) { DashStyle = dashes is null ? null : new DashStyle(dashes, 0) }, null);
        // A double line: the inner width is in pixels at 100% zoom, and grows with the zoom as the line's thickness does.
        var inner = thickness * look.InnerWidth;
        var outer = new Pen(Brush(color), inner + thickness * 2) { DashStyle = dashes is null ? null : new DashStyle(dashes, 0) };
        var innerColor = look.InnerColor is { } ic ? Color.FromUInt32(ic) : background;
        return (outer, new Pen(Brush(innerColor), inner) { DashStyle = dashes is null ? null : new DashStyle(dashes, 0) });
    }

    /// <summary>The dash pattern of a line style (in line thicknesses), or null for a solid line.</summary>
    public static double[]? DashesOf(LinkLineStyle style) => style switch
    {
        LinkLineStyle.Dash => [6, 3],
        LinkLineStyle.Dot => [1, 2],
        LinkLineStyle.DashDot => [6, 2, 1, 2],
        LinkLineStyle.DashDotDot => [6, 2, 1, 2, 1, 2],
        _ => null,
    };

    private static FontStyle MapFontStyle(MapRenderSettings settings) => settings.FontItalic ? FontStyle.Italic : FontStyle.Normal;

    private static FontWeight MapFontWeight(MapRenderSettings settings) => settings.FontBold ? FontWeight.Bold : FontWeight.Normal;

    // The up/down arrows of the previous frame and of this one, by their corners. Each geometry is a native path that
    // only the finalizer frees; a redraw where nothing moved (a move that keeps the view, a hover, a selection) reuses
    // last frame's instead of making new ones for every room with an up or down link.
    private Dictionary<(Point, Point, Point), StreamGeometry> _triangles = new(), _trianglesDrawn = new();

    /// <summary>Starts a frame: the arrows drawn in the last one can be reused, the older ones are let go.</summary>
    private void NextTriangleFrame()
    {
        (_triangles, _trianglesDrawn) = (_trianglesDrawn, _triangles);
        _trianglesDrawn.Clear();
    }

    private StreamGeometry Triangle(Point a, Point b, Point c)
    {
        if (!_triangles.TryGetValue((a, b, c), out var g)) g = NewTriangle(a, b, c);
        _trianglesDrawn[(a, b, c)] = g;
        return g;
    }

    private static StreamGeometry NewTriangle(Point a, Point b, Point c)
    {
        var g = new StreamGeometry();
        using var gc = g.Open();
        gc.BeginFigure(a, true);
        gc.LineTo(b);
        gc.LineTo(c);
        gc.EndFigure(true);
        return g;
    }

    /// <summary>
    /// A label's text colour: its style's colour, except that with the app theme the map's default style (StyleTbl 0,
    /// the map-wide default rather than a choice for one label) uses the theme's text colour.
    /// </summary>
    private static Color LabelColor(MapStyle? style, MapRenderSettings settings) =>
        style is null || style.Color.IsNone || settings.UsesTheme && style.Id == 0 ? settings.TextColor : MapRenderSettings.ToColor(style.Color);

    /// <summary>Link and room labels smaller than this (pixels) are not drawn: unreadable, and costly on zone overviews.</summary>
    public const double MinTextPixels = 6;

    private static StreamGeometryContext Batch<TKey>(Dictionary<TKey, (StreamGeometry G, StreamGeometryContext C)> batches, TKey key) where TKey : notnull
    {
        if (batches.TryGetValue(key, out var entry)) return entry.C;
        var g = new StreamGeometry();
        entry = (g, g.Open());
        batches[key] = entry;
        return entry.C;
    }

    private static void AddArrow(StreamGeometryContext gc, Point from, Point to, double scale)
    {
        var len = Math.Clamp(scale * 45, 4, 12);
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var d = Math.Sqrt(dx * dx + dy * dy);
        if (d < 0.5) return;
        dx /= d;
        dy /= d;
        var back = new Point(to.X - dx * len, to.Y - dy * len);
        gc.BeginFigure(to, true);
        gc.LineTo(new Point(back.X - dy * len * 0.5, back.Y + dx * len * 0.5));
        gc.LineTo(new Point(back.X + dy * len * 0.5, back.Y - dx * len * 0.5));
        gc.EndFigure(true);
    }

    private static void AddDoor(StreamGeometryContext gc, Point at, double scale)
    {
        var half = Math.Clamp(scale * 18, 2, 6);
        AddRect(gc, new Rect(at.X - half, at.Y - half, half * 2, half * 2));
    }

    /// <summary>Screen rectangles of the labels drawn so far, bucketed so that overlap checks stay cheap.</summary>
    private sealed class LabelGrid
    {
        private const double Cell = 64;
        private readonly Dictionary<(int, int), List<Rect>> _cells = new();

        /// <summary>Adds <paramref name="r"/> unless it overlaps a label already added.</summary>
        public bool TryAdd(Rect r)
        {
            int x0 = (int)Math.Floor(r.Left / Cell), x1 = (int)Math.Floor(r.Right / Cell);
            int y0 = (int)Math.Floor(r.Top / Cell), y1 = (int)Math.Floor(r.Bottom / Cell);
            for (var x = x0; x <= x1; x++)
                for (var y = y0; y <= y1; y++)
                    if (_cells.TryGetValue((x, y), out var list) && list.Any(o => o.Intersects(r))) return false;
            for (var x = x0; x <= x1; x++)
                for (var y = y0; y <= y1; y++)
                {
                    if (!_cells.TryGetValue((x, y), out var list)) _cells[(x, y)] = list = new List<Rect>();
                    list.Add(r);
                }
            return true;
        }
    }

    private void DrawRoomLabel(DrawingContext ctx, RoomVisual room, Rect r, MapRenderState s, MapRenderSettings settings)
    {
        var st = room.LabelStyle;
        var color = LabelColor(st, settings);
        var text = Text(room.Label!, settings.FontFamily, FontSizePx(settings.FontSize, s),
            st?.IsItalic == true || settings.FontItalic ? FontStyle.Italic : FontStyle.Normal,
            st?.IsBold == true || settings.FontBold ? FontWeight.Bold : FontWeight.Normal, color);
        var (dx, dy, _) = room.LabelDir.Delta();
        var x = dx < 0 ? r.Left - text.Width - 2 : dx > 0 ? r.Right + 2 : r.Center.X - text.Width / 2;
        var y = dy < 0 ? r.Top - text.Height - 1 : dy > 0 ? r.Bottom + 1 : r.Center.Y - text.Height / 2;
        text.Draw(ctx, new Point(x, y));
    }

    private CachedText Text(string text, string family, double size, FontStyle style, FontWeight weight, Color color)
    {
        var key = (text, family, Math.Round(size, 1), (int)style * 1000 + (int)weight, color.ToUInt32());
        if (_textCache.TryGetValue(key, out var cached)) return cached;
        if (_textCache.Count > 4000) _textCache.Clear();
        cached = new CachedText(text, new Typeface(new FontFamily(family), style, weight), key.Item3, Brush(color));
        _textCache[key] = cached;
        return cached;
    }

    /// <summary>
    /// A label's text, measured and laid out once. <see cref="FormattedText"/> lays its lines out again (text shaping)
    /// every time it is drawn, which on a map with hundreds of labels on screen was a large part of each frame, and
    /// left shaped glyph runs for the finalizer each time; the lines of a <see cref="TextLayout"/> are kept and redrawn.
    /// </summary>
    private sealed class CachedText
    {
        private readonly TextLayout _layout;

        public CachedText(string text, Typeface typeface, double size, IBrush brush)
        {
            _layout = new TextLayout(text, typeface, size, brush);
            // FormattedText's measures: the widest line (without trailing spaces), and the lines' heights added up.
            foreach (var line in _layout.TextLines)
            {
                Width = Math.Max(Width, line.Width);
                Height += line.Height;
            }
        }

        public double Width { get; }

        public double Height { get; }

        /// <summary>Draws the text with its top-left corner at <paramref name="at"/> (as <see cref="DrawingContext.DrawText"/>).</summary>
        public void Draw(DrawingContext ctx, Point at) => _layout.Draw(ctx, at);
    }

    private IBrush Brush(Color c)
    {
        var key = c.ToUInt32();
        if (!_brushes.TryGetValue(key, out var b)) _brushes[key] = b = new ImmutableSolidColorBrush(c);
        return b;
    }
}

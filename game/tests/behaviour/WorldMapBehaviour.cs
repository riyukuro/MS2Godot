using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The world map of a character that has seen most fields (<see cref="MapTraveller"/>). Where a field or a row stands is asked
/// of the native window as it is at that step; the driver plays the movie with the same places.</summary>
public sealed class WorldMapBehaviour : BehaviourWindow
{
    QuestTable quests;
    WorldMapWindow last;

    WorldMapController Map => Field<WorldMapController>("worldMapSide");
    WorldMapWindow Win => last = (Dialog == null ? null : Map?.Native as WorldMapWindow) ?? last;
    public override MovieDialog Dialog => Field<MovieDialog>("worldMap");
    public override IEnumerable<object> Askers => new object[] { Map };
    // the pictures of the map come through the first; the scales of the labels are the movie's own bookkeeping
    public override ICollection<string> Ignored => new[] { "TilesQueued", "Diag", "Unloaded", "ReleaseAtlases", "ZoomHoldScale", "ZoomReleaseScale" };

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(1.5);
        quests = (QuestTable)Call("SessionQuestTable");
        for (int i = 0; i < 1200 && !Ms2Godot.Field.LoadComplete; i++) await Driver.Frames(1);
        await Driver.Frames(5);
    }

    public override void Fresh() => Set("worldMapSide", null);      // it is kept from open to open

    public override void Open()
    {
        Call("ToggleWorldMap");
        MapTraveller.Dress(Map, quests);
        Map.SendRequestWorldmap = (mode, _, _) => _ = Answer(mode);
    }

    public override ICollection<string> Done => new[] { "SendRequestWorldmap" };

    // the server's answer, a tenth of a second later: the signs of a world, or its fields' ranks
    async Task Answer(int mode)
    {
        var map = Map;
        await Driver.Frames(6);
        if (map != Map || Dialog == null) return;
        Server(mode == 0 ? "signs" : "ranks");
    }

    public override void CloseAtOnce() { if (Dialog != null) Map.CloseAtOnce(); }

    /// <summary>The pictures of the map's fields are read by a worker.</summary>
    public override bool Ready =>
        Dialog == null || (Canvas(Dialog) is { } c ? c.Map.Complete : Map.QueuedTiles == 0);

    static WorldMapCanvas Canvas(Node n)
    {
        foreach (var child in n.GetChildren())
            if ((child as WorldMapCanvas ?? Canvas(child)) is { } found) return found;
        return null;
    }

    public override Rect2 Area => new(0, 0, (float)WorldMapWindow.Width, (float)WorldMapWindow.Height);

    static Rect2 Box((double X, double Y, double W, double H) b) => new((float)b.X, (float)b.Y, (float)b.W, (float)b.H);
    static readonly WorldMapWindow Layout = new();

    static readonly (string Name, WorldMapSpot Spot, int Count)[] Spots =
    {
        ("close", WorldMapSpot.Close, 0), ("world", WorldMapSpot.World, 0), ("island", WorldMapSpot.Island, 3), ("tickets", WorldMapSpot.Tickets, 0),
        ("settings", WorldMapSpot.Settings, 0), ("locate", WorldMapSpot.Locate, 0), ("mode", WorldMapSpot.Mode, 5), ("goals", WorldMapSpot.MissionToggle, 0),
        ("goal back", WorldMapSpot.RewardPrev, 0), ("goal next", WorldMapSpot.RewardNext, 0), ("goal prize", WorldMapSpot.RewardSlot, 0),
        ("goal take", WorldMapSpot.RewardTake, 0), ("goal panel", WorldMapSpot.MissionPanel, 0), ("fortress", WorldMapSpot.Fortress, 0),
        ("go", WorldMapSpot.SearchButton, 0), ("search", WorldMapSpot.Search, 0), ("ok", WorldMapSpot.FilterOk, 0), ("filter", WorldMapSpot.Filter, 2),
    };

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            foreach (var (name, spot, count) in Spots)
            {
                if (spot is WorldMapSpot.Filter or WorldMapSpot.FilterOk) continue;     // over the map, only while the panel is open
                for (int i = 0; i < Math.Max(1, count); i++)
                {
                    var box = Box(Layout.Box(new(spot, i)));
                    // behind the title bar are the map's names and the light along its edge
                    if (spot is WorldMapSpot.World or WorldMapSpot.Tickets) box = box.Grow(-Edge);
                    var c = box.GetCenter();
                    yield return new(name, count == 0 ? -1 : i, box, Lit: spot is WorldMapSpot.World or WorldMapSpot.Mode or WorldMapSpot.Search, Through: c.X < Layout.View.Left + Layout.View.Width && c.Y > Layout.View.Top);
                }
            }
            yield return new("title", -1, Box((0, 0, WorldMapWindow.Width, WorldMapWindow.BarHeight + Edge)), Runs: true);
            yield return new("title", -1, Box(Layout.Box(new(WorldMapSpot.World))).Grow(Edge), Runs: true);
            if (Win is { SettingsOpen: true })
                yield return new("panel", -1, Box((WorldMapWindow.PanelX, WorldMapWindow.PanelY, WorldMapWindow.PanelWidth, WorldMapWindow.PanelHeight)));
            var canvas = Dialog is { } open ? Canvas(open) : null;
            for (int i = 0; i < WorldMapWindow.ListHeight / WorldMapWindow.RowHeight; i++)
            {
                int row = (Win?.List.First ?? 0) + i;
                if (Win is { } win && row < win.Rows.Count && win.Rows[row].Button != null)      // the chains round a hard dungeon's sign turn
                    yield return new("row button", i, Box(win.Box(new(WorldMapSpot.RowButton, row))).Grow(4), Runs: true);
                bool cut = canvas?.LineIsLong(row) == true;       // the movie's ends below the scroll bar
                yield return new(cut ? "long row" : "row", i, Box((WorldMapWindow.ListX + Edge, WorldMapWindow.ListY + i * WorldMapWindow.RowHeight, WorldMapWindow.ListWidth - Edge + (cut ? 12 : 0), WorldMapWindow.RowHeight)));
            }
            yield return new("list bar", -1, Box((WorldMapWindow.ListBarX, WorldMapWindow.ListBarY, WorldMapWindow.ListBarWidth, WorldMapWindow.ListTrack)));
            if (Dialog is { } dialog && Canvas(dialog) is { Map: { } map } && Win is { } w)
            {
                var view = Box((Layout.View.Left, Layout.View.Top, Layout.View.Width, Layout.View.Height));
                Rect2 On(MapField f, Rect2 box, float room = 0) => new Rect2(At(w.View.WindowPoint(f.X + box.Position.X, f.Y + box.Position.Y)), box.Size * (float)w.View.Scale).Grow(room).Intersection(view.Grow(Edge));
                foreach (var f in w.Fields)
                    if (f.Has(MapMark.Event)) yield return new("event", -1, On(f, map.EventBox(f), 40), Runs: true);
                foreach (var f in w.Fields)     // the light that comes and goes on an event's field, and the signs with a part that turns
                {
                    if (f.Has(MapMark.Event)) yield return new("event field", -1, On(f, new(0, 0, (float)f.Width, (float)f.Height), 8), Runs: true);
                    foreach (var mark in Turning)
                        if (f.Has(mark)) yield return new("sign", -1, On(f, map.LoopBox(f, mark), 14), Runs: true);
                }
                foreach (var f in w.Fields)
                    if (f.ShowName && map.NameIsLong(f)) yield return new("long name", -1, On(f, map.NameField(f).Rect, 10));
            }
            // the light round the chosen mode's button goes past it
            yield return new("mode light", -1, Box((WorldMapWindow.FirstMode, WorldMapWindow.ModeY, 5 * WorldMapWindow.ModeWidth, WorldMapWindow.ModeHeight)).Grow(24), Lit: true, Through: true);
            yield return new("map", -1, Box((Layout.View.Left, Layout.View.Top, Layout.View.Width, Layout.View.Height)));
        }
    }

    /// <summary>A picture is compared in squares: one at the list's edge still shows the map beside it.</summary>
    const int Edge = 8;
    static readonly MapMark[] Turning = { MapMark.Dungeon, MapMark.Self, MapMark.Gate, MapMark.Portal, MapMark.Progress, MapMark.Ranking };

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Vector2 At((double X, double Y) p) => new((float)p.X, (float)p.Y);

    /// <summary>The middles of the fields that lie in the open, without a mark under them.</summary>
    List<Vector2> Open(WorldMapWindow w)
    {
        var all = new List<Vector2>();
        foreach (var f in w.Fields)
        {
            var at = w.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
            if (at.X is > 330 and < 1180 && at.Y is > 260 and < 850 && w.HitTest(at.X, at.Y) is { Part: WorldMapSpot.Map, Mark: MapMark.None, Index: >= 0 }) all.Add(At(at.X, at.Y));
        }
        return all;
    }

    /// <summary>A place near the middle where no field lies: the movie takes a pull that begins on a field for a click on it as well.</summary>
    static Vector2 Sea(WorldMapWindow w)
    {
        var (best, away) = (At(700, 600), double.MaxValue);
        for (int y = 260; y <= 850; y += 10)
            for (int x = 330; x <= 1180; x += 10)
            {
                double far = Math.Pow(x - 700, 2) + Math.Pow(y - 600, 2);
                if (far < away && Near(x, y)) (best, away) = (At(x, y), far);
            }
        return best;
        bool Near(int x, int y)
        {
            for (int dy = -12; dy <= 12; dy += 12)
                for (int dx = -12; dx <= 12; dx += 12)
                    if (w.HitTest(x + dx, y + dy) is not { Part: WorldMapSpot.Map, Mark: MapMark.None, Index: < 0 }) return false;
            return true;
        }
    }

    /// <summary>A place on the first sign of this kind where no other lies over it, with room on every side.</summary>
    Vector2 Mark(WorldMapWindow w, MapMark mark)
    {
        const double room = 3;
        foreach (var f in w.Fields)
        {
            // the player's own sign moves and reaches over the party's and the air taxi's; that one comes with the mouse
            bool comes = mark == MapMark.AirTaxi;
            if (!f.Has(mark) || mark is MapMark.AirTaxi or MapMark.Party && f.Has(MapMark.Self)) continue;
            bool Hits(double x, double y) => w.HitTest(x, y) is { Part: WorldMapSpot.Map } h
                && (h.Mark == mark || comes && h.Mark == MapMark.None && w.FieldOf(h) == f && WorldMapMarks.OnAirTaxi(f, w.View.MapPoint(x, y)));
            var (p, a) = (WorldMapMarks.Place(f, mark), WorldMapMarks.Area(f, mark));
            foreach (double part in new[] { 0.5, 0.35, 0.65, 0.2, 0.8 })
            {
                var at = w.View.WindowPoint(f.X + p.X + a.X + a.Width * part, f.Y + p.Y + a.Y + a.Height / 2);
                if (Hits(at.X, at.Y) && Hits(at.X - room, at.Y) && Hits(at.X + room, at.Y) && Hits(at.X, at.Y - room) && Hits(at.X, at.Y + room)) return At(at.X, at.Y);
            }
        }
        GD.Print($"behaviour: no field shows a sign {mark} that lies free");
        return Place("title", 0);       // not on the map: the light round the player's sign takes the mouse in the movie, further out with each moment
    }

    public override bool PlacesMove => true;

    public override Vector2 Place(string kind, int i)
    {
        foreach (var (name, spot, _) in Spots)
            if (name == kind) return Box(Layout.Box(new(spot, Math.Max(i, 0)))).GetCenter();
        switch (kind)
        {
            case "title": return At(500, 30);
            case "map": return At(700, 600);
            case "row": return At(WorldMapWindow.ListX + 150, WorldMapWindow.ListY + (i + 0.5) * WorldMapWindow.RowHeight);
            case "row button": return At(WorldMapWindow.ListX + WorldMapWindow.RowButtonX + 14, WorldMapWindow.ListY + (i + 0.5) * WorldMapWindow.RowHeight);
            case "list thumb": return At(WorldMapWindow.ListBarX + 7, WorldMapWindow.ListBarY + 15);        // while the first row is shown
            case "list track": return At(WorldMapWindow.ListBarX + 7, WorldMapWindow.ListBarY + 600);
        }
        if (Win is not { } w) return At(700, 600);
        if (kind == "sea") return Sea(w);
        if (kind == "field") return Open(w) is { Count: > 0 } all ? all[i % all.Count] : At(700, 600);
        if (kind.StartsWith("mark ") && Enum.TryParse(kind[5..], out MapMark mark)) return Mark(w, mark);
        throw new ArgumentException("no part " + kind);
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "ranks": Map.OnWorldmap(new Worldmap(1, null, null, MapTraveller.Ranks(Map.Table))); break;
            case "signs": Map.OnWorldmap(MapTraveller.Signs(Map)); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over close; over world; over island 0; over island 1; over island 2; over mode 0; over mode 2; over settings; over locate; over goals; over fortress; over tickets; over search; over go; over row 2; over title; out",
        "over field 0; over field 3; over field 7; press field 3; release; out; click field 5; out; double field 2; right field 3; out",
        "click mode 1; server ranks; out; click mode 2; out; click mode 3; over row 1; click mode 4; out; click mode 0; server signs; out",
        "press island 1; out; release; click island 1; over field 0; out; click island 2; over field 0; out; click island 0; out; right island 1",
        "wheel row 3 3; over row 5; wheel row 3 60; wheel row 3 -2; click row 4; out; click row 9; out; click list track; pull list thumb by 0,200; out",
        "wheel map 1; wheel map 2; wheel map 12; over field 4; wheel map -3; wheel map -20; out",
        "pull sea by -160,-120; over field 1; pull sea by 420,330; pull sea by 420,330; pull sea by -30,3; out; click locate; out; wheel map 12; click locate; out",
        "pull field 3 by -30,3",
        "click search; type he; out; click go; out; click row 1; out; click search; key Backspace; key Backspace; key Enter; out",
        "click search; type a; key Enter; over row 0; click row 0; click mode 2; out; click island 1; out; key Escape",
        "click settings; over filter 0; over filter 1; click filter 1; out; click ok; out; click settings; click settings; out; click settings; click map; out",
        "click goals; out; over goal panel; click goal next; click goal back; over goal prize; click goal take; click goals; out",
        "press goals; out; release; press goals; out; over goals; release; out",
        "over mark AirTaxi; over mark Taxi; over mark Boss; over mark Party; over mark Quest; out; click mark Taxi; out",
        "pull title by 40,30; pull title by -900,0; pull title by 0,900; pull title by 0,-900; reopen; click tickets; over tickets; out",
        "click mode 2; wheel map 3; click island 1; click close; reopen; out; key Escape; reopen; click fortress; out",
    };

    public override string Wander(Random r)
    {
        string field = "field " + r.Next(20), row = "row " + r.Next(20), island = "island " + r.Next(3), mode = "mode " + r.Next(5);
        return r.Next(20) switch
        {
            0 or 1 => "over " + field,
            2 => "click " + field,
            3 => Pick(r, "double ", "right ") + field,
            4 => "click " + island,
            5 or 6 => "click " + mode,
            7 or 8 => $"wheel map {r.Next(1, 6) * (r.Next(2) == 0 ? -1 : 1)}",
            9 or 10 => $"pull sea by {r.Next(-300, 300)},{r.Next(-300, 300)}",
            11 => $"wheel {row} {r.Next(1, 9) * (r.Next(3) == 0 ? -1 : 1)}",
            12 => Pick(r, "over ", "click ") + row,
            13 => "over " + Pick(r, island, mode, "settings", "locate", "goals", "search", "tickets"),
            14 => "click " + Pick(r, "settings", "filter 0", "filter 1", "ok"),
            15 => "click " + Pick(r, "locate", "goals", "goal next", "goal back"),
            16 => "click " + Pick(r, "search", "go"),
            17 => "type " + Pick(r, "a", "e", "he"),
            18 => "key " + Pick(r, "Enter", "Backspace"),
            _ => Pick(r, "out", "reopen", "click title", "click list track"),
        };
    }
}

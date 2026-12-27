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
                if (spot is not (WorldMapSpot.Filter or WorldMapSpot.FilterOk))     // over the map, only while the panel is open
                    for (int i = 0; i < Math.Max(1, count); i++) yield return new(name, count == 0 ? -1 : i, Box(Layout.Box(new(spot, i))));
            yield return new("title", -1, Box((0, 0, WorldMapWindow.Width, WorldMapWindow.BarHeight)), Runs: true);
            yield return new("list bar", -1, Box((WorldMapWindow.ListBarX, WorldMapWindow.ListBarY, WorldMapWindow.ListBarWidth, WorldMapWindow.ListTrack)));
            for (int i = 0; i < WorldMapWindow.ListHeight / WorldMapWindow.RowHeight; i++)
                yield return new("row", i, Box((WorldMapWindow.ListX, WorldMapWindow.ListY + i * WorldMapWindow.RowHeight, WorldMapWindow.ListWidth, WorldMapWindow.RowHeight)));
            yield return new("map", -1, Box((Layout.View.Left, Layout.View.Top, Layout.View.Width, Layout.View.Height)));
        }
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);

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

    Vector2 Mark(WorldMapWindow w, MapMark mark)
    {
        foreach (var f in w.Fields)
        {
            if (!f.Has(mark)) continue;
            var (p, a) = (WorldMapMarks.Place(f, mark), WorldMapMarks.Area(f, mark));
            var at = w.View.WindowPoint(f.X + p.X + a.X + a.Width / 2, f.Y + p.Y + a.Y + a.Height / 2);
            if (w.HitTest(at.X, at.Y) is { Part: WorldMapSpot.Map } h && h.Mark == mark) return At(at.X, at.Y);
        }
        return At(700, 600);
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
        "pull map by -160,-120; over field 1; pull map by 900,900; pull map by -30,3; out; click locate; out; wheel map 12; click locate; out",
        "click search; type he; out; click go; out; click row 1; out; click search; key Backspace; key Backspace; key Enter; out",
        "click search; type a; key Enter; over row 0; click row 0; click mode 2; out; click island 1; out; key Escape",
        "click settings; over filter 1; click filter 1; out; click ok; out; click settings; click settings; out; click settings; click map; out",
        "click goals; out; over goal panel; click goal next; click goal back; over goal prize; click goal take; click goals; out",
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
            9 or 10 => $"pull map by {r.Next(-300, 300)},{r.Next(-300, 300)}",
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

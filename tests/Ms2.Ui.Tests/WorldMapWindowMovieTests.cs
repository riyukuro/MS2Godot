using System.Globalization;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.WorldMap;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The world map without its movie (<see cref="WorldMapWindow"/>) beside the movie, both on the player's data and driven by their own
/// controller: the same mouse at the same places gives the same callbacks and tooltips, the same fields with the same marks at the
/// same places, the same list. What the window does otherwise on purpose is told at the step that leaves it out.
/// </summary>
public partial class WorldMapTests
{
    /// <summary>One of the two maps: its controller, its player and what it told.</summary>
    sealed class Atlas
    {
        public WorldMapController C;
        public UiHost H;
        public Player P;
        public WorldMapWindowHost Native;
        public WorldMapWindow W => Native?.Window;
        public readonly List<string> Said = new();
        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;
        long now;

        public static Atlas Open(bool native, Action<WorldMapController> setup, uint fieldId = Tria, UiModel model = null, double width = 1920, double height = 1080)
        {
            Packs();
            var a = new Atlas
            {
                C = new WorldMapController { Table = table, Meta = meta, FieldId = (int)fieldId, PlayerName = "Tester", PlayerLevel = 45, JobGroupId = 50, VisitedFields = new[] { Tria }, Npcs = npcs, Rooms = rooms },
            };
            setup?.Invoke(a.C);
            if (native)
            {
                a.Native = new WorldMapWindowHost(a.C);
                a.P = a.Native.Player;
                a.W.Clock = () => a.now;
            }
            else (_, a.P) = src.Open(a.C.Movie, r => r.Budget = 200_000_000);
            (a.P.StageW, a.P.StageH) = (width, height);
            a.H = new UiHost(a.P, a.C, model ?? HudShapedModel(50, 45));
            Assert.That(a.H.Load(), Is.True);
            a.Drain();
            var before = a.P.External;
            a.P.External = (n, args) => { a.Hear(n, args); return before?.Invoke(n, args); };
            return a;
        }

        static string Text(object v) => v switch
        {
            string s => s,
            bool b => b ? "true" : "false",
            AsArray x => "[" + string.Join(";", x.Items.Select(Text)) + "]",
            null => "null",
            _ => Rt.ToString(v),
        };

        void Hear(string to, object[] a)
        {
            if (to is "Localize" or "MouseCursor" || a.Length == 0) return;
            string what = Rt.ToString(a[0]).ToLowerInvariant();
            if (what is "ontopmostlayer" or "button_click" || to == "Sound") return;
            if (to == "Tooltip")
            {
                if (what != "createtooltip") return;
                Said.Add("tooltip " + string.Join(" ", new[] { "tooltip", "text", "texts", "channels", "levels", "times", "types", "taxicost", "taxidesc", "tooltipAlign", "onDelay", "offDelay" }
                    .Select(m => (m, v: H.Get(a[2], m))).Select(m => (m.m, v: Text(m.v))).Where(m => m.v is not ("null" or "undefined")).Select(m => m.m + "=" + m.v)) + " at " +
                         string.Join(",", new[] { "x", "y", "width", "height" }.Select(m => Math.Round(Rt.ToNumber(H.Get(a[3], m))))));
                return;
            }
            Said.Add(what + "(" + string.Join(",", a.Skip(1).Select(Text)) + ")");
        }

        public void Pass(int ticks)
        {
            for (int i = 0; i < ticks; i++) { C.Process(); P.Tick(); now += 16; if (Native is { Running: true }) Native.Advance(1.0 / 60); }
        }
        public void Drain() { for (int i = 0; i < 600 && C.QueuedTiles > 0; i++) Pass(1); Pass(20); }
        public string Take() { string s = string.Join(" ", Said); Said.Clear(); return s; }

        // ---- the mouse, in the window's own places

        (double X, double Y) On(double x, double y) => (Entity.x + x * Entity.scaleX, Entity.y + y * Entity.scaleY);
        public void To(double x, double y) { var (gx, gy) = On(x, y); P.MouseMove(gx, gy); Pass(1); }
        public void Move(double x, double y) { To(x - 1, y); To(x, y); }
        /// <summary>A click where the mouse has rested: the movie's air taxi sign takes none while it still comes in.</summary>
        public void Click(double x, double y, int after = 30) { Move(x, y); Pass(60); Press(after); }
        public void Press(int after) { P.MouseButton(true); Pass(2); P.MouseButton(false); Pass(after); }
        public void Hover(double x, double y) { Move(1690, 985); Pass(2); Said.Clear(); Move(x, y); Pass(2); }

        // ---- what shows

        public static AsDisplayObject Find(AsDisplayObject o, string name)
        {
            if (o.InstanceName == name) return o;
            if (o is AsContainer c) foreach (var k in c.Children) if (Find(k, name) is { } r) return r;
            return null;
        }

        public (double X, double Y, double Scale) View()
        {
            if (W != null) return (W.View.X, W.View.Y, W.View.Scale);
            var map = (AsDisplayObject)H.Get(Entity, "m_worldmap");
            return (map.x, map.y, map.scaleX);
        }

        static readonly Dictionary<string, MapMark> Parts = new()
        {
            ["m_partyIcon"] = MapMark.Party, ["m_buddyIcon"] = MapMark.Buddy, ["m_dungeonIcon"] = MapMark.Dungeon, ["m_questIcon"] = MapMark.Quest, ["m_taxiIcon"] = MapMark.Taxi,
            ["m_mypcIcon"] = MapMark.Self, ["m_shadowgateIcon"] = MapMark.Gate, ["m_myhouseIcon"] = MapMark.House, ["m_bossIcon"] = MapMark.Boss, ["m_portalIcon"] = MapMark.Portal,
            ["m_ranking"] = MapMark.Ranking, ["m_functionNpcIcon"] = MapMark.Npc,
        };
        public static MapMark MarkOf(string part) => part != null && Parts.TryGetValue(part, out var mark) ? mark : MapMark.None;
        static string N(double v) => (Math.Round(v * 2) / 2).ToString(CultureInfo.InvariantCulture);

        /// <summary>Every field that stands on the ground with its corner on the map and its marks at their places from there.</summary>
        public List<string> Fields()
        {
            var all = new List<string>();
            if (W != null)
            {
                // the movie's scenery has no signs either
                foreach (var f in W.Fields.Where(f => !f.Scenery))
                    all.Add($"{N(f.X)},{N(f.Y)}: " + string.Join(" ", Parts.Values.Where(f.Has).Select(m => $"{m} {N(WorldMapMarks.Place(f, m).X)},{N(WorldMapMarks.Place(f, m).Y)}").Order(StringComparer.Ordinal)));
            }
            else
            {
                foreach (var tile in ((AsContainer)H.Get(Entity, "m_iconmap")).Children.OfType<AsContainer>())
                {
                    if (tile.numChildren == 0 || Find(tile, "m_hitarea") == null) continue;
                    var marks = tile.Children.Where(o => o.IsVisible && o.InstanceName != null && Parts.ContainsKey(o.InstanceName)).Select(o => $"{Parts[o.InstanceName]} {N(o.x)},{N(o.y)}").Order(StringComparer.Ordinal);
                    all.Add($"{N(tile.x)},{N(tile.y)}: " + string.Join(" ", marks));
                }
            }
            all.Sort(StringComparer.Ordinal);
            return all;
        }

        static IEnumerable<AsTextField> Texts(AsDisplayObject o)
        {
            if (o == null || !o.IsVisible) yield break;
            if (o is AsTextField { Text.Length: > 0 } t) yield return t;
            if (o is AsContainer c) foreach (var k in c.Children) foreach (var r in Texts(k)) yield return r;
        }

        /// <summary>The lines of the list with their heights, from its first shown one.</summary>
        public List<string> Lines()
        {
            if (W != null)
                return W.Rows.Skip(W.List.First).Take(WorldMapWindow.ShownRows).Select((r, i) => $"{i} {(r.Line == MapLine.Fishing ? ChatPlainText.Read(r.Text).Text : FieldMissions.SaysLocked(r.Text) ? ChatPlainText.Read(r.Text).Text : r.Text).Trim()}").ToList();
            var info = (AsDisplayObject)H.Child("m_searchInfo");
            double top = On(0, WorldMapWindow.ListY).Y;
            return Texts(info).Select(t => (Row: (int)Math.Floor((t.LocalToGlobal(0, 0).Item2 - top) / WorldMapWindow.RowHeight), t.Text))
                .Where(t => t.Row >= 0 && t.Row < WorldMapWindow.ShownRows).OrderBy(t => t.Row).Select(t => $"{t.Row} {t.Text.Trim()}").ToList();
        }
    }

    static List<(int, string, string)> SpecialNpcsOf(Ms2.Formats.Pack.PackSet packs)
    {
        var k = FeatureElements.Constants(packs);
        var l = new List<(int, string, string)>();
        for (int i = 0; i < 20; i++) if (k.String("WorldmapSpecialFunctionNpcID" + i) is { } id) l.Add((int.Parse(id), k.String("WorldmapSpecialFunctionNpcFrame" + i) ?? "", k.String("WorldmapSpecialFunctionNpcTooltip" + i) ?? ""));
        return l;
    }
    sealed class WorldMapQuestRigAccess(string env) { static readonly PerDataSet<WorldMapQuestRig> slot = new(); public WorldMapQuestRig Rig { get; } = WorldMapQuestRig.For(slot, env); }

    /// <summary>A character that has been about: most fields seen, half the stations found, quests, a party, bosses.</summary>
    static void Travelled(WorldMapController c)
    {
        var first = table.WorldTiles(102);
        var fields = first.Select(t => (int)t.FieldId).ToArray();
        var quests = new WorldMapQuestRigAccess(DataSets.Var).Rig;
        quests.Lv = 45;
        foreach (var d in quests.Table.Quests.Where(d => d.Type == 0).OrderBy(d => d.Id).Take(400).Where((_, i) => i % 9 == 0)) quests.Start(d.Id, d.Id % 2 == 0);
        c.VisitedFields = table.Worlds.Values.SelectMany(w => w).Where((_, i) => i % 3 != 0).Select(t => t.FieldId).Append(Tria).ToArray();
        c.HasPlayer = () => true;
        c.CurrentChannel = () => 2;
        c.ChannelLimit = _ => 20;
        c.FoundTaxis = meta.TaxiStations.Keys.Where((_, i) => i % 2 == 0).Select(k => (uint)k).Append(Tria).ToHashSet();
        c.SelfCharacterId = () => 1;
        c.Party = PartyBookOf((Member(1, "Selfy", (int)Tria, 2), false), (Member(2, "Alpha", (int)Tria, 2), false), (Member(3, "Bravo", (int)Tria, 5), false), (Member(4, "Charly", fields[20], 5), false));
        c.Quests = quests.Quests((int)Tria);
        c.MissionState = quests;
        c.Missions = FieldMissions.Load(packs, new Ms2.Formats.World.GameStrings(packs, "en").Languages, LobbyFeatures.LocaleOf(packs), f => LobbyFeatures.IsEnabled(packs, f));
        c.MissionRewards = FieldMissionTable.Load(packs);
        c.EventIcon = f => f == (uint)fields[10] || f == (uint)fields[22] ? new WorldmapEventIcon(f, "event", "s_worldmap_tooltip_shadowgate", 0, 0, 1) : null;
        c.SpecialNpcs = SpecialNpcsOf(packs);
        c.TicketCount = tag => tag == CashCall.AirTaxiTag ? 3 : tag == CashCall.AdvancedAirTaxiTag ? 2 : 0;
    }

    static Worldmap Signs() => Icons(BossFields().SelectMany(b => new[] { 3, 1, 2 }.Select(ch => Rec(b.Npc, (int)b.Field, ch))).ToList(), null, Ranks());
    static List<WorldmapRanking> Ranks() => table.WorldTiles(102).Take(12).Select((t, i) => new WorldmapRanking((int)t.FieldId, i, (ushort)(2 + i % 3))).ToList();

    static (Atlas Movie, Atlas Window) Both(Action<WorldMapController> setup = null)
    {
        Packs();
        setup ??= Travelled;
        return (Atlas.Open(false, setup), Atlas.Open(true, setup));
    }

    static void Same(List<string> movie, List<string> window, string what)
    {
        var lost = movie.Except(window).ToList();
        var more = window.Except(movie).ToList();
        Assert.That(lost.Count + more.Count, Is.Zero, $"{what}: {lost.Count} of {movie.Count} only in the movie, {more.Count} of {window.Count} only in the window\nmovie\n  "
            + string.Join("\n  ", lost.Take(6)) + "\nwindow\n  " + string.Join("\n  ", more.Take(6)));
        Assert.That(movie, Is.Not.Empty, what);
    }

    [Test]
    [GameData]
    public void TheWindowsFieldsAndMarksStandWhereTheMoviesDo()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        foreach (int world in table.Worlds.Keys)
        {
            foreach (var a in new[] { movie, window }) { a.C.OnCallback("onChangeWorld", new object[] { world }); a.C.OnWorldmap(Signs()); a.Drain(); }
            Same(movie.Fields(), window.Fields(), "world " + world);
            Assert.That(window.View(), Is.EqualTo(movie.View()), "the place it opens at in " + world);
        }
        foreach (var a in new[] { movie, window }) { a.C.OnCallback("onChangeWorld", new object[] { 102 }); a.Drain(); }
        for (int mode = 1; mode < WorldMapState.Modes; mode++)
        {
            foreach (var a in new[] { movie, window }) { a.C.OnCallback("onRadioBtn", new object[] { mode }); if (mode == 1) a.C.OnWorldmap(new Worldmap(1, null, null, Ranks())); a.Drain(); }
            Same(movie.Fields(), window.Fields(), "radio button " + mode);
        }
    }

    /// <summary>Two texts from a little before the first letter they differ in.</summary>
    static string Apart(string what, string m, string w)
    {
        int at = 0;
        while (at < m.Length && at < w.Length && m[at] == w[at]) at++;
        string Part(string s) => (at > 30 ? ".." : "") + s[Math.Max(0, Math.Min(s.Length, at) - 30)..Math.Min(s.Length, at + 330)].Replace('\n', ' ');
        return $"{what}\n    movie  {Part(m)}\n    window {Part(w)}";
    }

    /// <summary>The mouse is in the bounds of the movie's sign of the own place, and more than its own size away from its corner.</summary>
    static bool RingUnder(Atlas movie)
    {
        bool Walk(AsDisplayObject d)
        {
            if (!d.IsVisible) return false;
            if (d.InstanceName == "m_mypcIcon" && d.GetBounds(null) is var b && b.Contains(movie.P.MouseX, movie.P.MouseY) && b.W > 40) return true;
            return d is AsContainer c && c.Children.Any(Walk);
        }
        return Walk(movie.Entity);
    }

    [Test]
    [GameData]
    public void TheWindowSaysWhatTheMovieSaysForTheSameMouse()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); a.Said.Clear(); }
        var bad = new List<string>();
        int signs = 0, rings = 0;
        void Step(string what, Action<Atlas> act)
        {
            act(movie); act(window);
            string m = movie.Take(), w = window.Take();
            // the movie's sign of the own place sends out rings that take the mouse far beside it; the window's takes it on the sign only
            if (w.Length == 0 && m.StartsWith("tooltip tooltip=WorldMapTooltip_MyName") && RingUnder(movie)) { rings++; return; }
            // the window explains what lies under a closed popup at once, the movie when the mouse moves again
            if (what.Contains("FilterOk") && w.IndexOf(" tooltip") is >= 0 and var more) w = w[..more];
            if (m != w) bad.Add(Apart(what, m, w) + $"\n    under the mouse {window.W.Hover} {window.W.FieldOf(window.W.Hover)?.Field} {window.W.FieldOf(window.W.Hover)?.Boss}");
        }
        void Lines(string what)
        {
            var (m, w) = (movie.Lines(), window.Lines());
            if (!m.SequenceEqual(w)) bad.Add($"{what}\n    movie  {string.Join(" | ", m.Except(w).Take(4))}\n    window {string.Join(" | ", w.Except(m).Take(4))}");
        }
        void ClickOn(WorldMapSpot part, int index = 0) =>
            Step($"click {part} {index}", a => { var b = window.W.Box(new(part, index)); a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); });

        // the map: what a place says, then what a click there does; the window lets a mark's own tooltip win where the movie's marks lie under each other the same way
        for (int x = 320; x < 1240; x += 83) for (int y = 250; y < 960; y += 71)
        {
            var (px, py) = (x, y);
            Step($"over {px},{py}", a => a.Hover(px, py));
        }
        for (int x = 320; x < 1240; x += 183) for (int y = 260; y < 960; y += 171)
        {
            var (px, py) = (x, y);
            // the movie's sign of the air taxi swallows a press; the window asks for the taxi (TheSignOfTheAirTaxiAsksForItOnce)
            var (mx, my) = window.W.View.MapPoint(px, py);
            if (window.W.FieldAt(px, py, out var mark) is { } under && mark == MapMark.None && WorldMapMarks.OnAirTaxi(under, (mx, my))) { signs++; continue; }
            Step($"click {px},{py}", a => a.Click(px, py));
            Lines($"the list after a click at {px},{py}");
        }
        Assert.That(signs, Is.LessThan(5), "most places are not a sign");
        Assert.That(rings, Is.LessThan(3), "nor a ring");
        Step("double click", a => { a.Move(700, 560); a.Pass(4); a.Press(4); a.Press(30); });
        for (int i = 1; i < WorldMapState.Modes; i++) ClickOn(WorldMapSpot.Mode, i);
        ClickOn(WorldMapSpot.Mode, 0);
        ClickOn(WorldMapSpot.Settings);
        foreach (int i in new[] { 0, 1, 1 }) ClickOn(WorldMapSpot.Filter, i);
        ClickOn(WorldMapSpot.FilterOk);
        foreach (var part in new[] { WorldMapSpot.Settings, WorldMapSpot.World, WorldMapSpot.Island, WorldMapSpot.Mode, WorldMapSpot.Locate, WorldMapSpot.Tickets, WorldMapSpot.SearchButton, WorldMapSpot.Close, WorldMapSpot.MissionToggle, WorldMapSpot.RewardSlot, WorldMapSpot.Attack })
            Step($"over {part}", a => { var b = window.W.Box(new(part)); if (b.Width > 0) a.Hover(b.X + b.Width / 2, b.Y + b.Height / 2); });
        ClickOn(WorldMapSpot.RewardNext);
        ClickOn(WorldMapSpot.RewardNext);
        ClickOn(WorldMapSpot.RewardPrev);
        ClickOn(WorldMapSpot.MissionToggle);
        Lines("the goals");
        ClickOn(WorldMapSpot.MissionToggle);
        Lines("the details");
        ClickOn(WorldMapSpot.Fortress);
        ClickOn(WorldMapSpot.Fortress);
        for (int i = 1; i < window.W.Islands; i++) ClickOn(WorldMapSpot.Island, i);
        ClickOn(WorldMapSpot.World);
        ClickOn(WorldMapSpot.Island, 0);
        Step("the world without a tab", a => { a.C.OnCallback("onChangeWorld", new object[] { 104 }); a.Drain(); a.Said.Clear(); });
        ClickOn(WorldMapSpot.World);

        Step("search", a => { a.C.SetPendingSearch("he"); a.Pass(20); a.Said.Clear(); });
        Lines("the finds");
        Step("the wheel over the list", a => { a.Move(1400, 500); for (int i = 0; i < 3; i++) a.P.Wheel(-1); a.Pass(20); });
        Lines("the finds three rows on");
        ClickOn(WorldMapSpot.Row, 6);
        Step("close", a => a.Click(WorldMapWindow.CloseX + 13, WorldMapWindow.CloseY + 13));
        Assert.That(window.P.RT.Errors, Is.Empty);
        Assert.That(bad, Is.Empty, bad.Count + " steps differ\n" + string.Join("\n", bad.Take(60)));
    }

    /// <summary>A client whose world map table has no field of the third island has no tab for it (its movie shows two).</summary>
    [Test]
    [GameData]
    public void AnIslandWithoutFieldsHasNoTab()
    {
        Packs();
        static int[] Tabs(Atlas a) => Enumerable.Range(0, a.W.Islands).Select(a.W.IslandWorld).ToArray();
        var all = Tabs(Atlas.Open(true, null));
        Assert.That(all, Does.Contain(105));
        var less = WorldMapTable.Load(packs, GameTables.Shared(packs, "en").MapName, id => meta.ParentFields.TryGetValue(id, out int p) ? p : null);
        less.Worlds.Remove(105);
        var a = Atlas.Open(true, c => c.Table = less);
        Assert.That(Tabs(a), Is.EqualTo(all.Where(w => w != 105)));
        Assert.That(a.W.ShownIsland, Is.Zero);
        var last = a.W.Box(new(WorldMapSpot.Island, all.Length - 1));
        Assert.That(a.W.HitTest(last.X + last.Width / 2, last.Y + last.Height / 2).Part, Is.Not.EqualTo(WorldMapSpot.Island), "nothing to press where it would be");
    }

    [Test]
    [GameData]
    public void TheWindowPansAndZoomsAsTheMovieDoes()
    {
        var (movie, window) = Both();
        void Step(string what, Action<Atlas> act)
        {
            act(movie); act(window);
            var (m, w) = (movie.View(), window.View());
            Assert.That((w.X, w.Y, w.Scale), Is.EqualTo((m.X, m.Y, m.Scale)).Using<(double X, double Y, double S)>((a, b) => Math.Abs(a.X - b.X) < 0.1 && Math.Abs(a.Y - b.Y) < 0.1 && Math.Abs(a.S - b.S) < 1e-6), what);
        }
        void Drag(Atlas a, double fx, double fy, double dx, double dy)
        {
            a.Move(fx, fy); a.P.MouseButton(true); a.Pass(1);
            for (int i = 1; i <= 10; i++) a.To(fx + dx * i / 10, fy + dy * i / 10);
            a.P.MouseButton(false); a.Pass(4);
        }
        Step("open", _ => { });
        Step("a drag", a => Drag(a, 900, 600, 60, 40));
        Step("a drag back", a => Drag(a, 700, 500, -180, -90));
        foreach (int notches in new[] { -1, -3, 2, -8, 5, 9 })
            Step($"{notches} notches", a => { a.Move(500, 700); for (int i = 0; i < Math.Abs(notches); i++) a.P.Wheel(Math.Sign(notches)); a.Pass(30); });
        // to each corner, where both stop
        foreach (var (dx, dy) in new[] { (900, 0), (-900, 0), (0, 600), (0, -600) })
            for (int i = 0; i < 6; i++) Step($"to the edge {dx},{dy} {i}", a => Drag(a, dx > 0 ? 300 : 1230, dy > 0 ? 250 : 960, dx, dy));
    }

    // ---- the taxi: one press is one question, one yes is one ride

    /// <summary>The window of a character with money in taxi mode, and the place of a station it can ride to from here.</summary>
    static (TaxiRig Rig, Atlas Map, WorldMapHit Station) AtAStation()
    {
        var rig = new TaxiRig();
        var a = Atlas.Open(true, c =>
        {
            Travelled(c);
            c.HasPlayer = () => true;
            c.CanEnterState = _ => true;
            c.StationNear = () => true;
            c.Mesos = () => rig.Mesos;
            c.ShowBox = rig.Boxes.Add;
            c.StartTaxiCall = rig.Started.Add;
            c.PlayerStateId = () => rig.Started.Count > 0 ? 0x25 : 0;
            c.RideeData = () => (true, 0, false);
            c.SendPacket = rig.Sent.Add;
            c.SystemNotice = rig.Notices.Add;
            c.FoundTaxis = meta.TaxiStations.Keys.Select(k => (uint)k).ToHashSet();
            MessageBoxData.CommonByKey = new Ms2.Formats.World.GameStrings(packs, "en").Common();
            c.SetTaxiMode(1);
        });
        rig.C = a.C;
        var (w, at) = (a.W, -1);
        for (int i = 0; i < w.Fields.Count && at < 0; i++) if (w.Fields[i].Has(MapMark.Taxi) && w.Fields[i].Taxi == "active" && w.Fields[i].Field != Tria && w.Fields[i].TaxiCost.Length > 0) at = i;
        Assert.That(at, Is.Not.Negative, "a station");
        return (rig, a, new(WorldMapSpot.Map, at, MapMark.Taxi));
    }

    static (double X, double Y) Bring(Atlas a, WorldMapHit h)
    {
        var f = a.W.FieldOf(h);
        var (place, area) = (WorldMapMarks.Place(f, h.Mark), WorldMapMarks.Area(f, h.Mark));
        var (mx, my) = (f.X + place.X + area.X + area.Width / 2, f.Y + place.Y + area.Y + area.Height / 2);
        a.W.View.Centre(mx, my);
        var at = a.W.View.WindowPoint(mx, my);
        if (h.Mark == MapMark.AirTaxi)
        {
            // it comes with the mouse on the field
            var on = a.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
            a.Move(on.X, on.Y); a.Pass(1); a.Move(at.X, at.Y); a.Pass(1);
        }
        Assert.That(a.W.HitTest(at.X, at.Y), Is.EqualTo(h), "nothing lies over the station's sign");
        return at;
    }

    [Test]
    [GameData]
    public void APressOnAStationAsksOnceAndYesRidesOnce()
    {
        var (rig, a, station) = AtAStation();
        var (x, y) = Bring(a, station);
        a.Click(x, y, 2);
        a.Press(30);
        Assert.That(rig.Boxes, Has.Count.EqualTo(1), "the second press of a double click asks nothing more");
        Assert.That((rig.Boxes[0].Type, rig.Boxes[0].Extra), Is.EqualTo((1, "onTaxi")), "a yes / no box with the fare");
        Assert.That((rig.Started.Count, rig.Sent.Count), Is.EqualTo((0, 0)), "nothing goes out before the answer");
        a.C.OnMessageBox(null, 1, "onTaxi");
        Assert.That((rig.Started.Count, rig.Sent.Count), Is.EqualTo((0, 0)), "no");
        a.Click(x, y);
        Assert.That(rig.Boxes, Has.Count.EqualTo(2), "asked again");
        a.C.OnMessageBox(null, 0, "onTaxi");
        Assert.That(rig.Started, Is.EqualTo(new[] { (int)a.W.FieldOf(station).Field }), "yes");
        a.C.OnMessageBox(null, 0, "onTaxi");
        Assert.That(rig.Started, Has.Count.EqualTo(1), "a second yes of the same moment");
        a.Pass(60);      // the window fades out first
        Assert.That(a.C.IsClosed, Is.True, "the map closes with the ride");
    }

    [Test]
    [GameData]
    public void ADragThatBeginsOnAStationAsksNothing()
    {
        var (rig, a, station) = AtAStation();
        var (x, y) = Bring(a, station);
        a.Move(x, y); a.P.MouseButton(true); a.Pass(1);
        a.To(x + 30, y); a.To(x, y);
        a.P.MouseButton(false); a.Pass(4);
        Assert.That(rig.Boxes, Is.Empty);
        Assert.That(a.Said.Where(s => s.StartsWith("on") && !s.StartsWith("onmouseclicktile(")), Is.Empty);
    }

    /// <summary>A stage smaller than the window: the interface at 150 and 200 % of a full HD screen, at 150 % of 2560x1440, and one that
    /// is too narrow alone. The window is whole on it, its parts take the mouse where they are drawn, and it comes back to its size.</summary>
    [GameData]
    [TestCase(1280, 720)]
    [TestCase(960, 540)]
    [TestCase(2560 / 1.5, 960)]
    [TestCase(1200, 1080)]
    [TestCase(1920, 1080)]
    public void ASmallStageHoldsTheWholeWindow(double width, double height)
    {
        void Whole(Atlas a, string when)
        {
            var (l, t) = a.Entity.LocalToGlobal(0, -10);
            var (r, b) = a.Entity.LocalToGlobal(WorldMapWindow.Width, WorldMapWindow.Height);
            Assert.That(l >= 0 && t >= 0 && r <= a.P.StageW && b <= a.P.StageH, Is.True, $"{when}: {l:F1},{t:F1} to {r:F1},{b:F1} on {a.P.StageW}x{a.P.StageH}");
        }
        void Size(Atlas a, double w, double h) { (double ow, double oh) = (a.P.StageW, a.P.StageH); (a.P.StageW, a.P.StageH) = (w, h); a.C.Resize(ow, oh, w, h); a.Pass(2); }

        var a = Atlas.Open(true, null, width: width, height: height);
        bool fits = width >= WorldMapWindow.Width + 8 && height >= WorldMapWindow.Height + 19;
        Assert.That(a.W.Fit, fits ? Is.EqualTo(1) : Is.LessThan(1));
        Whole(a, "opened");
        var (x, y, w, h) = a.W.Box(new WorldMapHit(WorldMapSpot.Settings));
        a.Hover(x + w / 2, y + h / 2); a.Pass(40);
        Assert.That(a.W.Hover.Part, Is.EqualTo(WorldMapSpot.Settings));

        a.Entity.x = a.Entity.y = 5000;
        a.C.Layout(width, height);
        if (!fits) Whole(a, "left at a corner");
        Size(a, 1920, 1080);
        Assert.That(a.W.Fit, Is.EqualTo(1));
        Whole(a, "on the larger stage");
        Size(a, 1280, 720);
        Whole(a, "on the smaller stage");
        a.Click(WorldMapWindow.CloseX + 14, WorldMapWindow.CloseY + 14);
        Assert.That(a.C.IsClosed, Is.True, "its close button is where it is drawn");
    }

    /// <summary>The map goes on with the mouse beside the window, and its cursor stays over whatever else lies there.</summary>
    [Test]
    [GameData]
    public void ADragGoesOnBesideTheWindowWithItsCursor()
    {
        Atlas a = Atlas.Open(true, Travelled), other = Atlas.Open(true, Travelled);
        Assert.That((a.H.Cursor, other.H.Cursor), Is.Not.EqualTo(((CursorDelegate)null, (CursorDelegate)null)));
        a.Move(700, 600);
        a.P.MouseButton(true); a.Pass(1);
        a.To(760, 620);
        Assert.That((a.W.View.Dragging, CursorDelegate.Current), Is.EqualTo((true, CursorDelegate.Move)));
        double x = a.W.View.X;
        a.P.MouseMove(-40, -30); a.Pass(1);
        Assert.That(a.W.View.Dragging, Is.True, "beside the window");
        Assert.That(a.W.View.X, Is.Not.EqualTo(x));
        other.Move(WorldMapWindow.TabX + 20, WorldMapWindow.TabY + 10); other.Move(700, 600);
        Assert.That(CursorDelegate.Current, Is.EqualTo(CursorDelegate.Move), "another window under the mouse");
        a.P.MouseButton(false); a.Pass(1);
        Assert.That((a.W.View.Dragging, CursorDelegate.Current), Is.EqualTo((false, CursorDelegate.Hand)));
        // a window that goes during a drag gives the cursor back
        a.Move(700, 600);
        a.P.MouseButton(true); a.Pass(1);
        a.To(760, 620);
        Assert.That(CursorDelegate.Current, Is.EqualTo(CursorDelegate.Move));
        a.Native.Reset();
        Assert.That((a.W.View.Dragging, CursorDelegate.Current), Is.EqualTo((false, CursorDelegate.Hand)));
    }

    /// <summary>Every kind of event tag, with words shorter and longer than its picture, on every size of field; one without words, or of a
    /// kind the movie has no picture of, lights its field only.</summary>
    [Test]
    [GameData]
    public void AnEventsTagStandsWhereTheMoviesDoes()
    {
        var a = Atlas.Open(false, Travelled);
        var tiles = table.WorldTiles(102);
        foreach (int size in new[] { 1, 2, 3, 4 })
            foreach (string kind in WorldMapMarks.EventLooks.Keys.Append("other"))
                foreach (string words in new[] { "S", "World Raid - Mushking and more", "" })
                {
                    var o = a.C.TileObject(tiles.First(t => t.Size == size));
                    (o["eventField"], o["eventIcon"], o["eventStr"], o["eventTagOffsetX"], o["eventTagOffsetY"], o["eventTagScale"]) = (1, kind, words, -20, 13, 1.3);
                    a.H.Invoke("clearMapTile"); a.H.Invoke("selectWorld", 102); a.H.Invoke("makeDisplayTile", 300); a.H.Invoke("setInitalRadioBtn", 0); a.H.Invoke("setVisibleRadioGroup", 0);
                    a.H.Invoke("precalculateSize", -30, 30, -80, 10); a.H.Invoke("createMap", o); a.H.Invoke("setVisibleRadioGroup", 1); a.H.Invoke("onTileComplete"); a.Pass(2);
                    AsDisplayObject tag = null;
                    void Walk(AsDisplayObject d) { if ((d.Class?.Name.ToString() ?? "").Contains("eventtag")) tag ??= d; if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Walk(k); }
                    Walk(a.Entity);
                    var f = MapField.Read(o);
                    Assert.That(f.EventLit, Is.True);
                    Assert.That(f.Event != null, Is.EqualTo(tag != null), $"{size} {kind} '{words}'");
                    if (tag == null) continue;
                    object inside = a.H.Get(tag, "instance"), field = a.H.Get(inside, "textField");
                    var (x, y, band) = WorldMapMarks.EventPlace(f, Rt.ToNumber(a.H.Get(field, "textWidth")));
                    Assert.That((x, y), Is.EqualTo((tag.x, tag.y)).Within(0.06), $"{size} {kind} '{words}'");
                    Assert.That(band, Is.EqualTo(Rt.ToNumber(a.H.Get(a.H.Get(inside, "bg"), "width"))).Within(0.06));
                    Assert.That(f.EventScale, Is.EqualTo(tag.scaleX).Within(1e-6));
                }
    }

    /// <summary>Which of a field's two pictures shows, and whether its event has a tag, for every mix of seen, goals and view of the goals.</summary>
    [Test]
    [GameData]
    public void AFieldHasThePictureTheMovieGivesIt()
    {
        var a = Atlas.Open(false, Travelled);
        var plain = table.WorldTiles(102).First(t => t.Size == 2);
        var wrong = new List<string>();
        foreach (int type in new[] { 0, 3 })
            foreach (bool ground in new[] { true, false })
                foreach (bool seen in new[] { true, false })
                    foreach (int done in new[] { -1, 0, 1, 3 })
                        foreach (bool goals in new[] { false, true })
                        {
                            if (type == 3 && done >= 0) continue;       // no cloud has goals
                            var o = a.C.TileObject(plain);
                            (o["tileType"], o["publicField"], o["sealed"], o["missionMode"]) = (type, ground, !seen, goals ? 1 : 0);
                            o["fieldMission"] = new Dictionary<string, object> { ["total"] = done < 0 ? 0u : 3u, ["clear"] = Math.Max(done, 0), ["tooltip"] = "x" };
                            (o["eventField"], o["eventIcon"], o["eventStr"], o["eventTagOffsetX"], o["eventTagOffsetY"], o["eventTagScale"]) = (1, "event", "x", 0, 0, 1.0);
                            a.H.Invoke("clearMapTile"); a.H.Invoke("selectWorld", 102); a.H.Invoke("makeDisplayTile", 300); a.H.Invoke("setInitalRadioBtn", 0); a.H.Invoke("setVisibleRadioGroup", 1);
                            a.H.Invoke("precalculateSize", -30, 30, -80, 10); a.H.Invoke("createMap", o); a.H.Invoke("setVisibleRadioGroup", 1); a.H.Invoke("onTileComplete"); a.Pass(12);
                            var shown = new List<string>();
                            bool tag = false;
                            void Walk(AsDisplayObject d)
                            {
                                if (!d.IsVisible) return;
                                if (d is AsBitmap { bitmapData.Source: string url } && url.Contains("worldmap", StringComparison.OrdinalIgnoreCase)) shown.Add(url[(url.LastIndexOf('/') + 1)..].ToLowerInvariant());
                                tag |= (d.Class?.Name.ToString() ?? "").Contains("eventtag");
                                if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Walk(k);
                            }
                            Walk(a.Entity);
                            var f = MapField.Read(o);
                            string mine = f.Image[(f.Image.LastIndexOf('/') + 1)..].ToLowerInvariant();
                            if (string.Join(" ", shown) != mine || tag != f.Has(MapMark.Event))
                                wrong.Add($"type {type} ground {ground} seen {seen} done {done} goals {goals}: movie '{string.Join(" ", shown)}' tag {tag}, window '{mine}' tag {f.Has(MapMark.Event)}");
                        }
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
    }

    /// <summary>The name of a field where players may fight is red and has a sign beside it, at the height of its first line.</summary>
    [Test]
    [GameData]
    public void AFieldForFightsIsNamedAsInTheMovie()
    {
        var (movie, window) = Both();
        var wrong = new List<string>();
        int fights = 0;
        foreach (var f in window.W.Fields.Where(f => f.ShowName && f.Name.Length > 0))
        {
            if (TileAndCell(movie.H, f.Field).Tile is not { } tile) continue;
            var name = (AsTextField)movie.H.Get(tile, "m_fieldName");
            uint color = f.Pvp ? WorldMapMarks.PvpName : 0xffffff;
            if (Rt.ToNumber(name.textColor) != color) wrong.Add($"{f.Name}: name {name.textColor:x} in the movie, {color:x} in the window");
            var sign = tile.Children.FirstOrDefault(c => c.Class?.Name.ToString() == "worldmapicon_pvp");
            if (sign != null != f.Pvp) wrong.Add($"{f.Name}: the movie {(sign == null ? "has no" : "has a")} sign");
            if (sign == null) continue;
            fights++;
            double x = name.x + name.width / 2 - name.textWidth / 2 - WorldMapMarks.PvpGap, y = WorldMapMarks.PvpY[f.Look];
            if (Math.Abs(sign.x - x) > 1.5 || Math.Abs(sign.y - y) > 0.5) wrong.Add($"{f.Name} (look {f.Look}): sign at {sign.x:0.0},{sign.y:0.0} in the movie, {x:0.0},{y:0.0} in the window");
        }
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        Assert.That(fights, Is.Positive);
    }

    /// <summary>Of two signs on one field the same one lies in front: a field's rank covers the banner of its event.</summary>
    [Test]
    [GameData]
    public void TheSignsOfAFieldLieOverEachOtherAsInTheMovie()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window })
        {
            a.C.OnWorldmap(Signs());
            a.C.OnCallback("onRadioBtn", new object[] { 1 });
            a.C.OnWorldmap(new Worldmap(1, null, null, Ranks()));
            a.Drain();
        }
        var pairs = new HashSet<(MapMark Below, MapMark Above)>();
        foreach (var f in window.W.Fields)
        {
            if (TileAndCell(movie.H, f.Field).Tile is not { } tile) continue;
            var marks = tile.Children.Where(c => c.visible).Select(c => c.Class?.Name.ToString() == "UIWorldMapDialog_eventtag_event" ? MapMark.Event : Atlas.MarkOf(c.name)).Where(m => m != MapMark.None).ToList();
            for (int i = 0; i < marks.Count; i++)
                for (int k = i + 1; k < marks.Count; k++) pairs.Add((marks[i], marks[k]));
        }
        Assert.That(pairs, Does.Contain((MapMark.Event, MapMark.Ranking)));
        var wrong = pairs.Where(p => Array.IndexOf(WorldMapMarks.Drawn, p.Below) >= Array.IndexOf(WorldMapMarks.Drawn, p.Above)).ToList();
        Assert.That(wrong, Is.Empty, string.Join(", ", wrong));
    }

    /// <summary>The light an event puts on its field is there on the fields the movie lights and on no other: not on a picture nobody can
    /// go to, such as the pieces of the sea, which all carry the number of one field.</summary>
    [Test]
    [GameData]
    public void AnEventLightsTheFieldsTheMovieLights([Values] bool picture)
    {
        Packs();
        var tiles = table.WorldTiles(102).Where(t => t.Public).ToList();
        var (field, other) = (tiles[10], tiles.Skip(22).First(t => t.FieldId != tiles[10].FieldId));
        void Setup(WorldMapController c) => c.EventIcon = id => id == field.FieldId || id == other.FieldId ? new WorldmapEventIcon(id, "event", "", 0, 0, 1) : null;
        other.Public = !picture;
        try
        {
            var (movie, window) = (Atlas.Open(false, Setup), Atlas.Open(true, Setup));
            movie.Pass(12);
            int lit = 0, able = 0;
            void Walk(AsDisplayObject d)
            {
                if (d is AsMovieClip { TL.Labels: { } labels } m && labels.Any(l => l.Name == "selected")) { able++; if (m.IsVisible && m.currentLabel == "selected") lit++; }
                if (d is AsContainer c) foreach (var k in c.Children) Walk(k);
            }
            Walk(movie.Entity);
            Assert.That(able, Is.GreaterThan(20), "the movie's fields have a light");
            Assert.That(lit, Is.GreaterThan(0), "the movie lights the event's field");
            Assert.That(window.W.Fields.Count(f => f.EventLit), Is.EqualTo(lit), string.Join(", ", window.W.Fields.Where(f => f.EventLit).Select(f => f.Field)));
        }
        finally { other.Public = true; }
    }

    /// <summary>The tab that is lit and what a click asks for while the server's answer to the last click is still on its way.</summary>
    [Test]
    [GameData]
    public void AnIslandsTabIsLitBeforeTheAnswerAsTheMoviesIs()
    {
        var asked = new List<string>();
        var (movie, window) = Both(c => c.SendRequestWorldmap = (mode, radio, world) => asked.Add($"{mode},{radio},{world}"));
        var rows = new List<string>();
        string Lit(Atlas a)
        {
            if (a.W != null) return a.W.ShownIsland.ToString();
            var lit = new SortedSet<int>();
            void Walk(AsDisplayObject d)
            {
                if (!d.IsVisible) return;
                if (d is AsMovieClip && Rt.ToBoolean(a.H.Get(d, "selected")))
                {
                    var r = a.H.Invoke(d, "getBounds", a.Entity);
                    double x = Rt.ToNumber(a.H.Get(r, "x")) + Rt.ToNumber(a.H.Get(r, "width")) / 2, y = Rt.ToNumber(a.H.Get(r, "y")) + Rt.ToNumber(a.H.Get(r, "height")) / 2;
                    for (int i = 0; i < window.W.Islands; i++)
                        if (window.W.Box(new(WorldMapSpot.Island, i)) is var b && x > b.X && x < b.X + b.Width && y > b.Y && y < b.Y + b.Height) lit.Add(i);
                }
                if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Walk(k);
            }
            Walk(a.Entity);
            return lit.Count == 0 ? "-1" : string.Join("+", lit);
        }
        void Do(string what, Action<Atlas> act)
        {
            string Is(Atlas a) { asked.Clear(); act(a); return $"tab {Lit(a)}, asks [{string.Join(" ", asked)}]"; }
            var (m, w) = (Is(movie), Is(window));
            rows.Add($"{(m == w ? "  " : "! ")}{what}: movie {m} | window {w}");
        }
        void Click(WorldMapSpot part, int i = 0) => Do($"click {part} {i}", a => { var (x, y, w, h) = window.W.Box(new(part, i)); a.Click(x + w / 2, y + h / 2); });
        void Answer() => Do("the answer", a => { a.C.OnWorldmap(Signs()); a.Drain(); });
        Answer();
        Click(WorldMapSpot.Island, 1);
        Click(WorldMapSpot.Island, 1);
        Click(WorldMapSpot.Island, 0);
        Click(WorldMapSpot.Island, 1);
        Answer();
        Click(WorldMapSpot.Island, 1);
        Click(WorldMapSpot.World);
        Answer();
        Click(WorldMapSpot.Island, 0);
        Click(WorldMapSpot.World);
        Answer();
        TestContext.Out.WriteLine(string.Join("\n", rows));
        Assert.That(rows.Where(r => r[0] == '!'), Is.Empty);
        Assert.That(rows.Any(r => r.Contains("movie tab 1")), "the movie's tabs were found");
    }

    /// <summary>A line of the list explains itself when the movie has no room for all of it.</summary>
    [Test]
    [GameData]
    public void ALineTooWideForTheListExplainsItselfAsTheMoviesDoes()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        // the text's width as the movie measures it here, by the text
        var widths = new Dictionary<string, double>();
        void Measure(AsDisplayObject d)
        {
            if (d is AsTextField) widths[Rt.ToString(movie.H.Get(d, "text"))] = Rt.ToNumber(movie.H.Get(d, "textWidth"));
            if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Measure(k);
        }
        window.W.RowTextWidth = t => widths.GetValueOrDefault(t);
        var rows = new List<string>();
        for (int page = 0, seen = -1; page < 12 && window.W.List.First != seen; page++)
        {
            seen = window.W.List.First;
            Measure(movie.Entity);
            for (int i = 0; i < WorldMapWindow.ListHeight / WorldMapWindow.RowHeight && seen + i < window.W.Rows.Count; i++)
            {
                if (window.W.Rows[seen + i].Line != MapLine.Row) continue;
                string Explains(Atlas a)
                {
                    double x = WorldMapWindow.ListX + 100, y = WorldMapWindow.ListY + (i + 0.5) * WorldMapWindow.RowHeight;
                    a.Hover(x, y);
                    a.To(x + 1, y);
                    a.Pass(3);
                    return string.Join(" ", a.Said.Where(t => t.StartsWith("tooltip ")));
                }
                string text = window.W.Rows[seen + i].Text;
                var (m, w) = (Explains(movie), Explains(window));
                rows.Add($"{(m == w ? ' ' : '!')} {seen + i} '{text}' {widths.GetValueOrDefault(text)}: movie {m}, window {w}");
            }
            foreach (var a in new[] { movie, window }) { a.Move(WorldMapWindow.ListX + 100, WorldMapWindow.ListY + 100); a.P.Wheel(-20); a.Pass(20); }
        }
        TestContext.Out.WriteLine(string.Join("\n", rows));
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.Where(r => r[0] == '!'), Is.Empty);
        double wide = widths.Where(w => rows.Any(r => r.Contains($"'{w.Key}'"))).Max(w => w.Value);
        Assert.That(wide, Is.GreaterThan(338), "a line the test is about");
    }

    /// <summary>Which parts click under the button: the same ones as the movie's.</summary>
    [Test]
    [GameData]
    public void ThePartsClickAsTheMoviesDo()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        var heard = new List<string>();
        var rows = new List<string>();
        string Press(Atlas a, WorldMapHit h)
        {
            var (x, y, w, height) = window.W.Box(h);
            a.Move(x + w / 2, y + height / 2);
            a.Pass(20);
            heard.Clear();
            a.Press(30);
            return heard.Count + "";
        }
        int row = window.W.Rows.ToList().FindIndex(r => r.Line == MapLine.Row && r.Field != 0);
        foreach (var (spot, i) in new[] { (WorldMapSpot.World, 0), (WorldMapSpot.Island, 0), (WorldMapSpot.Island, 1), (WorldMapSpot.Island, 0), (WorldMapSpot.Tickets, 0), (WorldMapSpot.Locate, 0), (WorldMapSpot.Mode, 2),
            (WorldMapSpot.Mode, 0), (WorldMapSpot.Fortress, 0), (WorldMapSpot.Fortress, 0), (WorldMapSpot.SearchButton, 0), (WorldMapSpot.Search, 0), (WorldMapSpot.Row, row), (WorldMapSpot.MissionToggle, 0), (WorldMapSpot.RewardNext, 0),
            (WorldMapSpot.RewardPrev, 0), (WorldMapSpot.RewardTake, 0), (WorldMapSpot.MissionToggle, 0), (WorldMapSpot.Settings, 0), (WorldMapSpot.Filter, 0), (WorldMapSpot.Filter, 1), (WorldMapSpot.FilterOk, 0) })
        {
            var h = new WorldMapHit(spot, i);
            UiSound.Requested = (n, _) => { if (n == UiSound.ButtonClick) heard.Add(n); };   // parallel-ok: WorldMapTests is [NonParallelizable] (WorldMapTests.cs)
            try
            {
                var (m, w) = (Press(movie, h), Press(window, h));
                rows.Add($"{(m == w ? ' ' : '!')} {spot} {i}: movie {m}, window {w}");
            }
            finally { UiSound.Requested = null; }   // parallel-ok: WorldMapTests is [NonParallelizable] (WorldMapTests.cs)
        }
        TestContext.Out.WriteLine(string.Join("\n", rows));
        Assert.That(rows.Where(r => r[0] == '!'), Is.Empty);
    }

    static readonly System.Text.RegularExpressions.Regex StateName = new("^(selected_)?(up|over|down|release|disabled)$");

    /// <summary>How the parts that can be chosen look under a mouse that rests, presses, chooses, moves on, leaves and comes back.</summary>
    [Test]
    [GameData]
    public void AChosenPartLooksAsTheMoviesDoes()
    {
        var (movie, window) = Both();
        var rows = new List<string>();
        // the widest thing with such a state that stands in the part's place
        string Movies((double X, double Y, double Width, double Height) b)
        {
            var (best, wide) = ("none", 0.0);
            void Walk(AsDisplayObject d)
            {
                if (!d.IsVisible) return;
                if (d is AsMovieClip m && StateName.IsMatch(m.currentLabel ?? "") && movie.H.Invoke(d, "getBounds", movie.Entity) is { } r)
                {
                    double x = Rt.ToNumber(movie.H.Get(r, "x")), w = Rt.ToNumber(movie.H.Get(r, "width")), y = Rt.ToNumber(movie.H.Get(r, "y")) + Rt.ToNumber(movie.H.Get(r, "height")) / 2;
                    if (x > b.X - 12 && x < b.X + b.Width / 2 && x + w < b.X + b.Width + 12 && y > b.Y && y < b.Y + b.Height && w > wide) (best, wide) = (m.currentLabel == "release" ? "over" : m.currentLabel, w);
                }
                if (d is AsContainer c) foreach (var k in c.Children.ToArray()) Walk(k);
            }
            Walk(movie.Entity);
            return best;
        }
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        void Play(WorldMapSpot part, int i)
        {
            var h = new WorldMapHit(part, i);
            var b = window.W.Box(h);
            double x = b.X + b.Width / 2, y = b.Y + b.Height / 2;
            void Do(string what, Action<Atlas> act)
            {
                movie.Take(); window.Take();
                act(movie); act(window);
                var (told, tells) = (movie.Take(), window.Take());
                bool on = part switch { WorldMapSpot.Mode => window.W.Mode == i, WorldMapSpot.Island => window.W.ShownIsland == i, WorldMapSpot.Filter => window.W.Filter(i), WorldMapSpot.Row => window.W.ChosenRow == i, _ => false };
                bool can = part switch { WorldMapSpot.RewardPrev => window.W.HasPrev, WorldMapSpot.RewardNext => window.W.HasNext, _ => true };
                var (m, w) = ($"{Movies(b)} {told}", $"{window.W.StateOf(h, on, can)} {tells}");
                rows.Add($"{(m == w ? "  " : "! ")}{part} {i} {what}: movie {m} | window {w}");
            }
            Do("before", a => { a.Move(1690, 985); a.Pass(20); });
            Do("the mouse there and gone", a => { a.Move(x, y); a.Pass(20); a.Move(1690, 985); a.Pass(20); });
            Do("under the mouse", a => { a.Move(x, y); a.Pass(20); });
            Do("held", a => { a.P.MouseButton(true); a.Pass(5); });
            Do("held, the mouse beside", a => { a.Move(1690, 985); a.Pass(5); });
            Do("held, the mouse back", a => { a.Move(x, y); a.Pass(5); });
            Do("chosen", a => { a.P.MouseButton(false); a.Pass(30); });
            Do("the mouse moved on it", a => { a.To(x + 2, y); a.Pass(5); });
            Do("clicked again", a => a.Press(30));
            Do("clicked a third time", a => a.Press(30));
            Do("the mouse beside", a => { a.Move(1690, 985); a.Pass(5); });
            Do("the mouse back", a => { a.Move(x, y); a.Pass(5); });
        }
        Play(WorldMapSpot.Island, 0);
        Play(WorldMapSpot.Mode, 1);
        Play(WorldMapSpot.Mode, 0);
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        int line = window.W.Rows.ToList().FindIndex(r => r.Line == MapLine.Row && r.Field == 0), place = window.W.Rows.ToList().FindIndex(r => r.Line == MapLine.Row && r.Field != 0);
        Play(WorldMapSpot.Row, line);
        Play(WorldMapSpot.Row, place);
        Play(WorldMapSpot.Island, 1);
        Play(WorldMapSpot.Island, 0);
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        Play(WorldMapSpot.Island, 0);
        foreach (var a in new[] { movie, window }) { var (x, y, w, h) = window.W.Box(new(WorldMapSpot.Settings)); a.Click(x + w / 2, y + h / 2); }
        Play(WorldMapSpot.Filter, 0);
        // the plain buttons
        foreach (var part in new[] { WorldMapSpot.Settings, WorldMapSpot.RewardNext, WorldMapSpot.RewardPrev }) Play(part, 0);
        TestContext.Out.WriteLine(string.Join("\n", rows));
        Assert.That(rows.Count(r => r.Contains("movie none")), Is.Zero, "the movie's parts were found");
        Assert.That(rows.Where(r => r[0] == '!'), Is.Empty);
    }

    /// <summary>The button that shows and hides the exploration plays its press to the end, let go early, left or come back to; only then
    /// it takes the look of the moment, and a new press starts anew: here as in the movie, which gains a tick with each move or click.</summary>
    [Test]
    [GameData]
    public void TheExplorationButtonPlaysItsPressToTheEnd()
    {
        var (movie, window) = Both();
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); a.Pass(120); }
        var hit = new WorldMapHit(WorldMapSpot.MissionToggle);
        var b = window.W.Box(hit);
        double x = b.X + b.Width / 2, y = b.Y + b.Height / 2;
        void All(Action<Atlas> act) { act(movie); act(window); }
        All(a => { a.Move(x, y); a.Pass(40); });
        AsMovieClip button = null;
        for (var d = movie.P.MouseTarget(movie.Entity.x + x, movie.Entity.y + y); d != null && button == null; d = d.Parent)
            if (d is AsMovieClip { totalFrames: > 10 } m && StateName.IsMatch(m.currentLabel ?? "")) button = m;
        Assert.That(button, Is.Not.Null, "the movie's button");
        // how long a press plays: a held one
        int press = 0;
        All(a => a.P.MouseButton(true));
        for (int i = 1, at = -1; i <= 80; i++) { All(a => a.Pass(1)); if (button.currentFrame != at) (press, at) = (i, button.currentFrame); }
        All(a => a.P.MouseButton(false));
        Assert.That(press, Is.InRange(20, 60), "ticks a press plays");

        var (play, shown, last, since, wrong, tick, apart, most) = (new PressPlay(), "up", "", 0, new List<string>(), 0, 0, 0);
        void Begin(string state) { if (state != null && (state != shown || state == "down")) (shown, since) = (state, 0); }
        void Do(string what, int ticks, Action<Atlas> act)
        {
            for (int i = 0; i < ticks; i++, tick++)
            {
                if (i == 0) All(act); else All(a => a.Pass(1));
                string asked = window.W.StateOf(hit);
                if (asked != last) Begin(play.Ask(last = asked, shown == "down" && since < press));
                else if (++since == press && shown == "down") Begin(play.Ended());
                string movies = button.currentLabel == "release" ? "down" : button.currentLabel;
                if (movies != shown) wrong.Add($"{what}, tick {i}: movie {movies}, window {shown}");
                most = Math.Max(most, apart = movies != shown ? apart + 1 : 0);
            }
        }
        void Away(int ticks) => Do("away", ticks, a => a.To(400, 700));
        void On(int ticks) => Do("on it", ticks, a => a.To(x, y));
        void Down(int ticks) => Do("pressed", ticks, a => { a.P.MouseButton(true); a.Pass(1); });
        void Up(int ticks) => Do("let go", ticks, a => { a.P.MouseButton(false); a.Pass(1); });
        Away(80); On(40); Down(60); Up(60); Away(60);   // held long
        On(40); Down(5); Away(60); On(60); Up(60); Away(60);   // left while held, come back
        On(40); Down(5); Away(60); Up(60);   // left while held, let go beside it
        On(40); Down(5); Away(5); On(60); Up(60); Away(60);   // gone and back while it plays
        On(40); Down(4); Up(4); Away(60); On(40);   // a quick click, gone at once
        Down(4); Up(40); Away(60); On(5);   // a quick click, gone later
        Down(4); Up(4); Down(4); Up(60);   // two clicks
        TestContext.Out.WriteLine($"a press plays {press} ticks, {tick} looked at, not the same: {wrong.Count}");
        Assert.That(most, Is.LessThan(4), string.Join("\n", wrong));
    }

    /// <summary>The fields of the island in the sky throw a shadow where the movie's do; the clouds round it throw none.</summary>
    [Test]
    [GameData]
    public void OnlyFieldsThrowAShadowNoClouds()
    {
        static List<string> Movies(Atlas a)
        {
            var layer = (AsContainer)Layer(a.H, "m_shadow");
            return Enumerable.Range(0, layer.numChildren).Select(i => (AsDisplayObject)layer.getChildAt(i))
                .Where(o => o.Class?.Name.ToString().Contains("Shadow_tile") == true).Select(o => $"{o.x:F0},{o.y:F0}").Order().ToList();
        }
        var (movie, native) = (Atlas.Open(false, null), Atlas.Open(true, null));
        int seen = 0;
        for (int i = 0; i < native.W.Islands; i++)
        {
            var b = native.W.Box(new(WorldMapSpot.Island, i));
            foreach (var a in new[] { movie, native }) { a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); a.Drain(); }
            var shadows = native.W.Fields.Where(f => f.Throws).Select(f => $"{f.X:F0},{f.Y:F0}").Order().ToList();
            Assert.That(shadows, Is.EqualTo(Movies(movie)), "island " + i);
            seen += shadows.Count;
            if (shadows.Count > 0) Assert.That(native.W.Fields.Any(f => f.Cloud), "there are clouds beside them");
        }
        Assert.That(seen, Is.Positive);
    }

    /// <summary>The signs on the map that are buttons in the movie light up, go down and rest here at the same moments; the others stay
    /// as they are in both.</summary>
    [Test]
    [GameData]
    public void TheSignsOnTheMapAnswerTheMouseAsTheMoviesDo()
    {
        var (movie, window) = (Atlas.Open(false, Travelled), Atlas.Open(true, Travelled));
        foreach (var a in new[] { movie, window }) { a.C.OnWorldmap(Signs()); a.Drain(); }
        var rows = new List<string>();
        var seen = new HashSet<string>();
        // the state of the button in a sign, "up" for one that has none
        static string State(AsDisplayObject d) => d is AsMovieClip m && StateName.IsMatch(m.currentLabel ?? "") ? m.currentLabel == "release" ? "over" : m.currentLabel
            : d is AsContainer c ? c.Children.Where(k => k.visible).Select(State).FirstOrDefault(s => s != "up") ?? "up" : "up";
        foreach (var f in window.W.Fields.Where(f => !f.Scenery))
        {
            if (TileAndCell(movie.H, f.Field).Tile is not { } tile) continue;
            foreach (var mark in WorldMapMarks.Drawn.Where(f.Has))
            {
                string kind = $"{(f.Flies ? "flying " : "")}{mark}";
                if (mark is MapMark.Self or MapMark.Taxi || seen.Contains(kind)) continue;
                if (tile.Children.FirstOrDefault(c => c.InstanceName != null && Atlas.MarkOf(c.InstanceName) == mark) is not { visible: true } sign) continue;
                var b = sign.GetBounds(null);
                bool Mine(double x, double y)
                {
                    for (var t = movie.P.MouseTarget(x, y) as AsDisplayObject; t != null; t = t.Parent) if (t == sign) return true;
                    return false;
                }
                var (x, y) = (b.X + b.W / 2, b.Y + b.H / 2);
                if (!Mine(x, y)) continue;
                void Do(string what, Action<Atlas> act)
                {
                    act(movie); act(window);
                    var h = window.W.Hover;
                    var (m, w) = (State(sign), h.Mark == mark && WorldMapMarks.Answers(f, mark) ? window.W.StateOf(h) : "up");
                    rows.Add($"{(m == w ? "  " : "! ")}{kind} of {f.Field} {what}: movie {m} | window {w}");
                }
                void Go(Atlas a, double tx, double ty) { a.P.MouseMove(tx - 1, ty); a.Pass(1); a.P.MouseMove(tx, ty); a.Pass(20); }
                Do("before", a => Go(a, 1690, 985));
                Do("under the mouse", a => Go(a, x, y));
                if (window.W.Hover.Mark != mark) { rows.RemoveRange(rows.Count - 2, 2); continue; }   // another sign lies over it here
                seen.Add(kind);
                Do("held", a => { a.P.MouseButton(true); a.Pass(20); });
                Do("held, the mouse beside", a => Go(a, 1690, 985));
                Do("let go there", a => { a.P.MouseButton(false); a.Pass(30); });
            }
        }
        TestContext.Out.WriteLine(string.Join("\n", rows));
        Assert.That(seen, Does.Contain("Dungeon"));
        Assert.That(rows.Where(r => r[0] == '!'), Is.Empty);
    }

    /// <summary>With the button held the parts of the window's upper edge explain themselves as in the movie: the ticket count is only a
    /// text and goes on with it, the button beside the map does not.</summary>
    [Test]
    [GameData]
    public void PartsExplainThemselvesWithAHeldButtonAsTheMoviesDo()
    {
        var (movie, window) = Both();
        (double, double) Middle(WorldMapSpot part) { var (x, y, w, h) = window.W.Box(new(part)); return (x + w / 2, y + h / 2); }
        var (tickets, locate) = (Middle(WorldMapSpot.Tickets), Middle(WorldMapSpot.Locate));
        List<string> Walk(Atlas a) => HeldTooltips.Walk(a.H, a.Entity, a.Pass, ("tickets", tickets, locate), ("locate", locate, tickets));
        var (told, tells) = (Walk(movie), Walk(window));
        TestContext.Out.WriteLine(string.Join("\n", told));
        Assert.That(told.Any(t => t.Contains("tickets, pressed: 4")), "the movie's count explains itself with the button held");
        Assert.That(tells, Is.EqualTo(told));
    }

    /// <summary>The tooltips of the settings' check boxes stand where the movie's do.</summary>
    [Test]
    [GameData]
    public void TheFiltersExplainThemselvesBesideTheMoviesPlace()
    {
        var (movie, window) = Both();
        var gear = window.W.Box(new(WorldMapSpot.Settings));
        foreach (var a in new[] { movie, window }) { a.Click(gear.X + gear.Width / 2, gear.Y + gear.Height / 2); a.Pass(30); a.Take(); }
        for (int i = 0; i < 2; i++)
        {
            var b = window.W.Box(new(WorldMapSpot.Filter, i));
            string Tips(Atlas a) { a.Hover(b.X + 60, b.Y + b.Height / 2); a.Pass(40); return a.Take(); }
            var (told, tells) = (Tips(movie), Tips(window));
            Assert.That(told, Does.Contain("tooltip "), "the movie explains filter " + i);
            Assert.That(tells, Is.EqualTo(told), "filter " + i);
            // drawn, it stands over the box and the words that show, as wide as they are
            window.W.PlaceFilter(i, 123.4);
            Assert.That(Tips(window), Does.Match($" at {Math.Round(window.Entity.x + WorldMapWindow.CheckX * window.Entity.scaleX)},\\d+,123,"), "filter " + i + ", drawn");
        }
    }

    /// <summary>What stands in the search field and whether it has the focus, after each thing the player does with it.</summary>
    [Test]
    [GameData]
    public void TheSearchFieldKeepsItsWordsAsTheMoviesDoes()
    {
        var (movie, window) = Both();
        var rows = new List<string>();
        void Do(string what, Action<Atlas> act)
        {
            string Is(Atlas a)
            {
                act(a);
                a.Pass(10);
                if (a.W != null) return $"'{a.W.SearchText}'{(a.W.SearchFocused ? " focused" : "")}";
                object field = a.H.Child("m_fieldSearch");
                return $"'{Rt.ToString(a.H.Get(field, "text"))}'{(Rt.ToBoolean(a.H.Get(field, "focused")) ? " focused" : "")}";
            }
            string m = Is(movie), w = Is(window);
            rows.Add($"{(m == w ? "   " : "** ")}{what}: movie {m}, window {w}");
        }
        void Click(string what, WorldMapHit at)
        {
            var b = window.W.Box(at);
            Do(what, a => a.Click(b.X + Math.Min(b.Width / 2, 60), b.Y + b.Height / 2));
        }
        void Key(string what, uint code) => Do(what, a => { a.P.Key(code, code, true); a.Pass(1); a.P.Key(code, code, false); });
        void Type(string text) => Do("types " + text, a => a.P.TypeText(text));
        Do("opens", _ => { });
        Click("clicks the field", new(WorldMapSpot.Search));
        Type("he");
        Click("clicks the magnifier", new(WorldMapSpot.SearchButton));
        Click("clicks a row", new(WorldMapSpot.Row, 1));
        Click("clicks the field again", new(WorldMapSpot.Search));
        Type("m");
        Click("clicks the field it types in", new(WorldMapSpot.Search));
        Key("backspace", 8);
        Type("tri");
        Do("enter", a => a.C.EnterKey());
        // a click into the field right after this is not in the list: the movie's field then looks left and still takes the letters, the
        // window's has the focus and shows it
        Click("clicks a view", new(WorldMapSpot.Mode, 2));
        Click("clicks the field in the view", new(WorldMapSpot.Search));
        Type("y");
        Do("enter once more", a => a.C.EnterKey());
        Do("enter without the focus", a => a.C.EnterKey());
        Type("z");
        Do("clicks beside the map", a => a.Click(700, 700));
        Assert.That(rows.Where(r => r[0] == '*'), Is.Empty, "\n" + string.Join("\n", rows));
    }

    /// <summary>The same pictures as the movie's in each world, the goals shown there or shown already when it opens.</summary>
    [Test]
    [GameData]
    public void TheGoalsColourTheWorldsAsTheMovieDoes()
    {
        var (movie, window) = Both();
        var wrong = new List<string>();
        static string File(string url) => url[(url.LastIndexOfAny(new[] { '/', '\\' }) + 1)..].ToLowerInvariant();
        void Compare(string when)
        {
            var theirs = new List<string>();
            void Walk(AsDisplayObject d)
            {
                if (!d.IsVisible) return;
                if (d is AsBitmap { bitmapData.Source: string url } && url.Contains("map/worldmap", StringComparison.OrdinalIgnoreCase)) theirs.Add(File(url));
                if (d is AsContainer c) foreach (var k in c.Children) Walk(k);
            }
            Walk(movie.Entity);
            var ours = window.W.Fields.Where(f => f.Image.Length > 0).Select(f => (Name: File(f.Image), What: $"scenery {f.Scenery} cloud {f.Cloud} stars {f.StarsDone}/{f.Stars} sealed {f.Sealed}")).ToList();
            var left = theirs.ToList();
            foreach (var g in ours.Where(f => !left.Remove(f.Name)).GroupBy(f => f.What)) wrong.Add($"{when}: {g.Count()} of ours not in the movie: {g.Key} e.g. {g.First().Name}");
            foreach (string l in left.Take(4)) wrong.Add($"{when}: only in the movie: {l} ({left.Count})");
        }
        void Toggle() { var b = window.W.Box(new(WorldMapSpot.MissionToggle)); foreach (var a in new[] { movie, window }) { a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); a.Drain(); } }
        void World(int id) { foreach (var a in new[] { movie, window }) { a.C.OnCallback("onChangeWorld", new object[] { id }); a.Drain(); } }
        Compare("open");
        foreach (int id in new[] { 102, 103, 105, 104 })
        {
            World(id); Compare($"{id}");
            Toggle(); Compare($"{id} switched to its goals");
            World(id == 105 ? 102 : 105); Compare($"another world after {id} with the goals on");
            World(id); Compare($"{id} opened with the goals on");
            Toggle(); Compare($"{id} switched back");
        }
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
    }

    /// <summary>The clouds of a world sink and rise all together, as the movie's do.</summary>
    [Test]
    [GameData]
    public void TheCloudsFloatAsTheMoviesDo()
    {
        var a = Atlas.Open(false, Travelled);
        a.C.OnWorldmap(Signs()); a.Drain();
        a.C.OnCallback("onChangeWorld", new object[] { 105 }); a.Drain();
        var clouds = ((AsContainer)a.H.Get(a.Entity, "m_cloud")).Children.OfType<AsContainer>().First(c => c.Children.Count() > 3);
        Assert.That(clouds.Children.Count(), Is.EqualTo(a.C.Table.WorldTiles(105).Count(t => t.TileType == 3)));
        const int Round = WorldMapMarks.CloudDown + WorldMapMarks.CloudUp;
        var seen = new double[2 * Round];
        for (int i = 0; i < seen.Length; i++) { seen[i] = clouds.y; a.Pass(1); }
        // the frame in the middle of the frames that stand highest begins the round
        int top = Enumerable.Range(1, Round).MinBy(i => seen[i] + seen[i - 1] + seen[i + 1]);
        for (int i = 0; i < Round; i++) Assert.That(WorldMapMarks.CloudY(i), Is.EqualTo(seen[top + i]).Within(0.3), "frame " + i);
        Assert.That(clouds.x, Is.Zero);
    }

    /// <summary>The speed the player scrolls lists with is for the list: over the map a notch stays one step.</summary>
    [Test]
    [GameData]
    public void ANotchOverTheMapIsOneStepAtEveryScrollSpeed()
    {
        var a = Atlas.Open(true, Travelled);
        a.Move(700, 600);
        int step = a.W.View.Step;
        Assert.That(UiScrollPolicy.DispatchWheel(a.P, -1, 5), Is.EqualTo(1));
        Assert.That(a.W.View.Step, Is.EqualTo(step - 1));
        a.Pass(60);
        Assert.That(a.W.View.Gliding, Is.False);
        a.Move(WorldMapWindow.ListX + 60, WorldMapWindow.ListY + 60);
        Assert.That(UiScrollPolicy.DispatchWheel(a.P, -1, 5), Is.EqualTo(5), "the list");
    }

    /// <summary>The map moves with the mouse held, glides after a notch, flies its birds and rests, all without a byte for the collector.</summary>
    [Test]
    [GameData]
    public void ADragAZoomAndARestAllocateNothing()
    {
        var a = Atlas.Open(true, Travelled);
        var w = a.W;
        long Bytes(int times, Action<int> act)
        {
            for (int i = 0; i < 40; i++) act(i);
            // the run goes on from where it was (the mouse, the zoom, the clock): cut into 5 parts of the same calls, not run again
            return Alloc.LeastOfParts(5, k => { for (int i = k * times / 5; i < (k + 1) * times / 5; i++) act(i); });
        }
        w.MouseMove(700, 600); w.MouseDown(700, 600);
        long drag = Bytes(400, i => { w.MouseMove(700 + i % 80 * 2, 600 + i % 50); w.TakeDirty(); w.Advance(1 / 60.0); });
        Assert.That(w.View.Dragging, Is.True);
        w.MouseUp(700, 600, false);
        long zoom = Bytes(400, i => { if (i % 20 == 0) w.Wheel(700, 600, i / 20 % 4 < 2 ? 1 : -1); w.Advance(1 / 60.0); w.TakeDirty(); });
        long rest = Bytes(600, _ => { a.Native.Advance(1 / 60.0); w.TakeDirty(); });
        Assert.That((drag, zoom, rest), Is.EqualTo((0L, 0L, 0L)), "bytes of 400 moves, 400 frames of zooming and 600 at rest");
    }

    /// <summary>Which picture each field shows, in the details and among the goals, against the pictures the movie loads.</summary>
    [Test]
    [GameData]
    public void TheFieldsShowTheMoviesPicturesAmongTheGoalsToo()
    {
        Packs();
        var fields = table.WorldTiles(102).Select(t => t.FieldId).ToArray();
        var (movie, window) = Both(c =>
        {
            Travelled(c);
            dynamic rig = c.MissionState;
            // of three fields one has no goal done, one its first, one all
            for (int i = 0; i < fields.Length; i++)
                foreach (int id in c.Missions.QuestIds((int)fields[i]).Take(i % 3 == 2 ? int.MaxValue : i % 3)) rig.Start(id, true);
        });
        string Plain(string url) => url[(url.LastIndexOf('/') + 1)..].ToLowerInvariant();
        List<string> Movies()
        {
            var urls = new List<string>();
            void Walk(AsDisplayObject d)
            {
                if (!d.IsVisible) return;
                if (d is AsBitmap { bitmapData.Source: string url } && url.Contains("worldmap", StringComparison.OrdinalIgnoreCase)) urls.Add(Plain(url));
                if (d is AsContainer k) foreach (var q in k.Children) Walk(q);
            }
            Walk(movie.Entity);
            return urls.Order().ToList();
        }
        List<string> Windows() => window.W.Fields.Concat(window.W.Flying).Where(f => f.Image.Length > 0).Select(f => Plain(f.Image)).Order().ToList();
        var details = Movies();
        Assert.That(Windows(), Is.EqualTo(details), "the details");
        var b = window.W.Box(new(WorldMapSpot.MissionToggle));
        foreach (var a in new[] { movie, window }) { a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); a.Drain(); }
        var goals = Movies();
        Assert.That(goals, Is.Not.EqualTo(details));
        Assert.That(Windows(), Is.EqualTo(goals), "the goals");
        foreach (var a in new[] { movie, window }) { a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); a.Drain(); }
        Assert.That(Windows(), Is.EqualTo(details), "back to the details");
    }

    [Test]
    [GameData]
    public void TheSignOfTheAirTaxiAsksForItOnce()
    {
        var a = Atlas.Open(true, Travelled);
        int at = Enumerable.Range(0, a.W.Fields.Count).First(i => a.W.Fields[i] is { Scenery: false, Sealed: false } f && f.Field != Tria && f.Has(MapMark.AirTaxi));
        var (x, y) = Bring(a, new(WorldMapSpot.Map, at, MapMark.AirTaxi));
        a.Click(x, y);
        string ask = $"oncashtaxi({a.W.Fields[at].Field})";
        Assert.That(a.Said.Count(s => s == ask), Is.EqualTo(1));
        a.Said.Clear();
        a.Press(1); a.Press(4);
        Assert.That(a.Said.Count(s => s == ask), Is.LessThanOrEqualTo(2), "two presses are two presses, not a third for the double click");
    }

    /// <summary>The air taxi's sign grows under the mouse, also a held one, and its tooltip stands further off than those of the other
    /// signs. After a click it is small until the mouse comes to it anew; the tooltip stays.</summary>
    [Test]
    [GameData]
    public void TheAirTaxisSignActsAsTheMoviesDoes()
    {
        var (movie, window) = Both();
        var f = window.W.Fields.First(f => !f.Scenery && f.Has(MapMark.AirTaxi) && !f.Has(MapMark.Self) && window.W.View.WindowPoint(f.X + f.Width, f.Y + f.Height) is { Y: < 960 });
        var (on, p) = (window.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2), WorldMapMarks.Place(f, MapMark.AirTaxi));
        var sign = window.W.View.WindowPoint(f.X + p.X + 2, f.Y + p.Y + 1);
        string Movies() => Atlas.Find(TileAndCell(movie.H, (uint)f.Field).Tile, "m_cashtaxiIcon") is AsMovieClip { IsVisible: true } m ? m.currentLabel == "enabled" ? "small" : "grown" : "none";
        string Windows() => window.W.FieldOf(window.W.Hover) != f ? "none" : window.W.Hover.Mark == MapMark.AirTaxi && window.W.StateOf(window.W.Hover) != "up" ? "grown" : "small";
        List<string> Walk(Atlas a, Func<string> look)
        {
            var (rows, tips) = (new List<string>(), new List<string>());
            a.P.External = (what, args) =>
            {
                if (args.Length > 0 && args[0] is string call && call.EndsWith("ooltip"))
                    tips.Add(call + string.Concat(args.OfType<AsObject>().Take(1).SelectMany(o => new[] { "tooltip", "offsetX", "offsetY", "tooltipAlign" }.Select(n => $" {n}={a.H.Get(o, n)}"))));
                return null;
            };
            void Do(string what, Action act) { tips.Clear(); act(); a.Pass(30); rows.Add($"{what}: {look()} {string.Join(", ", tips.Distinct())}"); }
            Do("on the field", () => a.Move(on.X, on.Y));
            Do("on the sign", () => a.Move(sign.X, sign.Y));
            Do("held", () => a.P.MouseButton(true));
            Do("let go", () => a.P.MouseButton(false));
            Do("moved on it", () => a.To(sign.X + 1, sign.Y));
            Do("beside it", () => a.Move(on.X, on.Y));
            Do("back", () => a.Move(sign.X, sign.Y));
            return rows;
        }
        var wanted = Walk(movie, Movies);
        TestContext.Out.WriteLine(string.Join("\n", wanted));
        Assert.That(wanted[1], Does.Contain(": grown ").And.Contain("export_common_tooltip_tooltipText"));
        Assert.That(Walk(window, Windows), Is.EqualTo(wanted));
    }

    [Test]
    [GameData]
    public void APulledWindowStopsWhereTheMoviesDoes()
    {
        static (float, float, float, float) Of(Atlas a) => (a.C.WindowWidth(), a.C.WindowClampWidth(), a.C.WindowClampHeight(), a.C.WindowTitleBarHeight());
        Assert.That(Of(Atlas.Open(true, Travelled)), Is.EqualTo(Of(Atlas.Open(false, Travelled))));
    }

    static void Everywhere(Atlas movie, Atlas window, Action<Atlas> act) { act(movie); act(window); }
    static string Calls(Atlas a) => string.Join(" ", a.Said.Where(s => s.StartsWith("on")));

    /// <summary>With the exploration's goals shown no field has the air taxi's sign: a click where it would be is one on the field, and a
    /// second one still calls the taxi.</summary>
    [Test]
    [GameData]
    public void TheGoalsViewHasNoAirTaxiSign()
    {
        var (movie, window) = Both();
        var b = window.W.Box(new(WorldMapSpot.MissionToggle));
        Everywhere(movie, window, a => { a.Click(b.X + b.Width / 2, b.Y + b.Height / 2); a.Drain(); });
        Assert.That(window.W.MissionMode, Is.True);
        var f = window.W.Fields.First(f => f.TakesAirTaxi && f.StarsShown && !f.Sealed && window.W.View.WindowPoint(f.X, f.Y) is { X: > 200 and < 1100, Y: > 200 and < 800 });
        var (on, p) = (window.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2), WorldMapMarks.Place(f, MapMark.AirTaxi));
        var sign = window.W.View.WindowPoint(f.X + p.X + 2, f.Y + p.Y + 1);
        string Walk(Atlas a, Func<bool> shows)
        {
            var rows = new List<string>();
            a.Move(on.X, on.Y); a.Pass(30);
            rows.Add($"over the field: sign {shows()}");
            a.Said.Clear(); a.Press(4); a.Press(60);
            rows.Add("two on the field: " + Calls(a));
            a.Move(sign.X, sign.Y); a.Pass(30);
            rows.Add($"over its place: sign {shows()}");
            a.Said.Clear(); a.Press(60);
            rows.Add("a click there: " + Calls(a));
            return string.Join("\n", rows);
        }
        string wanted = Walk(movie, () => Atlas.Find(TileAndCell(movie.H, (uint)f.Field).Tile, "m_cashtaxiIcon") is { IsVisible: true });
        TestContext.Out.WriteLine(wanted);
        Assert.That(wanted, Does.Contain("sign False").And.Contain("oncashtaxi(").And.Not.Contain("sign True"));
        Assert.That(Walk(window, () => f.Has(MapMark.AirTaxi)), Is.EqualTo(wanted));
    }

    /// <summary>The flag falls on a field each time it is chosen, also when it stands there already or came back to it, and not when only
    /// the mouse moves.</summary>
    [Test]
    [GameData]
    public void TheFlagFallsWithEveryChoice()
    {
        var (movie, window) = Both();
        var fields = window.W.Fields.Where(f => !f.Scenery && !f.Flies && !f.Sealed && !f.Has(MapMark.Taxi) && !f.Has(MapMark.Boss) && !f.Has(MapMark.Portal)
            && window.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2) is { X: > 200 and < 1100, Y: > 200 and < 800 } at && window.W.HitTest(at.X, at.Y).Part == WorldMapSpot.Map
            && window.W.FieldAt(at.X, at.Y, out var mark) == f && mark == MapMark.None).Take(2).ToList();
        Assert.That(fields, Has.Count.EqualTo(2));
        AsMovieClip Flag(MapField f) => Atlas.Find(TileAndCell(movie.H, (uint)f.Field).Tile, "m_fieldSearch") as AsMovieClip;
        var finds = fields.ToDictionary(f => f, f => f.Finds);
        void Step(string what, Action<Atlas> act)
        {
            Everywhere(movie, window, act);
            foreach (var f in fields)
            {
                bool theirs = Flag(f) is { IsVisible: true } m && m.currentFrame < m.totalFrames, ours = f.Marked && f.Finds != finds[f];
                TestContext.Out.WriteLine($"{what} {f.Field}: movie {Flag(f)?.IsVisible} {Flag(f)?.currentFrame}, ours marked {f.Marked} {f.Finds - finds[f]}");
                Assert.That(ours, Is.EqualTo(theirs), $"{what}: the flag of {f.Field} falls");
                finds[f] = f.Finds;
            }
            Everywhere(movie, window, a => a.Pass(80));
        }
        Action<Atlas> Choose(MapField f) => a =>
        {
            var at = window.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
            a.Click(at.X, at.Y, 4);
        };
        Step("the first", Choose(fields[0]));
        Step("another", Choose(fields[1]));
        Assert.That(finds[fields[1]], Is.Positive, "the second field is reached");
        Step("the same again", Choose(fields[1]));
        Step("back", Choose(fields[0]));
        Step("the mouse away", a => { a.Move(1690, 985); a.Pass(4); });
        Step("another mode", a => { var r = window.W.Box(new(WorldMapSpot.Mode, 2)); a.Click(r.X + r.Width / 2, r.Y + r.Height / 2, 4); });
    }

    /// <summary>A pull that begins on a field chooses it when it ends, as long as the field goes along under the mouse; one that is faster
    /// than the map chooses nothing. No pull is the first click of two.</summary>
    [GameData]
    [TestCase(60, 0, 20)]
    [TestCase(150, 80, 40)]
    [TestCase(150, 80, 5)]
    [TestCase(400, 0, 2)]
    public void APullThatBeginsOnAFieldChoosesIt(int dx, int dy, int steps)
    {
        var (movie, window) = Both();
        var f = window.W.Fields.First(f => !f.Scenery && !f.Flies && window.W.View.WindowPoint(f.X, f.Y) is { X: > 420 and < 1000, Y: > 300 and < 800 });
        var on = window.W.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
        string Pull(Atlas a)
        {
            a.Move(on.X, on.Y); a.Pass(30); a.Said.Clear();
            a.P.MouseButton(true); a.Pass(2);
            for (int i = 1; i <= steps; i++) { a.To(on.X + (double)dx * i / steps, on.Y + (double)dy * i / steps); a.Pass(1); }
            string held = Calls(a); a.Said.Clear();
            a.P.MouseButton(false); a.Pass(4);
            return $"held [{held}] let go [{Calls(a)}]";
        }
        string wanted = Pull(movie);
        TestContext.Out.WriteLine(wanted);
        Assert.That(Pull(window), Is.EqualTo(wanted));
    }

    /// <summary>A field whose second goal needs a level the character lacks (only in a server's newer files): its star is dim and the list
    /// says the level, in both forms; at the level up both turn plain with the list open.</summary>
    [Test, GameData]
    public void AGoalWithALevelIsLockedOnTheMapUntilTheLevelIsReached()
    {
        var m = new FieldMissions("KR", _ => true) { CountFormat = "{0} ({1}/{2})", LevelFormat = "Level {0}+" };
        m.AddQuests(System.Xml.Linq.XDocument.Parse($@"<ms2><environment>
            <quest><basic questID=""9001"" questType=""4"" /><progressMap progressMap=""{Tria}"" /><condition type=""run"" value=""3"" /></quest>
            <quest><basic questID=""9002"" questType=""4"" /><require level=""46"" /><progressMap progressMap=""{Tria}"" /><condition type=""swim"" value=""1"" /></quest></environment></ms2>"));
        m.BuildIndex();
        m.AddDescriptions(System.Xml.Linq.XDocument.Parse(@"<ms2><quest questID=""9001"" manual=""Run"" count=""1"" /><quest questID=""9002"" manual=""Swim"" count=""1"" /></ms2>"));
        foreach (bool native in new[] { false, true })
        {
            var a = Atlas.Open(native, c => c.Missions = m);
            string Stars()
            {
                if (a.W != null) { var f = a.W.Fields.First(f => f.Stars > 0); return $"{f.Stars} {f.StarsOpen} {ChatPlainText.Read(f.StarsTip).Text}"; }
                var clip = ((AsContainer)a.H.Get(a.Entity, "m_iconmap")).Children.OfType<AsContainer>().Select(t => a.H.Get(t, "m_fieldMission") as AsContainer).First(s => s != null && Atlas.Find(s, "mission1") != null);
                return string.Join(" ", new[] { "mission1", "mission2" }.Select(n => Math.Round(Atlas.Find(clip, n).alpha, 2)));
            }
            Assert.That(a.C.OnCallback("onCllckFieldMission", new object[] { Tria, true }), Is.True);
            a.Pass(5);
            Assert.That(a.Lines(), Has.Some.Contains("[Level 46+] Swim (0/1)"), native ? "window" : "movie");
            Assert.That(a.Lines(), Has.None.Contains("<font").And.Some.Contains("Run (0/3)"));
            Assert.That(Stars(), Does.StartWith(native ? "2 1 " : "1 0.35"));
            a.C.OnChangeMyLevel(46);
            a.Pass(5);
            Assert.That(a.Lines(), Has.None.Contains("Level 46"), native ? "window" : "movie");
            Assert.That(a.Lines(), Has.Some.Contains("Swim (0/1)"));
            Assert.That(Stars(), Does.StartWith(native ? "2 2 " : "1 1"));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// <c>--part quests</c> (<c>quests-right</c>, <c>quests-left</c>: one hand's): the quests and the party as one panel in a phone's corner. For both hands, parties of none to ten, the
/// strip, the open list, a mission and a vote: the panel stays in its room, off the controls and the other parts, every area for a
/// finger is at least 7 mm and does what it is for; the choice is kept; and with the option off, or a key pressed, both parts are
/// exactly at home. Prints the measured places in window pixels and millimetres.
/// </summary>
public partial class TouchHudDriver
{
    CompactPanel Panel => (CompactPanel)Get("compactPanel");
    Rect2 Filled => (Rect2)typeof(HudScene).GetProperty("CompactBox", Private)!.GetValue(hud);
    QuestGuideController Guide => (QuestGuideController)Get("questGuideSide");
    PartyController Side => (PartyController)Get("party");
    MovieDialog QuestMovie => (MovieDialog)Get("questGuide");
    MovieDialog MemberMovie => (MovieDialog)Get("partyMovie");
    float Mm(float px) => px / layout.PxPerMm;

    static Rect2 Window(MovieDialog m, AsDisplayObject root, RectD r)
    {
        var (x0, y0) = root.LocalToGlobal(r.X, r.Y);
        var (x1, y1) = root.LocalToGlobal(r.X + r.W, r.Y + r.H);
        var t = m.View.GetGlobalTransformWithCanvas();
        var p = t * new Vector2((float)x0, (float)y0);
        return new Rect2(p, t * new Vector2((float)x1, (float)y1) - p).Abs();
    }
    Rect2 QuestTouch(object hit) => Window(QuestMovie, Guide.Part.Root, Guide.Part.TouchOf(hit));
    Rect2 MemberRow(string id) => Window(MemberMovie, Side.Part.Root, Side.Part.PlaceOf(Side.Part.RowOf(id)));
    static string Text(Rect2 r) => $"{r.Position.X:0.0},{r.Position.Y:0.0} {r.Size.X:0.0}x{r.Size.Y:0.0}";

    object OneQuest(uint id, string title, string goal, bool met = false, bool traced = false, string go = null)
    {
        var o = new List<(string, object)>
        {
            ("id", id), ("type", 1), ("repeat", 0), ("satisfied", 0), ("progress", 1), ("icon", id % 2 == 0 ? "epic" : "progress"), ("title", title),
            ("chapterName", "[Epic] Chapter 1"), ("questIndex", ""), ("acceptedDate", (double)id), ("forceRegistGuide", false),
            ("conditions", new List<object> { new Dictionary<string, object> { ["text"] = goal, ["satisfied"] = met ? 1 : 0 } }), ("navi", 0), ("tracing", traced ? 1 : 0),
        };
        if (go != null) o.Add(("gotoButton", new List<object> { go }));
        return Guide.Host.Obj(o.ToArray());
    }

    void GiveList(bool mission) => Guide.Frames.Build(mission ? Guide.Host.Obj(("conditions", new List<object>
        {
            new Dictionary<string, object> { ["text"] = "Defeat 30 monsters (30/30)", ["satisfied"] = 1 },
            new Dictionary<string, object> { ["text"] = "Find 3 hidden chests (1/3)", ["satisfied"] = 0 },
        }), ("toggle", 0)) : null, false,
        new List<object>
        {
            OneQuest(1, "Snails on the road", "Defeat Snails (3/10)", traced: true), OneQuest(2, "A quest with a much longer title than one line can hold", "Talk to somebody whose name and place are too long to stand in one line of this list"),
            OneQuest(3, "A letter", "Deliver the letter (0/1)", go: "gotoNpc"), OneQuest(4, "Mushrooms", "Gather mushrooms (2/5)"), OneQuest(5, "The old tower", "Reach the top (0/1)"),
        });

    int ownMap;

    /// <summary>A party of the player and others: the third is on another map, the fourth offline, the sixth nearly dead.</summary>
    void GiveMembers(int count, int leader = 0)
    {
        var book = (PartyBook)Get("partyBook");
        int here = book.Members.FirstOrDefault()?.User.MapId ?? 0;
        if (here != 0) ownMap = here;
        here = ownMap;
        var all = new List<PartyInfoMember>();
        int[] jobs = { 100, 500, 400, 200, 300, 600, 700, 800, 900, 1000 };
        for (int i = 0; i < count; i++)
            all.Add(new PartyInfoMember(i == 3, new PartyUser
            {
                AccountId = 102 + i, CharacterId = PartyFixture.SelfCharacterId + i, Name = "Member" + (i + 1), Level = (short)(20 + i), Job = jobs[i],
                Hp = i == 5 ? 150 : 1000 - i * 60, MaxHp = 1000, MapId = i == 2 ? 2000001 : here, Channel = 1,
            }));
        book.Apply(new PartyInfo(false, 1, PartyFixture.SelfCharacterId + leader, all, false, 0), PartyFixture.SelfCharacterId, false);
        Side?.RefreshAll();     // with nobody the window closes
    }

    /// <summary>What is on the screen of the panel: its two parts' shapes.</summary>
    List<(string Name, Rect2 Box)> PanelBoxes()
    {
        var all = new List<(string, Rect2)>();
        if (Side?.Part != null && MovieDialog.IsViewShown(MemberMovie) && OnScreen(MemberMovie, Side.Part.Root) is { Size: var a } m && a != Vector2.Zero) all.Add(("party", m));
        // the original tracker has no drawn part: its place is what is seen of it, its shapes reach further
        if (MovieDialog.IsViewShown(QuestMovie) && Guide.Part is { Root: var list } && OnScreen(QuestMovie, list) is { Size: var b } q && b != Vector2.Zero) all.Add(("quests", q));
        else if (Guide.Part == null && PlaceBox(TouchHudPart.Quests) is { Size.X: > 0f } movie) all.Add(("quests", movie));
        return all;
    }

    void CheckPanel(string when)
    {
        var now = Panel.Now;
        var corner = (Vector2)Get("compactAt");
        float scale = (float)typeof(HudScene).GetProperty("CompactUnit", Private)!.GetValue(hud);
        var room = new Rect2(corner, (float)CompactPanel.Width * scale, (float)Panel.Room * scale);
        var boxes = PanelBoxes();
        Say($"{when}: members {now.Members} in {now.Columns}, mission {now.Mission}, strip {now.Strip}, list {now.List}; room {Text(room)} ({Mm(room.Size.X):0.0} x {Mm(room.Size.Y):0.0} mm); {string.Join("; ", boxes.Select(b => b.Name + " " + Text(b.Box)))}");
        // one quest may need more height than there is: the list then lies over a button's edge and has the finger there
        bool over = now.List && Guide.Part.Rows.Count() == 1;
        foreach (var (name, box) in boxes)
        {
            bool reaches = over && name == "quests";
            // the list's page bar takes a finger 10 units above what is drawn, over the open ground
            float above = 1.5f + (name == "quests" && now.List ? 10f * scale : 0f);
            Check(box.Position.X >= room.Position.X - 1.5f && box.End.X <= room.End.X + 1.5f && box.Position.Y >= room.Position.Y - above && (reaches || box.End.Y <= room.End.Y + 1.5f),
                $"{when}: the {name} at {Text(box)} leaves the panel's room {Text(room)}");
            for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            {
                var middle = new Vector2(layout.X(b), layout.Y(b));
                if (!layout.Shown(b) || !Meets(box, middle, layout.Radius(b))) continue;
                var inner = box.Grow(-2f);
                var near = middle.Clamp(inner.Position, inner.End);
                Say($"{when}: the {name} meets {b}, {Mm(layout.Radius(b) - near.DistanceTo(middle)):0.0} mm deep");
                Check(reaches && OwnerAt(near) == TouchOwner.Ui, $"{when}: the {name} meets {b}, and a finger there is the {OwnerAt(near)}'s");
            }
        }
        if (boxes.Count == 2 && now.Members != CompactMembers.None) Check(!boxes[0].Box.Grow(-1f).Intersects(boxes[1].Box.Grow(-1f)), $"{when}: the party and the quests lie on each other");
        foreach (var (name, box) in boxes)
            foreach (var (own, at) in new[] { ("menu's icon", MenuBox), ("help", HelpBox) })
                if (at.Size.X > 0f) Check(!box.Grow(-1f).Intersects(at), $"{when}: the {name} and the {own} lie on each other");
        foreach (var part in Parts)
            if (part is not (TouchHudPart.Party or TouchHudPart.Quests or TouchHudPart.CastBar) && PartMovie(part) is { } m && MovieDialog.IsViewShown(m) && m != MemberMovie && m != QuestMovie
                && m.Host?.Entity is AsDisplayObject { EffectivelyVisible: true })
                foreach (var (name, box) in boxes)
                    if (MeetsShapes(m, box) is { } at) Check(false, $"{when}: the {name} and {part} lie on each other at {at.X:0},{at.Y:0}");
        // each area for a finger: big enough, inside the window, and the finger is the interface's there
        foreach (var (name, hit) in Guide.Part.Touches())
        {
            var r = QuestTouch(hit);
            Check(Mathf.Min(r.Size.X, r.Size.Y) >= LeastTouchMm * layout.PxPerMm - 1f || name == "quest", $"{when}: {name} is {Mm(r.Size.X):0.0} x {Mm(r.Size.Y):0.0} mm for a finger");
            Check(OwnerAt(r.GetCenter()) == TouchOwner.Ui, $"{when}: a finger on {name} at {r.GetCenter()} is the {OwnerAt(r.GetCenter())}'s");
        }
        if (now.Members != CompactMembers.None && Side?.Party.Members.Count > 0)
        {
            var at = MemberRow(PartyFixture.SelfCharacterId.ToString()).GetCenter();
            Check(OwnerAt(at) == TouchOwner.Ui, $"{when}: a finger on the first member is the {OwnerAt(at)}'s");
        }
    }

    /// <summary>A point of a box where another movie draws something.</summary>
    static Vector2? MeetsShapes(MovieDialog m, Rect2 box)
    {
        for (float x = box.Position.X + 4f; x < box.End.X; x += 12f)
            for (float y = box.Position.Y + 4f; y < box.End.Y; y += 12f)
            {
                var at = new Vector2(x, y);
                if (m.View.HitsShapesAt(at) && !(m.Host.Controller is MainPlayerInfoController && BesideTheName(m, at))) return at;
            }
        return null;
    }

    /// <summary>The member menu in both forms: the movie's, and the one for fingers, which a phone shows with the large windows on.</summary>
    IEnumerator<int> MemberMenu(string when, bool leader)
    {
        var kept = Settings.TouchWindows;
        foreach (bool own in new[] { false, true })
        {
            Settings.TouchWindows = own ? TouchOptions.Mode.On : TouchOptions.Mode.Off;     // this computer has no touch screen
            yield return Settle(300);
            for (var each = MemberMenu(own ? when + "-own" : when, leader, own); each.MoveNext();) yield return each.Current;
        }
        Settings.TouchWindows = kept;
        yield return Settle(300);
    }

    /// <summary>A finger on the last member who is online opens its menu, which has the party's two buttons; each does what its button does.</summary>
    IEnumerator<int> MemberMenu(string when, bool leader, bool own)
    {
        var boxes = new List<MessageBoxData>();
        int recalls = 0;
        var box = Side.ShowBox;
        void Recalled() => recalls++;
        Side.ShowBox = boxes.Add;
        Side.Recall += Recalled;
        string last = Side.Party.Members.Last(m => !m.Offline).CharacterId.ToString();
        if (Get("shotRecords") == null) Set("shotRecords", new BattleRecordManager { CharacterIdOf = _ => 0, NpcClassOf = _ => 6 });
        // the meter's entry shows it and, chosen again, puts it away: once is enough, a place for it is looked for in every menu
        var entries = new List<int> { PopupMenuController.SummonParty, PopupMenuController.CreateClub };
        if (!leader) entries.AddRange(new[] { PopupMenuController.PartyMeter, PopupMenuController.PartyMeter });
        foreach (int item in entries)
        {
            bool meter = item == PopupMenuController.PartyMeter, shown = MeterOpen("PartyDpsOpen");
            foreach (int f in Tap(MemberRow(last).GetCenter())) yield return f;
            for (int i = 0; i < 30 && Get("popupMenu") is not PopupMenuController { IsClosed: false }; i++) yield return 5;    // the first one loads its movie
            var menu = (PopupMenuController)Get("popupMenu");
            Check(menu is { IsClosed: false }, $"{when}: a tap on member {last} at {Text(MemberRow(last))} opens no menu (list {Panel.Now.List}, {tapMs} ms down, layer {Call("TouchLayerAt", GetViewport(), MemberRow(last).GetCenter())})");
            if (menu is not { IsClosed: false }) break;
            var movie = (MovieDialog)Get("popupMovie");
            string label = movie.Player.Translate(meter ? "$s_partydps_bottom_bar" : item == PopupMenuController.SummonParty ? "$s_party_recall_button" : "$s_party_createclub_button");
            var (drawn, mouse) = ((movie.View.Native as PhoneMenuCanvas)?.Window, (movie.View.Native as PlayerMenuCanvas)?.Window);
            Check(drawn != null == own, $"{when}: the menu is {(drawn != null ? "the one for fingers" : "the mouse's")}");
            drawn?.Settle();
            var line = drawn?.Popup.Find(PhoneMenuWindow.PartOf(item));
            int row = mouse?.Lines.ToList().FindIndex(l => l.Id == item && l.Label == label) ?? -1;
            var entry = drawn == null && mouse == null ? Texts((AsContainer)movie.Host.Entity).FirstOrDefault(t => t.text.Trim() == label && t.EffectivelyVisible) : null;
            bool there = line?.Label == label || row >= 0 || entry != null;
            bool wanted = item != PopupMenuController.CreateClub || leader;
            Check(there == wanted, $"{when}: the menu {(there ? "has" : "lacks")} \"{label}\"");
            if (!there) { menu.ClosePopup(); yield return 5; continue; }
            // the touch controls' points are the window's units, the phone's menu counts in pixels
            var r = line != null ? movie.View.GetGlobalTransformWithCanvas() * ((Node2D)movie.View.Native).Transform * new Rect2(line.Box.X, line.Box.Y, line.Box.W, line.Box.H)
                : row >= 0 ? movie.View.GetGlobalTransformWithCanvas() * new Rect2((float)(mouse.X + PlayerMenuWindow.LineX), (float)(mouse.Y + mouse.LineY(row)), (float)PlayerMenuWindow.LineWidth, (float)PlayerMenuWindow.LineHeight)
                : OnScreen(movie, entry);
            Check(new Rect2(Vector2.Zero, GetTree().Root.Size).Encloses(r), $"{when}: \"{label}\" is outside the window at {Text(r)}");
            Say($"{when}: \"{label}\" at {Text(r)}");
            if (item == PopupMenuController.SummonParty && Panel.Open) { Shot(when + "-menu"); yield return 1; }
            foreach (int f in Tap(r.GetCenter())) yield return f;
            yield return 5;
            if (meter) Check(MeterOpen("PartyDpsOpen") != shown, $"{when}: \"{label}\" leaves the meter {(shown ? "open" : "away")}");
            else Check(item == PopupMenuController.SummonParty ? recalls == 1 : boxes.Count == 1, $"{when}: \"{label}\" does nothing ({recalls} calls, {boxes.Count} boxes)");
            if (!menu.IsClosed) { menu.ClosePopup(); yield return 5; }
        }
        Side.ShowBox = box;
        Side.Recall -= Recalled;
    }

    bool MeterOpen(string which) => (bool)typeof(HudScene).GetProperty(which, Private)!.GetValue(hud);

    /// <summary>The party's meter and the chaos meter have one place: the party's shows while it is open, the other comes back after it.</summary>
    IEnumerator<int> MetersShareAPlace()
    {
        void ShowChaos(bool on)
        {
            if (GameOptions.Current.InterfaceOption is { } o) o.EnableChaosDamageMeter = on;
            Call("ShowChaosDps", on);
        }
        bool Seen(string movie) => Get(movie) is MovieDialog m && MovieDialog.IsViewShown(m);
        ShowChaos(true);
        yield return Settle(500);
        Check(MeterOpen("ChaosDpsOpen") && Seen("chaosDpsMovie"), "meters: the chaos meter does not show alone");
        Call("TogglePartyDps");
        yield return Settle(500);
        Check(MeterOpen("PartyDpsOpen") && Seen("partyDpsMovie"), "meters: the party's meter does not show over the chaos meter");
        Check(MeterOpen("ChaosDpsOpen") && !Seen("chaosDpsMovie"), "meters: both show in one place");
        Shot("quests-meters");
        yield return 1;
        HelpKeepsClearOfTheFight();
        Call("TogglePartyDps");
        yield return Settle(500);
        Check(!MeterOpen("PartyDpsOpen") && Seen("chaosDpsMovie"), "meters: the chaos meter does not come back");
        ShowChaos(false);
        yield return Settle(300);
    }

    /// <summary>The help of the first use is drawn under a meter and a fight's bars: of any size it has a place clear of them, or waits.</summary>
    void HelpKeepsClearOfTheFight()
    {
        var size = GetTree().Root.Size;
        var meter = (Rect2)Call("TouchPlaceBox", TouchHudPart.Meter);
        Check(meter.Size.X > 0f, "meters: the party's meter has no place");
        Clear("the meter", meter);
        var had = Get("fightBarsBox");
        var bars = new Rect2(size.X * .3f, size.Y * .14f, size.X * .4f, size.Y * .1f);
        Set("fightBarsBox", bars);
        Clear("the fight's bars", bars);
        Set("fightBarsBox", had);
        // a meter in the middle: the help stands right under it, not down at the bars and the notice buttons
        Places.Set(TouchHudPart.Meter, size.X * .4f, size.Y * .06f, size.X * .2f, size.Y * .2f);
        var middle = (Rect2)Call("TouchPlaceBox", TouchHudPart.Meter);
        Set("touchHelpAt", 0);
        var under = (Rect2)Call("TouchHelpPlace", new Vector2(size.X * .15f, size.Y * .1f));
        float below = under.Position.Y - middle.End.Y;
        Check(below >= 0f && below < size.Y * .05f, $"meters: the help at {under} is not right under the meter at {middle}");
        // the server's standing lines are drawn over the help too: one that hangs above its place leaves it there, and it goes below a second one
        Places.Set(TouchHudPart.Meter, 0f, size.Y * .9f, size.X * .1f, size.Y * .1f);
        var (first, second) = ((NoticeLine)Get("restartLine"), (NoticeLine)Get("ratesLine"));
        var (firstHad, secondHad) = (first.Drawn, second.Drawn);
        first.Drawn = second.Drawn = default;
        Set("touchHelpAt", 0);
        var alone = (Rect2)Call("TouchHelpPlace", new Vector2(size.X * .15f, size.Y * .1f));
        first.Drawn = new Rect2(alone.Position.X, alone.Position.Y - size.Y * .05f, alone.Size.X, size.Y * .04f);
        var one = (Rect2)Call("TouchHelpPlace", alone.Size);
        Check(one == alone, $"lines: the help moves from {alone} to {one} for a line above it at {first.Drawn}");
        second.Drawn = new Rect2(alone.GetCenter().X, alone.Position.Y + size.Y * .02f, size.X * .2f, size.Y * .05f);
        var two = (Rect2)Call("TouchHelpPlace", alone.Size);
        Check(two.Position.X == alone.Position.X && two.Position.Y >= second.Drawn.End.Y && two.Position.Y < second.Drawn.End.Y + size.Y * .05f,
            $"lines: the help at {two} is not right under the second line at {second.Drawn}");
        (first.Drawn, second.Drawn) = (firstHad, secondHad);
        Places.Set(TouchHudPart.Meter, size.X * .4f, size.Y * .06f, size.X * .2f, size.Y * .2f);
        // a box so wide that it reaches the chat's line stands beside it, at the same height; the room kept for the quests is no bar to that,
        // the quests in it are: then it stands under both
        var line = (Rect2)Call("TouchPlaceBox", TouchHudPart.ChatLine);
        var strip = (Rect2)Call("TouchPlaceBox", TouchHudPart.QuestStrip);
        var panel = (Vector2)Get("compactAt");
        Check(line.Size.X > 0f && strip.Size.X > 0f && Filled.Size.Y > 0f, $"meters: the chat's line {line}, the quests' room {strip} or the quests {Filled} have no place");
        Places.Set(TouchHudPart.ChatLine, size.X * .6f, under.Position.Y, size.X * .2f, size.Y * .05f);
        Places.Set(TouchHudPart.QuestStrip, 0f, under.Position.Y, size.X * .4f, size.Y * .3f);
        Set("compactAt", new Vector2(0f, under.Position.Y));
        var beside = (Rect2)Call("TouchHelpPlace", new Vector2(size.X * .3f, size.Y * .1f));
        Check(beside.Position.Y == under.Position.Y && Readable(beside), $"meters: the help at {beside} is not beside the chat's line");
        // the quests reach a little into that place: it moves under them and stays beside the line
        Set("compactAt", new Vector2(size.X * .2f, under.Position.Y + 4f - Filled.Size.Y));
        var pushed = (Rect2)Call("TouchHelpPlace", beside.Size);
        Check(pushed.Position.X == beside.Position.X && pushed.Position.Y >= Filled.End.Y && Readable(pushed), $"meters: the help at {pushed} is not beside the chat's line under the quests at {Filled}");
        Set("compactAt", new Vector2(size.X * .2f, under.Position.Y));
        var lower = (Rect2)Call("TouchHelpPlace", beside.Size);
        Check(lower.Position.Y >= Filled.End.Y && Readable(lower), $"meters: the help at {lower} is not under the chat's line and the quests at {Filled}");
        // no room beside the line but for a skill button's rim, and none under it: the rim, not the chat's line
        var skill = TouchButton.Slot1;
        for (var b = TouchButton.Slot1; b <= TouchButton.Slot8; b++)
            if (layout.Radius(b) > 0f && layout.Y(b) < layout.Y(skill)) skill = b;
        var (sx, sy, sr) = (layout.X(skill), layout.Y(skill), layout.Radius(skill));
        bool onRight = sx > size.X * .5f;
        float broad = Mathf.Ceil(2f * Mathf.Abs(sx - size.X * .5f)) + 8f;
        Places.Set(TouchHudPart.Meter, 0f, size.Y * .9f, size.X * .1f, size.Y * .1f);
        Set("compactAt", new Vector2(0f, size.Y));
        Places.Set(TouchHudPart.ChatLine, 0f, size.Y * .9f, 1f, 1f);
        float top = ((Rect2)Call("TouchHelpPlace", new Vector2(broad, 8f))).Position.Y;
        Places.Set(TouchHudPart.ChatLine, onRight ? sx : sx - size.X * .05f, top, size.X * .05f, sr);
        var rim = (Rect2)Call("TouchHelpPlace", new Vector2(broad, Mathf.Floor(sy - sr * .9f - top)));
        Check(rim.Position.Y == top && rim.End.Y > sy - sr && Readable(rim), $"meters: the help at {rim} is not beside the chat's line on the rim of {skill} at {sx},{sy} r {sr}");
        Set("compactAt", panel);
        Places.Set(TouchHudPart.QuestStrip, strip.Position.X, strip.Position.Y, strip.Size.X, strip.Size.Y);
        Places.Set(TouchHudPart.ChatLine, line.Position.X, line.Position.Y, line.Size.X, line.Size.Y);
        Places.Set(TouchHudPart.Meter, meter.Position.X, meter.Position.Y, meter.Size.X, meter.Size.Y);

        bool Readable(Rect2 help) => !help.Intersects((Rect2)Call("TouchPlaceBox", TouchHudPart.ChatLine)) && !help.Intersects(Filled);

        void Clear(string what, Rect2 box)
        {
            foreach (float wide in new[] { .3f, .6f, .95f })
                for (float high = .1f; high < .8f; high += .1f)
                {
                    var help = (Rect2)Call("TouchHelpPlace", new Vector2(size.X * wide, size.Y * high));
                    Check(!help.Intersects(box), $"meters: the help at {help} lies under {what} at {box}");
                }
        }
    }

    static IEnumerable<AsTextField> Texts(AsContainer c)
    {
        foreach (var k in c.Children)
        {
            if (k is AsTextField t) yield return t;
            if (k is AsContainer d) foreach (var x in Texts(d)) yield return x;
        }
    }

    /// <summary>The panel with what a tap on the compact controls opens: the menu and all buffs stand clear of it, the large map puts
    /// it away until it closes, and of the list and these only one is open.</summary>
    IEnumerator<int> OneAtATime(string hand)
    {
        if (!layout.IsCompact) yield break;
        GiveMembers(4);
        GiveList(mission: false);
        Panel.OpenList(false);
        yield return Settle();
        var at = (Vector2)Get("compactAt");
        bool strips = Panel.Now.Strip;      // the members may leave no room for it
        foreach (string open in new[] { "Menu", "Buffs", "Map" })
        {
            string when = $"{hand}-{open.ToLowerInvariant()}";
            Panel.OpenList(true);
            yield return Settle(400);
            var spot = open switch { "Menu" => MenuBox, "Map" => PlaceBox(TouchHudPart.Minimap), _ => PlaceBox(TouchHudPart.StatBar) };
            foreach (int f in Tap(spot.GetCenter())) yield return f;
            yield return Settle(600);
            Check(Open == open, $"{when}: a tap at {spot.GetCenter()} with the list open opens {Open}");
            Check(!Panel.Open, $"{when}: the list stays open");
            if (open == "Map") Check(PanelBoxes().Count == 0, $"{when}: the panel shows on the large map");
            else CheckPanel(when);
            Shot(when);
            yield return 1;
            if (open == "Map") SetOpen("None");
            else if (Guide.Part.Strip is { } strip) foreach (int f in Tap(QuestTouch(strip).GetCenter())) yield return f;
            else { Check(!strips, $"{when}: no strip to tap"); SetOpen("None"); }
            yield return Settle(600);
            Check(Open == "None", $"{when}: the list opens beside it");
            Check(Panel.Open == (open != "Map" && strips) && PanelBoxes().Count == (strips ? 2 : 1), $"{when}: the panel does not come back, or its list is wrong ({Panel.Open}, {PanelBoxes().Count} parts)");
            Panel.OpenList(false);
            yield return Settle(300);
            Check((Vector2)Get("compactAt") == at, $"{when}: the panel moved from {at} to {Get("compactAt")}");
        }
    }

    /// <summary>The phone's chat window and the quest list: opening one closes the other. Beside the open window the strip is away and
    /// the members are bars that stay clear of it; when it closes the panel stands as before.</summary>
    IEnumerator<int> ChatOrList(string hand)
    {
        string when = hand + "-chat";
        if (Get("phoneChat") is not PhoneChat chat) { Check(false, $"{when}: the chat has no phone form"); yield break; }
        GiveMembers(4);
        GiveList(mission: false);
        Panel.OpenList(true);
        yield return Settle(400);
        bool listed = Panel.Open;
        Check(!chat.IsOpen, $"{when}: the chat is open from the start");
        chat.Open();
        yield return Settle(600);
        Check(chat.IsOpen && !Panel.Open, $"{when}: the chat {(chat.IsOpen ? "is open" : "did not open")}, the list {(Panel.Open ? "stays open" : "is closed")}");
        Check(!Panel.Now.Strip && !Panel.Now.List && Panel.Now.Mission == CompactMission.None && Panel.Now.Members == CompactMembers.Bars, $"{when}: beside the chat the panel shows {Panel.Now}");
        var at = ((MovieDialog)Get("groupMessenger")).View.GetGlobalTransformWithCanvas();
        var r = chat.WindowRect;
        var from = at * new Vector2((float)r.X, (float)r.Y);
        var window = new Rect2(from, at * new Vector2((float)(r.X + r.W), (float)(r.Y + r.H)) - from);
        var boxes = PanelBoxes();
        Say($"{when}: the chat window {Text(window)}; {string.Join("; ", boxes.Select(b => b.Name + " " + Text(b.Box)))}");
        Check(boxes.Count == 1 && boxes[0].Name == "party", $"{when}: beside the chat {boxes.Count} parts show");
        foreach (var (name, box) in boxes) Check(!box.Grow(-1f).Intersects(window), $"{when}: the {name} at {Text(box)} is under the chat window {Text(window)}");
        Shot(when);
        yield return 1;
        Panel.OpenList(true);
        yield return Settle(600);
        Check(!chat.IsOpen && Panel.Open == listed, $"{when}: opening the list leaves the chat {(chat.IsOpen ? "open" : "closed")}, the list is {(Panel.Open ? "open" : "closed")}");
        Panel.OpenList(false);
        yield return Settle(300);
        string before = $"{Get("compactAt")} {Panel.Now}";
        chat.Open();
        yield return Settle(600);
        chat.Close();
        yield return Settle(600);
        Check($"{Get("compactAt")} {Panel.Now}" == before, $"{when}: after the chat the panel is {Get("compactAt")} {Panel.Now}, before {before}");
    }

    /// <summary>What shows of the world's own canvases under the HUD: name tags, balloons.</summary>
    List<CanvasLayer> WorldLayers() => GetTree().Root.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>()
        .Where(l => l.Visible && l.Layer < UiCanvasOrder.Touch).ToList();

    /// <summary>An NPC's side talk covers the strip while it speaks. Afterwards the panel stands as before, to the pixel, and takes a tap.</summary>
    IEnumerator<int> SideTalkLeavesTheStrip(string hand)
    {
        string when = hand + "-sidetalk";
        GiveMembers(4);
        GiveList(mission: false);
        Panel.OpenList(false);
        yield return Settle(6000);      // no news is left on the strip
        if (Guide.Part.Strip == null) yield break;
        string Now() => $"{Get("compactAt")} {Panel.Now} {string.Join("; ", PanelBoxes().Select(b => b.Name + " " + Text(b.Box)))}";
        var area = PanelBoxes().Select(b => b.Box).Aggregate((a, b) => a.Merge(b));
        Image Picture() => DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture().GetImage().GetRegion((Rect2I)area);
        MovieDialog Movie() => Get("sidePopupMovie") is MovieDialog m && IsInstanceValid(m) && !m.Released && m.Host?.Entity != null ? m : null;
        bool Covers() => Movie() is { } m && MovieDialog.IsViewShown(m) && MeetsShapes(m, area) != null;
        string before = Now();
        // the panel lets the world through, and that moves when it likes: the pictures are taken without it
        var tags = WorldLayers();
        GetViewport().Disable3D = true;
        foreach (var l in tags) l.Visible = false;
        yield return Settle(300);
        // what moves by itself is not the talk's doing: a pixel that changes in two seconds without one does not count
        var first = Picture();
        yield return Settle(2000);
        var second = Picture();
        ((SidePopupTalkController)Get("sidePopup")).ShowPopup(new SidePopupTalkParam(4, "", "Neirin_normal", 3000, "", "", "A long line of the side popup that an NPC speaks."));
        for (ulong end = Time.GetTicksMsec() + 8000; Time.GetTicksMsec() < end && !Covers();) yield return 5;
        bool covered = Covers();
        Say($"{when}: the side talk {(covered ? "covers a part of" : "stands clear of")} the panel");
        if (covered) Check(Now() == before, $"{when}: under the talk the panel is {Now()}, before {before}");
        yield return Settle(1000);
        Shot(when);
        for (ulong end = Time.GetTicksMsec() + 15000; Time.GetTicksMsec() < end && Covers();) yield return 5;
        yield return Settle(1000);
        Check(!Covers(), $"{when}: the side talk stays");
        Check(Now() == before, $"{when}: after the talk the panel is {Now()}, before {before}");
        if (first != null)
        {
            var last = Picture();
            int other = 0, alone = 0;
            float most = 0f;
            var where = new Rect2I();
            for (int y = 0; y < first.GetHeight(); y++)
                for (int x = 0; x < first.GetWidth(); x++)
                {
                    Color was = second.GetPixel(x, y), now = last.GetPixel(x, y);
                    if (first.GetPixel(x, y) != was) { alone++; continue; }
                    if (was == now) continue;
                    var at = new Rect2I(x, y, 1, 1);
                    where = other++ == 0 ? at : where.Merge(at);
                    most = Math.Max(most, Math.Max(Math.Abs(was.R - now.R), Math.Max(Math.Abs(was.G - now.G), Math.Abs(was.B - now.B))));
                }
            Say($"{when}: {alone} of the panel's pixels change without a talk");
            Check(other == 0, $"{when}: {other} of the panel's pixels are not as before the talk, by up to {most * 255f:0} of 255, in {where} of {area}");
        }
        GetViewport().Disable3D = false;
        foreach (var l in tags) if (IsInstanceValid(l)) l.Visible = true;
        foreach (int f in Tap(QuestTouch(Guide.Part.Strip).GetCenter())) yield return f;
        yield return Settle(400);
        Check(Panel.Open, $"{when}: a tap on the strip after the talk does not open the list");
        Panel.OpenList(false);
        yield return Settle(300);
    }

    /// <summary>The skill buttons come so far up beside the panel that four members and the lowest strip do not fit above them.</summary>
    bool TightCorner => Settings.TouchLeftHanded && Panel.Room < CompactPanel.HeightOf(4, CompactMembers.Bars, CompactPanel.MostColumns) + CompactPanel.Gap + CompactPanel.StripLow
        && layout.Width < 2000f;

    IEnumerator<int> QuestPanel(string home)
    {
        Check((bool)Get("compactOn"), "the panel is not up on a phone");
        Check(Side?.Part != null && Guide?.Part != null, "a part is not drawn natively");
        if (Side?.Part == null || Guide?.Part == null || !(bool)Get("compactOn")) yield break;
        Guide.Missions = null;
        // the party's window is made new below, and then stands where the client puts a new one
        Settings.TouchMode = TouchOptions.Mode.Off;
        GiveMembers(0);
        yield return Settle();
        GiveMembers(4);
        yield return Settle(500);
        home = HomeText();
        Settings.TouchMode = TouchOptions.Mode.On;
        yield return Settle();
        Check((bool)Get("compactOn"), "the panel does not come back with the controls");
        Panel.Restore(false, false);    // not what an earlier run left in the options file
        foreach (bool left in new[] { false, true })
        {
            if (Part == (left ? "quests-right" : "quests-left") || Part == "quests-meters") continue;
            foreach (var side in new[] { TouchOptions.MenuSide.Stick, TouchOptions.MenuSide.Skills })
            {
                (Settings.TouchLeftHanded, Settings.TouchMenuSide) = (left, side);
                string hand = $"quests-{(left ? "left" : "right")}-{(side == TouchOptions.MenuSide.Stick ? "stick" : "skills")}";
                foreach (int members in new[] { 0, 4, 8, 10 })
                {
                    string when = $"{hand}-{members}";
                    GiveMembers(members);
                    GiveList(mission: false);
                    Panel.OpenList(false);
                    yield return Settle();
                    // where the members leave no room for it, the strip gives way
                    Check(Panel.Now.Strip == (members == 0 || Panel.Room >= CompactPanel.HeightOf(members, CompactMembers.Bars, CompactPanel.MostColumns) + CompactPanel.Gap + CompactPanel.StripLow), $"{when}: the strip {(Panel.Now.Strip ? "shows" : "is missing")} in a room of {Panel.Room:0}");
                    // only the largest interface on the smallest screen, with the menu above the skill buttons too, has less room than that
                    if (members <= 4 && (side == TouchOptions.MenuSide.Stick || !TightCorner)) Check(Panel.Now.Strip, $"{when}: no quest line beside {members} members, the room is {Panel.Room:0}");
                    CheckPanel(when + "-folded");
                    Shot(when + "-folded");
                    yield return 1;
                    if (members > 0) for (var each = MemberMenu(when + "-folded", leader: true); each.MoveNext();) yield return each.Current;

                    if (Guide.Part.Strip is not { } strip) continue;
                    foreach (int f in Tap(QuestTouch(strip).GetCenter())) yield return f;
                    yield return Settle(400);
                    Check(Panel.Now.List && Guide.Part.Rows.Any(), $"{when}: a tap on the strip does not open the list (open {Panel.Open}, member menu {(Get("popupMenu") as PopupMenuController)?.IsClosed})");
                    if (!Panel.Now.List || !Guide.Part.Rows.Any()) continue;
                    CheckPanel(when + "-open");
                    Shot(when + "-open");
                    yield return 1;
                    var bottom = Guide.Part.Rows.Max(r => Guide.Part.PlaceOf(r).Y + Guide.Part.PlaceOf(r).H);
                    Check(bottom <= Panel.Now.ListRoom + .01 || Guide.Part.Rows.Count() == 1, $"{when}: the last quest ends at {bottom:0.0} of {Panel.Now.ListRoom:0.0}");
                    if (Panel.Now.Members != CompactMembers.None) for (var each = MemberMenu(when + "-open", leader: true); each.MoveNext();) yield return each.Current;
                    // each page in turn has whole quests, and all of them together are the list
                    var seen = new HashSet<uint>();
                    for (int page = 0; page < Guide.Part.Pages; page++)
                    {
                        foreach (var r in Guide.Part.Rows) seen.Add(r.Quest.Id);
                        if (page + 1 == Guide.Part.Pages) break;
                        foreach (int f in Tap(QuestTouch(Guide.Part.Touches().First(t => t.Name == "next").Hit).GetCenter())) yield return f;
                        Check(Guide.Part.Page == page + 1, $"{when}: the page does not turn to {page + 1}");
                    }
                    Check(seen.Count == 5, $"{when}: the pages show {seen.Count} of 5 quests");
                    // a tap on the open ground closes it, and so does its own button
                    var beside = layout.Width * new Vector2(.5f, .22f);
                    foreach (int f in Tap(beside)) yield return f;
                    Check(!Panel.Open, $"{when}: a tap beside the list leaves it open");
                    yield return Settle(300);
                    foreach (int f in Tap(QuestTouch(Guide.Part.Strip).GetCenter())) yield return f;
                    foreach (int f in Tap(QuestTouch(Guide.Part.ListFold).GetCenter())) yield return f;
                    Check(!Panel.Open, $"{when}: the list's button does not close it");
                }

                for (var each = OneAtATime(hand); each.MoveNext();) yield return each.Current;
                for (var each = ChatOrList(hand); each.MoveNext();) yield return each.Current;
                for (var each = SideTalkLeavesTheStrip(hand); each.MoveNext();) yield return each.Current;

                // a mission: whole for a while, then its head
                string mission = hand + "-mission";
                GiveMembers(0);
                GiveList(mission: true);
                yield return Settle(1000);
                Check(Panel.Now.Mission == CompactMission.Open, $"{mission}: its goals do not show at the start");
                CheckPanel(mission);
                Shot(mission);
                yield return Settle(8000);
                Check(Panel.Now.Mission == CompactMission.Folded, $"{mission}: it does not fold after its time");
                CheckPanel(mission + "-folded");
                foreach (int f in Tap(QuestTouch(Guide.Part.Touches().First(t => t.Name == "mission fold").Hit).GetCenter())) yield return f;
                Check(Panel.Now.Mission == CompactMission.Open && Panel.MissionOpen, $"{mission}: its button does not show the goals");
                foreach (int f in Tap(QuestTouch(Guide.Part.Touches().First(t => t.Name == "mission fold").Hit).GetCenter())) yield return f;
                Check(Panel.Now.Mission == CompactMission.Folded && !Panel.MissionOpen, $"{mission}: its button does not fold the goals");
            }
        }
        (Settings.TouchLeftHanded, Settings.TouchMenuSide) = (false, TouchOptions.MenuSide.Stick);

        // what a member who does not lead sees in the menu
        GiveMembers(4, leader: 1);
        yield return Settle();
        for (var each = MemberMenu("quests-member", leader: false); each.MoveNext();) yield return each.Current;
        for (var each = MetersShareAPlace(); each.MoveNext();) yield return each.Current;

        long idle = Measure(2000);
        Check(idle == 0, $"the panel at rest, 2000 ticks allocate {idle} B");
        // the choice is in the options file, and both parts go home when the panel goes
        Panel.OpenList(true);
        yield return 5;
        var kept = Settings.ReadCompactPanel();
        Check(kept.List, "the open list is not kept");
        Panel.OpenList(false);
        Settings.TouchCompact = TouchOptions.Mode.Off;
        yield return Settle();
        Check(!(bool)Get("compactOn") && Side.Part.Compact == null && Guide.Part.Compact == null, "the option off leaves the panel");
        Check(PartMovie(TouchHudPart.Party).Player.HostLoader.Matrix.A == 1.0 && PartMovie(TouchHudPart.Quests).Player.HostLoader.Matrix.A == 1.0, "a part keeps the panel's size");
        Shot("quests-off");
        yield return 1;
        Settings.TouchCompact = TouchOptions.Mode.Auto;
        yield return Settle();
        Check((bool)Get("compactOn"), "the option does not bring the panel back");
        Settings.TouchMode = TouchOptions.Mode.Off;
        yield return Settle(500);
        CheckHome(home, "after the panel");
    }
}

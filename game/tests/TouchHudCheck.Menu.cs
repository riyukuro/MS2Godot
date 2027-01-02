using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The game menu's icons in both corners: measured rows, columns and margins, what a finger on them is, the lists they open,
/// and how much of the stick's part of the screen they take.</summary>
public partial class TouchHudDriver
{
    /// <summary>The middles of the icons at home, by name, before the controls come up.</summary>
    Dictionary<string, Vector2> menuHome;

    /// <summary>The menu the game draws itself; null while the movie's own is on.</summary>
    GameMenuHost OwnMenu => ((GameMenuController)Get("gameMenu"))?.Native as GameMenuHost;

    bool HasList(string name, AsContainer button) => OwnMenu is { } own ? own.Menu.Find(name)?.Rows != null : Rt.ToBoolean(PartMovie(TouchHudPart.MenuIcons).Host.Get(button, "dropdown"));
    bool ListOpen(string name, AsContainer button) => OwnMenu is { } own ? own.Menu.Open?.Name == name : PartMovie(TouchHudPart.MenuIcons).Host.GetSlot(button, "_dropdownRef") is AsContainer;
    bool AnyListOpen => MenuEntries().Any(e => ListOpen(e.Name, e.Button));

    /// <summary>The open list on the screen: its left upper corner, its lower edge and its width.</summary>
    (Vector2 At, float Foot, float Width) OpenList(string name, AsContainer button)
    {
        var m = PartMovie(TouchHudPart.MenuIcons);
        var t = m.View.GetGlobalTransformWithCanvas();
        Vector2 On(AsDisplayObject o, double x, double y) { var (gx, gy) = o.LocalToGlobal(x, y); return t * new Vector2((float)gx, (float)gy); }
        if (OwnMenu is { } own)
        {
            var r = own.Menu.ListBox(own.Menu.Find(name)).Box;
            var stage = (AsDisplayObject)m.Host.Entity;
            var (from, to) = (On(stage, r.X, r.Y), On(stage, r.X + r.W, r.Y + r.H));
            return (from, to.Y, to.X - from.X);
        }
        var list = (AsContainer)m.Host.GetSlot(button, "_dropdownRef");
        float unit = t.Scale.X;
        var at = On(list, 0, 0);
        return (at, at.Y + (float)Rt.ToNumber(m.Host.Get(list.Children.OfType<AsContainer>().First(c => c.InstanceName == "bg"), "height")) * unit, 178f * unit);
    }

    /// <summary>The rows of the open list by name, with their left upper corners on the menu's stage.</summary>
    IEnumerable<(string Name, double X, double Y)> OpenRows(string name, AsContainer button)
    {
        var m = PartMovie(TouchHudPart.MenuIcons);
        if (OwnMenu is { } own)
        {
            var e = own.Menu.Find(name);
            for (int i = 0; i < e.Rows.Count; i++)
            {
                var r = own.Menu.RowBox(e, i);
                var (x, y) = ((AsDisplayObject)m.Host.Entity).LocalToGlobal(r.X, r.Y);
                yield return (e.Rows[i].Name, x, y);
            }
            yield break;
        }
        var list = (AsContainer)m.Host.GetSlot(button, "_dropdownRef");
        foreach (var row in list.Children.OfType<AsContainer>().First(c => c.InstanceName == "container").Children.OfType<AsContainer>())
        {
            var (x, y) = row.LocalToGlobal(0, 0);
            yield return (row.InstanceName, x, y);
        }
    }

    IEnumerable<(string Name, AsContainer Entry, AsContainer Button)> MenuEntries()
    {
        if (PartMovie(TouchHudPart.MenuIcons)?.Host.Child("m_menus") is not AsContainer menus) yield break;
        foreach (var k in menus.Children)
            if (k is AsContainer { IsVisible: true } e && e.Children.OfType<AsContainer>().FirstOrDefault(c => c.InstanceName == "m_button") is { } b)
                yield return (e.InstanceName, e, b);
    }

    /// <summary>The middle of an icon's own place: its button is 37 units wide, whatever marks it shows.</summary>
    Vector2 MenuMiddle(AsContainer button)
    {
        var (x, y) = button.LocalToGlobal(18.5, 18.5);
        return PartMovie(TouchHudPart.MenuIcons).View.GetGlobalTransformWithCanvas() * new Vector2((float)x, (float)y);
    }

    Dictionary<string, Vector2> MenuMiddles() => MenuEntries().ToDictionary(e => e.Name, e => MenuMiddle(e.Button));

    /// <summary>The icons stand in two rows of equal cells, each at least 7 mm, at one distance from the edge on either side: the
    /// bottom row in the order it has at home from its edge inward, the ones above it from the stick's edge.</summary>
    void CheckMenuPlaces(string when, bool onLeft, bool byStick)
    {
        var now = MenuMiddles();
        float unit = PartMovie(TouchHudPart.MenuIcons).View.GetGlobalTransformWithCanvas().Scale.X, worst = 0f;
        Check(now.Count == menuHome.Count && now.Count >= 6, $"{when}: {now.Count} menu icons, {menuHome.Count} at home");
        float cell = Mathf.Max(56f * unit, 7f * layout.PxPerMm);
        float foot = layout.Height;
        foreach (bool bottom in new[] { true, false })
        {
            bool left = bottom ? onLeft : !layout.Mirrored;
            string what = bottom ? "bottom row" : "row above";
            // at home from the right edge inward, the lower ones first
            var order = menuHome.Where(h => h.Value.Y >= RowAtHome == bottom).OrderByDescending(h => Mathf.Round(h.Value.Y)).ThenByDescending(h => h.Value.X).Select(h => h.Key).ToArray();
            if (order.Length == 0) continue;
            var at = order.Take(6).Select(n => now[n]).ToArray();
            // the framed icons are drawn a little higher than the bare ones, as at home
            float larger = (float)MenuEntries().First().Entry.scaleX;
            var line = order.Take(6).Select(n => bottom ? (menuHome[n].Y - menuHome[order[0]].Y) * larger : 0f).ToArray();
            float From(Vector2 p) => (left ? p.X : layout.Width - p.X) - layout.HudSide;
            float edge = From(at[0]) - cell * .5f;
            Check(Mathf.Abs(edge - 6f * unit) <= 1.5f, $"{when}: the menu's {what} begins {edge:0.0} px from the edge");
            for (int i = 1; i < at.Length; i++)
            {
                float step = From(at[i]) - From(at[i - 1]);
                worst = Mathf.Max(worst, Mathf.Abs(step - cell));
                Check(Mathf.Abs(step - cell) <= 1.01f, $"{when}: a step of {step:0.0} px from {order[i - 1]} to {order[i]} in the menu's {what}, a cell has {cell:0.0}");
                Check(Mathf.Abs(at[i].Y - at[0].Y - line[i]) <= 1.1f, $"{when}: {order[i]} is {at[i].Y - at[0].Y - line[i]:0.0} px off its row");
            }
            if (!bottom && byStick)
            {
                Check(foot - at[0].Y >= 7f * layout.PxPerMm - 1f, $"{when}: the menu's rows are {foot - at[0].Y:0.0} px apart");
                Check(Mathf.Abs(From(at[0]) - now.Values.Min(From)) <= .6f, $"{when}: the two rows do not begin at one edge");
            }
            foot = at[0].Y;
        }
        CheckShadows(when, onLeft);
        // a movie draws nothing outside its own part of the window (the option "HUD aspect limit")
        if (PartMovie(TouchHudPart.MenuIcons).View.ClipRect is { } drawn)
        {
            foreach (var (name, p) in now)
                Check(p.X - cell * .5f >= drawn.Position.X - .5f && p.X + cell * .5f <= drawn.End.X + .5f, $"{when}: {name} at {p.X:0} is cut off, the menu is drawn from {drawn.Position.X:0} to {drawn.End.X:0}");
        }
        // each cell is its icon's alone, and beside the cells is nothing of the menu
        int cells = 0;
        foreach (var (name, _, button) in MenuEntries())
        {
            var middle = MenuMiddle(button);
            int own = CellAt(middle);
            Check(own >= 0, $"{when}: {name} has no cell");
            foreach (var d in new[] { new Vector2(-.47f, 0f), new Vector2(.47f, 0f) })
                Check(CellAt(middle + d * cell) == own, $"{when}: {name}'s cell is not {cell:0} px wide");
            cells++;
        }
        Say($"{when}: {cells} menu icons, the row {(onLeft ? "left" : "right")}, cells of {cell:0} px ({cell / layout.PxPerMm:0.0} mm), icons x{(MenuEntries().First().Entry.scaleX):0.00}, steps within {worst:0.00} px");
    }

    /// <summary>The six shadows in the one picture under the bottom row: the middle of the first and the step to the next, in its units.</summary>
    const float GroundX = 56f, GroundStep = 56f, GroundY = 138f;
    Dictionary<string, Vector2> groundOff;      // stage units, a shadow's middle from its icon's, at home

    IEnumerable<Vector2> Shadows()
    {
        var m = PartMovie(TouchHudPart.MenuIcons);
        if (m.Host.Child("m_deco") is not AsContainer { EffectivelyVisible: true } ground) yield break;
        for (int i = 0; i < 6; i++)
        {
            var (x, y) = ground.LocalToGlobal(GroundX + i * GroundStep, GroundY);
            yield return m.View.GetGlobalTransformWithCanvas() * new Vector2((float)x, (float)y);
        }
    }

    /// <summary>At home the upper icons are a step of 60 units above the bottom row, whose icons are not all at one height.</summary>
    float RowAtHome => menuHome.Values.Max(p => p.Y) - 30f * PartMovie(TouchHudPart.MenuIcons).View.GetGlobalTransformWithCanvas().Scale.X;

    KeyValuePair<string, Vector2>[] BottomRow(Dictionary<string, Vector2> now)
    {
        return now.Where(n => menuHome.TryGetValue(n.Key, out var h) && h.Y >= RowAtHome).ToArray();
    }

    void MeasureGroundAtHome()
    {
        var row = BottomRow(menuHome);
        var shadows = Shadows().ToArray();
        Check(shadows.Length == 6 && row.Length == 6, $"at home {row.Length} icons in the bottom row and {shadows.Length} shadows");
        if (shadows.Length != 6) return;
        float unit = PartMovie(TouchHudPart.MenuIcons).View.GetGlobalTransformWithCanvas().Scale.X;
        groundOff = row.ToDictionary(p => p.Key, p => (shadows.MinBy(s => Mathf.Abs(s.X - p.Value.X)) - p.Value) / unit);
        Say($"shadows at home, units from their icons: {string.Join(" ", groundOff.Values.Select(o => $"{o.X:0.0},{o.Y:0.0}"))}; icons at {string.Join(" ", menuHome.OrderBy(h => h.Value.X).Select(h => $"{h.Key} {h.Value.X:0},{h.Value.Y:0}"))}");
    }

    /// <summary>Each icon of the bottom row has its shadow as at home, as much larger as it is, and there is none without an icon.</summary>
    void CheckShadows(string when, bool onLeft)
    {
        var row = BottomRow(MenuMiddles());
        var shadows = Shadows().ToArray();
        var m = PartMovie(TouchHudPart.MenuIcons);
        float unit = m.View.GetGlobalTransformWithCanvas().Scale.X * (float)MenuEntries().First().Entry.scaleX, worst = 0f;
        Vector2 Wanted(KeyValuePair<string, Vector2> p) => p.Value + new Vector2(onLeft ? -groundOff[p.Key].X : groundOff[p.Key].X, groundOff[p.Key].Y) * unit;
        Check(shadows.Length == (row.Length == 6 ? 6 : 0), $"{when}: {shadows.Length} shadows for {row.Length} icons");
        foreach (var s in shadows)
        {
            float far = row.Min(p => (s - Wanted(p)).Length());
            worst = Mathf.Max(worst, far);
            Check(far <= 1.5f, $"{when}: the shadow at {s.X:0},{s.Y:0} is {far:0.0} px from its icon's");
        }
        Check(row.All(p => shadows.Length == 0 || shadows.Any(s => (s - Wanted(p)).Length() <= 1.5f)), $"{when}: an icon has no shadow");
        Say($"{when}: {shadows.Length} shadows for {row.Length} icons, worst {worst:0.00} px");
    }

    /// <summary>The quest button over the portrait shows only with a quest to take: it goes with the portrait, and nothing else of the
    /// menu's own objects stays at home.</summary>
    IEnumerator<int> QuestButton(string when)
    {
        var m = PartMovie(TouchHudPart.MenuIcons);
        SetQuest(true);
        yield return Settle();
        var (quest, camera) = ((AsContainer)m.Host.Child("m_quest"), (AsContainer)m.Host.Child("m_camera"));
        if (OwnMenu is { } own)
        {
            // under a finger the camera button stands beside the portrait: the quest button's middle keeps its place over the head
            var (face, at) = (own.Menu.PlaceOf(GameMenuPart.Portrait), own.Menu.PlaceOf(GameMenuPart.Quest));
            var (face0, at0) = (GameMenuWindow.BoxOf(GameMenuPart.Portrait), GameMenuWindow.BoxOf(GameMenuPart.Quest));
            double sx = at.X + at.W / 2 - face.X - (at0.X + at0.W / 2 - face0.X), sy = at.Y + at.H / 2 - face.Y - (at0.Y + at0.H / 2 - face0.Y);
            Check(quest.IsVisible && Math.Abs(sx) < .01 && Math.Abs(sy) < .01, $"{when}: the quest button is {sx:0.0},{sy:0.0} from its place over the portrait, seen {quest.IsVisible}");
            Check(Math.Abs(quest.Matrix.Tx - at.X) < .01 && Math.Abs(quest.Matrix.Ty - at.Y) < .01, $"{when}: the quest button's object is at {quest.Matrix.Tx:0.0},{quest.Matrix.Ty:0.0}, its picture at {at.X:0.0},{at.Y:0.0}");
        }
        else
        {
            double dx = quest.Matrix.Tx - camera.Matrix.Tx, dy = quest.Matrix.Ty - camera.Matrix.Ty;
            Check(quest.IsVisible && Math.Abs(dx - 39.0) < .01 && Math.Abs(dy + 141.0) < .01, $"{when}: the quest button is {dx:0.0},{dy:0.0} from the portrait's camera button, 39,-141 at home");
        }
        CheckClear($"{when}, quest button");
        Shot($"{when}-quest");
        yield return 1;
        SetQuest(false);
        yield return Settle();
    }

    void SetQuest(bool on)
    {
        if (OwnMenu is { } own) ((IGameMenuView)own).SetQuest(on, on);
        else PartMovie(TouchHudPart.MenuIcons).Host.Invoke("setQuest", on, on);
    }

    int CellAt(Vector2 at) => (int)Call("TouchMenuCell", at);

    /// <summary>How much of the picture round a point is the touch controls': the mean change of a pixel without them, of those that
    /// are the same before and after.</summary>
    IEnumerator<int> DrawnAt(Vector2 at, float radius, float[] result)
    {
        var view = (CanvasItem)Get("touchView");
        var box = new Rect2I((Vector2I)(at - new Vector2(radius, radius)), new Vector2I((int)(2f * radius), (int)(2f * radius))).Intersection(new Rect2I(Vector2I.Zero, GetTree().Root.Size));
        Image Grab() { using var all = GetViewport().GetTexture().GetImage(); return all.GetRegion(box); }
        yield return 2;
        using var with = Grab();
        view.Visible = false;
        yield return 2;
        using var without = Grab();
        view.Visible = true;
        yield return 2;
        using var again = Grab();
        double sum = 0.0;
        int n = 0, all = 0;
        for (int y = 0; y < box.Size.Y; y += 4)
            for (int x = 0; x < box.Size.X; x += 4)
            {
                static float Far(Color a, Color b) => (Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B)) / 3f;
                all++;
                Color a = with.GetPixel(x, y);
                if (Far(a, again.GetPixel(x, y)) > 2f / 255f) continue;
                n++;
                sum += Far(a, without.GetPixel(x, y));
            }
        Check(n > all / 10, $"only {n} of {all} pixels round the stick stand still");
        result[0] = (float)(sum / Math.Max(1, n)) * 255f;
    }

    /// <summary>Nothing marks the stick's place: it is drawn under a thumb only.</summary>
    IEnumerator<int> StickOnlyUnderAThumb(string when)
    {
        if (DisplayServer.GetName() == "headless") yield break;
        var at = new Vector2(layout.StickX, layout.StickY);
        float[] rest = new float[1], held = new float[1], after = new float[1];
        // without the moving world behind it
        GetViewport().Disable3D = true;
        yield return 5;
        for (var each = DrawnAt(at, layout.StickRadius, rest); each.MoveNext();) yield return each.Current;
        Finger(0, at, true);
        yield return 3;
        for (var each = DrawnAt(at, layout.StickRadius, held); each.MoveNext();) yield return each.Current;
        Finger(0, at, false);
        yield return 5;
        for (var each = DrawnAt(at, layout.StickRadius, after); each.MoveNext();) yield return each.Current;
        GetViewport().Disable3D = false;
        Check(held[0] > 5f, $"{when}: the stick is not drawn under a thumb ({held[0]:0.00})");
        Check(rest[0] < held[0] * .1f && after[0] < held[0] * .1f, $"{when}: something is drawn at the stick's place without a thumb: {rest[0]:0.00}, after one {after[0]:0.00}, under one {held[0]:0.00}");
        Say($"{when}: the stick's place at rest {rest[0]:0.00}, under a thumb {held[0]:0.00}, after it {after[0]:0.00} of 255");
    }

    /// <summary>What a tap opens on the stick's part of the screen, and near the place the layout keeps for the stick.</summary>
    void MeasureMenuUnderStick(string when)
    {
        var m = PartMovie(TouchHudPart.MenuIcons);
        int all = 0, on = 0, near = 0, nearOn = 0;
        float closest = float.MaxValue;
        for (float x = 4f; x < layout.Width; x += 8f)
            for (float y = layout.Height * .45f + 4f; y < layout.Height; y += 8f)
            {
                if (!layout.InStickZone(x)) continue;
                var at = new Vector2(x, y);
                bool hit = m.View.HitsShapesAt(at) || CellAt(at) >= 0;
                float far = at.DistanceTo(new Vector2(layout.StickX, layout.StickY));
                all++;
                if (hit) (on, closest) = (on + 1, Mathf.Min(closest, far));
                if (far > layout.StickRadius) continue;
                near++;
                if (hit) nearOn++;
            }
        Say($"{when}: the menu takes a tap on {100f * on / all:0.0} % of the stick's part of the screen and on {100f * nearOn / near:0.0} % of the stick's own circle; "
            + $"the nearest is {(on == 0 ? 0f : closest / layout.PxPerMm):0.0} mm from its middle");
    }

    /// <summary>A tap on each icon with a list opens it inside the safe area; a drag from one is the stick, and opens nothing.</summary>
    IEnumerator<int> MenuUnderAFinger(string when, bool byStick)
    {
        // a place where a finger turns the camera, not on a button
        Vector2 FreePoint()
        {
            for (float y = .4f; y < .8f; y += .05f)
                for (float x = .3f; x < .7f; x += .02f)
                {
                    var p = new Vector2(layout.Width * x, layout.Height * y);
                    if (OwnerAt(p) == TouchOwner.Controls && layout.Hit(p.X, p.Y) == TouchButton.None) return p;
                }
            Check(false, $"{when}: no free place for a finger");
            return default;
        }
        var m = PartMovie(TouchHudPart.MenuIcons);
        float unit = m.View.GetGlobalTransformWithCanvas().Scale.X;
        int Windows() => As3View.WindowsIn(hud.GetViewport());
        int lists = 0, windows = Windows();
        foreach (var (name, entry, button) in MenuEntries().ToList())
        {
            var at = MenuMiddle(button);
            var owner = OwnerAt(at);
            Check(owner == (layout.InStickZone(at.X) && at.Y > layout.Height * .45f ? TouchOwner.Either : TouchOwner.Ui), $"{when}: a finger on {name} is the {owner}'s");
            if (!HasList(name, button)) continue;
            bool List() => ListOpen(name, button);
            // every second one at its cell's corner, beside the drawn icon
            var tap = lists % 2 == 0 ? at : at + new Vector2(-.44f, .3f) * 7f * layout.PxPerMm;
            Finger(0, tap, true);
            yield return 3;
            Finger(0, tap, false);
            for (int i = 0; i < 60 && !List(); i++) yield return 1;
            yield return Settle(350);
            if (!List())
            {
                Check(false, $"{when}: a tap at {tap - at} on {name} opens nothing (rests {Get("touchRests")}, icon {Call("TouchListIcon", hud.GetViewport(), at)})");
                continue;
            }
            lists++;
            var (p, foot, wide) = OpenList(name, button);
            Check(p.X >= layout.InsetLeft && p.X + wide <= layout.Width - layout.InsetRight + .5f && p.Y >= layout.InsetTop,
                $"{when}: the list of {name} from {p.X:0},{p.Y:0} to {p.X + wide:0} is not in the safe area");
            Check(foot <= at.Y - 10f * unit && foot > at.Y - 5f * layout.PxPerMm - 30f * unit, $"{when}: the list of {name} ends at {foot:0}, its icon's middle is at {at.Y:0}");
            Say($"{when}: the list of {name} from {p.X:0},{p.Y:0} to {p.X + wide:0},{foot:0}, its icon at {at.X:0},{at.Y:0}");
            CheckRowArrows(when, name, m, entry, button);
            if (lists == 1) { Shot($"{when}-list"); yield return 1; }
            // a second tap closes it, or a finger that comes down for the controls; neither opens a window
            var next = lists % 2 == 0 ? at : FreePoint();
            Finger(0, next, true);
            yield return 3;
            Finger(0, next, false);
            for (int i = 0; i < 30 && List(); i++) yield return 1;
            Check(!List(), $"{when}: the list of {name} stays open");
            yield return 5;
            Check(!List(), $"{when}: the list of {name} opens again");
            Check(Windows() == windows, $"{when}: a tap on {name} opens a window");
        }
        Check(lists >= 3, $"{when}: {lists} lists");
        // a drag that starts on an icon is the stick; beside the icons a tap opens nothing and a drag is the stick too
        var first = MenuEntries().First(e => HasList(e.Name, e.Button));
        var icons = PlaceBox(TouchHudPart.MenuIcons);
        var starts = new List<(string What, Vector2 At)> { ("beside the icons", new Vector2(layout.StickX, icons.Position.Y - .6f * layout.PxPerMm)) };
        if (byStick) starts.Add((first.Name, MenuMiddle(first.Button)));
        starts.Add(("an icon above", icons.Position + new Vector2(icons.Size.X * .5f + 4f, icons.Size.Y * .5f)));
        foreach (var (what, from) in starts)
        {
            bool beside = what.StartsWith("beside");
            Check(OwnerAt(from) == (beside ? TouchOwner.Controls : TouchOwner.Either), $"{when}: a finger on {what} is the {OwnerAt(from)}'s");
            var reader = (TouchReader)Get("touchReader");
            if (beside)
            {
                Finger(0, from, true);
                yield return 3;
                Finger(0, from, false);
                yield return 10;
                Check(!AnyListOpen, $"{when}: a tap {what} opens a list");
            }
            Finger(0, from, true);
            yield return 3;
            Drag(0, from + new Vector2(0f, -6f * layout.PxPerMm));
            yield return 3;
            Check(reader.StickHeld && reader.StickY != 0f, $"{when}: a drag from {what} is not the stick");
            Finger(0, from + new Vector2(0f, -6f * layout.PxPerMm), false);
            yield return 10;
            Check(!reader.StickHeld, $"{when}: the stick stays after a drag from {what}");
            Check(!AnyListOpen, $"{when}: a drag from {what} opens a list");
        }
    }

    /// <summary>A guide's arrow to a row of an open list is told the row's own place: from its corner a few units aside, as on a PC.</summary>
    void CheckRowArrows(string when, string name, MovieDialog m, AsContainer entry, AsContainer button)
    {
        var clip = new Ms2.Ui.Guide.GuideObjectNode(m.Host, entry.Parent);
        int rows = 0;
        foreach (var (row, rowX, rowY) in OpenRows(name, button))
        {
            if (Call("GameMenuChildPos", row, clip) is not Ms2.Ui.Guide.GuideMenuMoved { Fail: false } moved) continue;
            rows++;
            var (x, y) = entry.Parent.LocalToGlobal(moved.X, moved.Y);
            Check(Math.Abs(x - rowX) < 10.0 && Math.Abs(y - rowY) < 10.0, $"{when}: the arrow to {row} in the list of {name} is {x - rowX:0.#},{y - rowY:0.#} units off the row");
        }
        Check(rows > 0, $"{when}: no row of the list of {name} answers a guide's arrow");
    }

    /// <summary>A refresh that lists what the menu lists already keeps its entries, and they stay in their corner; a menu made new,
    /// as after a quest or a level that adds or takes an entry, is in its corner in the same frame.</summary>
    IEnumerator<int> MenuMadeNew(string when, bool onLeft, bool byStick)
    {
        var menu = (GameMenuController)Get("gameMenu");
        var old = MenuEntries().First().Entry;
        int builds = menu.Builds;
        menu.MarkDirty();
        for (int i = 0; i < 5; i++) yield return 0;
        Check(menu.Builds == builds && MenuEntries().First().Entry == old, $"{when}: a refresh that lists the same entries made the menu new");
        CheckMenuPlaces($"{when}, refreshed and kept", onLeft, byStick);
        // the entries the view was given are not the ones listed now (a quest has added one): the menu is made new
        typeof(GameMenuController).GetField("givenTo", Private)!.SetValue(menu, null);
        menu.MarkDirty();
        for (int i = 0; i < 10 && MenuEntries().First().Entry == old; i++) yield return 0;
        Check(menu.Builds == builds + 1 && MenuEntries().First().Entry != old, $"{when}: the menu was not made new");
        CheckMenuPlaces($"{when}, made new", onLeft, byStick);
    }

    /// <summary>The two hands with the menu in either corner.</summary>
    IEnumerator<int> FourLayouts(bool picturesOnly = false)
    {
        foreach (bool left in new[] { false, true })
        {
            if (Part == (left ? "right" : "left")) continue;
            foreach (var side in new[] { TouchOptions.MenuSide.Stick, TouchOptions.MenuSide.Skills })
            {
                bool byStick = side == TouchOptions.MenuSide.Stick;
                string when = $"{(left ? "left" : "right")}-handed-{(byStick ? "stick" : "skills")}";
                (Settings.TouchLeftHanded, Settings.TouchMenuSide) = (left, side);
                yield return Settle();
                Cast();
                yield return 30;
                Shot(when);
                yield return 1;
                if (picturesOnly) continue;
                CheckClear(when);
                CheckMenuPlaces(when, left != byStick, byStick);
                CheckBuffs(when);
                MeasureMenuUnderStick(when);
                for (var each = StickOnlyUnderAThumb(when); each.MoveNext();) yield return each.Current;
                for (var each = QuestButton(when); each.MoveNext();) yield return each.Current;
                for (var each = BuffUnderAFinger(when); each.MoveNext();) yield return each.Current;
                for (var each = MenuUnderAFinger(when, byStick); each.MoveNext();) yield return each.Current;
                for (var each = MenuMadeNew(when, left != byStick, byStick); each.MoveNext();) yield return each.Current;
                for (var each = Kills($"{when}-kills"); each.MoveNext();) yield return each.Current;
            }
        }
        (Settings.TouchLeftHanded, Settings.TouchMenuSide) = (false, TouchOptions.MenuSide.Stick);
    }
}

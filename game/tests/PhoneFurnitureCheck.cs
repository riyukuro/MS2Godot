using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The build mode's palette on a phone (<see cref="PhoneFurnitureWindow"/>) in the player's own house: the strip that is clear of the
/// controls, and the list, with real touches; its drawn parts measured (<see cref="PhoneMeasure"/>), its opens and a swipe timed.
/// <c>--size WxH --dpi N --safe l,t,r,b --text 100..150 --part walk|looks|pc|cost --langs en,de --shot-dir D</c>; "looks" opens every form in each language, "pc" takes
/// pictures of the movie, which a PC and a tablet keep (<c>--touch 0|1</c>), "cost" swipes to the list's end and back and opens it many times.</summary>
public partial class PhoneFurnitureCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(3120, 1440);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        bool touch = MailWindowCheck.Arg("--touch") != "0";
        Settings.TouchMode = touch ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
        TouchDisplay.TestDevice = touch;
        if (GameOptions.LanguagePickNeeded) GameOptions.ConfirmLanguage(GameOptions.PreselectedLanguage);
        Settings.TouchHelpRead = true;
        Settings.TextSize = int.Parse(MailWindowCheck.Arg("--text") ?? "100");
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PhoneFurnitureDriver { Name = "PhoneFurnitureDriver", Wanted = size });
    }
}

public partial class PhoneFurnitureDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const long Own = 7001;
    const int HomeField = 62000000;
    public Vector2I Wanted;
    readonly List<string> fails = new();
    LiveSession session;
    HudScene hud;
    string shotDir, tag = "";
    int shots;

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print($"phone furniture FAIL: {tag}{what}"); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, string what, int frames = 300)
    {
        for (int i = 0; i < frames; i++) { if (done()) return true; await Frames(1); }
        Check(false, what);
        return false;
    }
    T Field<T>(string name) => typeof(HudScene).GetField(name, Private)?.GetValue(hud) is T t ? t : default;
    T Get<T>(string name) => typeof(HudScene).GetProperty(name, Private)?.GetValue(hud) is T t ? t : default;
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);
    void Cube(string name, object value) => typeof(CubeMapInfo).GetProperty(name)!.SetValue(session.CubeMap, value);

    MovieDialog Movie => Field<MovieDialog>("cubePaletteMovie");
    PhoneFurnitureCanvas Canvas => Movie?.View?.Native as PhoneFurnitureCanvas;
    PhoneFurnitureWindow Win => Canvas?.Window;
    PhoneHouseWindow House => Field<PhoneHouseWindow>("phoneHouse");
    UgcCubePaletteDialogController Palette => Field<UgcCubePaletteDialogController>("cubePalette");
    bool PaletteOpen => Get<bool>("CubePaletteOpen");

    public override void _Ready()
    {
        shotDir = MailWindowCheck.Arg("--shot-dir");
        // a run of another size in the same row of scenes.tsv: the same phone with fewer pixels
        if (MailWindowCheck.Arg("--dpi") is { } dpi) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", dpi);
        if (MailWindowCheck.Arg("--safe") is { } safe) System.Environment.SetEnvironmentVariable("MS2_TOUCH_SAFE", safe);
        _ = Guarded();
    }

    async Task Guarded()
    {
        string part = MailWindowCheck.Arg("--part");
        try
        {
            if (part == "looks")
            {
                var only = MailWindowCheck.Arg("--langs")?.Split(',');
                if (only != null) typeof(GameOptions).GetField("offered", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, Enumerable.Range(0, 8).ToArray());
                for (int i = 0; i < 8; i++)
                {
                    string name = GameOptionLocale.StringDirectory(i);
                    if (only != null && !only.Contains(name) || !GameOptions.CanSwitchLanguage(i)) continue;
                    tag = name + " ";
                    GameOptions.SwitchLanguageNow(i);
                    if (await Enter()) await Looks();
                }
            }
            else if (await Enter()) await (part switch { "pc" => Pc(), "cost" => Cost(), _ => Walk() });
        }
        catch (Exception e) { Check(false, e.ToString()); }
        Check(shots > 0, "nothing was looked at");
        if (LiveSession.Instance == session && !session.IsInsideTree())
        {
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
        }
        GD.Print("phone furniture: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>Into the own house with a new HUD.</summary>
    async Task<bool> Enter()
    {
        var old = GetTree().CurrentScene;
        var before = session;
        session = new LiveSession();
        typeof(LiveSession).GetField("selfObject", Private)!.SetValue(session, 1);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().ChangeSceneToFile("res://ui/hud.tscn");
        for (int i = 0; i < 6000 && (GetTree().CurrentScene is not HudScene || GetTree().CurrentScene == old || !Ms2Godot.Field.LoadComplete); i++) await Frames(1);
        before?.Free();
        hud = GetTree().CurrentScene as HudScene;
        if (hud == null) { Check(false, "no HUD"); return false; }
        for (int i = 0; i < 300 && GetViewport().GetVisibleRect().Size != Wanted; i++) await Frames(1);
        await Seconds(1);
        typeof(LiveSession).GetField("accountId", Private)!.SetValue(session, Own);
        var enter = new ServerEnter { ObjectId = 1, CharacterId = 1, Channel = 1, Wallet = new long[14], UnlockedMaps = Array.Empty<int>(), UnlockedTaxis = Array.Empty<int>() };
        typeof(LiveSession).GetField("entry", Private)!.SetValue(session, new GameEntry(enter, null, new RequestFieldEnter(0, HomeField, 0, 0, 0, 0, default, default, 0)));
        typeof(HudScene).GetField("liveHome", Private)!.SetValue(hud, session);
        Cube("Owner", Own);
        Cube("Area", 10); Cube("Height", 5);
        session.CubeMap.SetArchitectScores(3, 128);
        session.CubeCraft.Owner = new Builder();
        if (!session.CubeCraft.ModelLoaded) session.CubeCraft.ModelAttached();      // the figure stands there without a server's word
        Windows();
        // the game start opens the daily missions: a window over all of this
        await Seconds(1);
        if (Get<bool>("DailyMissionOpen")) Call("ToggleDailyMission");
        var player = Field<UiModel>("hudModel").Player;
        (player.Mesos, player.Merats) = (12_345_678, 4_560);
        await Seconds(0.5);
        return true;
    }

    /// <summary>The own figure stands in the middle of the field.</summary>
    sealed class Builder : ICubeCraftOwner
    {
        public bool IsLocal => true;
        public System.Numerics.Vector3 Point => default;
        public float RotZ => 0;
        public float TargetYaw => 0;
        public int StateId => 0;
        public ICubeCells Cubes => null;
    }

    void Windows() { Call("OpenHomeInfo"); Call("OpenHomeMenu"); Call("OpenHousingPointOnEntry"); }

    // ---- fingers

    Vector2 Event(double x, double y) => GetWindow().GetFinalTransform().AffineInverse() * new Vector2((float)x, (float)y);
    void Finger(int index, double x, double y, bool down) => Input.ParseInputEvent(new InputEventScreenTouch { Index = index, Position = Event(x, y), Pressed = down });
    void Drag(double x, double y, double by) => Input.ParseInputEvent(new InputEventScreenDrag { Index = 0, Position = Event(x, y), Relative = new Vector2(0, (float)by) });

    async Task Tap(double x, double y, double wait = 0.4)
    {
        Finger(0, x, y, true); await Frames(3);
        Finger(0, x, y, false); await Frames(3);
        await Seconds(wait);        // the next tap there is not a second one
    }

    async Task Tap(PhoneArea area, string name, double wait = 0.4)
    {
        Win.Settle();
        if (area.Find(name) is not { } p) { Check(false, $"{name} is not there: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? []).Select(q => q.Name).Take(40))}"); return; }
        bool swipes = !area.Parts.Contains(p);
        if (swipes) { area.List.Show(p); Win.Mark(area); Win.Settle(); p = area.Find(name); }
        var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
        await Tap(b.X + b.W / 2.0, b.Y + b.H / 2.0, wait);
    }

    /// <summary>A phone's back key or back gesture: a keyboard's key would put the touch controls away.</summary>
    async Task Back() { GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest); await Frames(8); }

    /// <summary>What the server answers to the cube that was asked for.</summary>
    async Task Answer()
    {
        await Until(() => !Palette.FocusActive, "the list is read");
        await Frames(4);
        if (session.CubeCraft.Current?.RequestPending == true && Palette.Holder.FindByIndex(Palette.ShownRow + 1) is { } asked) session.CubeCraft.SetCraftItem(asked.Info);
        await Seconds(0.4);
    }

    // ---- what shows

    enum Shows { Nothing, Strip, List }
    async Task Expect(string when, Shows shows)
    {
        await Frames(4);
        if (Win is not { } w) throw new InvalidOperationException(when + ": the phone's palette is not there");
        w.Settle();
        var now = w.Open ? Shows.List : w.Strip.Hidden ? Shows.Nothing : Shows.Strip;
        Check(now == shows, $"{when}: {now} shows, not {shows}");
        Check(PhoneWindows.HasScreen == (shows == Shows.List) || shows == Shows.Nothing, $"{when}: the screen is {(PhoneWindows.HasScreen ? "" : "not ")}the page's");
    }

    /// <summary>The strip lies on no part of the HUD, no button, and not in the middle of the screen.</summary>
    void Free(string when)
    {
        var r = Win.Strip.Box;
        var box = new Rect2(r.X, r.Y, r.W, r.H);
        GD.Print($"phone furniture {when}: strip {r}, piece {Win.Piece} px = {Win.Piece * 25.4 / Win.M.Screen.Dpi:0.0} mm, taken {string.Join(" ", Field<List<PhoneRect>>("furnitureTaken"))}");
        var touch = Field<TouchLayout>("touchLayout");
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touch.Radius(b) is > 0f and var radius)
            {
                var at = new Vector2(touch.X(b), touch.Y(b));
                Check(at.DistanceTo(at.Clamp(box.Position, box.End)) >= radius, $"{when}: {b} lies under the strip");
            }
        var stick = new Vector2(touch.StickX, touch.StickY);
        Check(stick.DistanceTo(stick.Clamp(box.Position, box.End)) >= touch.StickRadius, when + ": the stick lies under the strip");
        Check(new Rect2(Vector2.Zero, Wanted).Encloses(box), $"{when}: {box} is not whole on the screen");
        Check(!box.HasPoint((Vector2)Wanted * .5f) && box.Position.Y > Wanted.Y * .5f, $"{when}: {box} is where is built");
        foreach (var part in Enum.GetValues<TouchHudPart>())
            if (part >= TouchHudPlaces.FirstPlaced && part is not (TouchHudPart.KillCount or TouchHudPart.EventEntrance)
                && Call("TouchPlaceBox", part) is Rect2 { Size.X: > 0f } p && MovieDialog.IsViewShown(Call("TouchPartMovie", part) as MovieDialog))
                Check(!p.Intersects(box), $"{when}: {part} {p} lies under {box}");
        if (House is { } h) { h.Settle(); if (!h.BuildRow.Hidden) Check(!h.BuildRow.Box.Meets(r), $"{when}: the row {h.BuildRow.Box} lies over the strip {r}"); }
        Apart(when);
    }

    /// <summary>The least room in millimetres between undo or redo and what a thumb taps for something else.</summary>
    const double ApartMm = 5;

    /// <summary>Undo and redo are as large as a finger and stand clear of every button that places, turns, removes, closes or fights,
    /// so that none is hit in place of another; beside them on the strip are only the pieces and the list, which change nothing in the house.</summary>
    void Apart(string when)
    {
        double mm = 25.4 / Win.M.Screen.Dpi;
        var touch = Field<TouchLayout>("touchLayout");
        foreach (string name in new[] { "undo", "redo" })
        {
            if (Win.Strip.Find(name) is not { } part)
            {
                // only where the hand and the list leave no room for the two
                var (hand, list) = (Win.Strip.Find("hand").Box, Win.Strip.Find("list").Box);
                Check(Win.Strip.Box.W < hand.W + list.W + 2 * Win.M.Button + 5 * Win.M.Gap && Win.Strip.Find("undo") == null && Win.Strip.Find("redo") == null, $"{when}: {name} is not there");
                GD.Print($"phone furniture {when}: no room for {name}");
                continue;
            }
            Check(part.Box.W >= Win.M.Button && part.Box.H >= Win.M.Button && part.Box.W * mm >= 6.95, $"{when}: {name} {part.Box} is under a finger's size");
            var (least, of) = (double.MaxValue, "");
            void Of(string what, double pixels) { if (pixels * mm < least) (least, of) = (pixels * mm, what); }
            var me = new Rect2(part.Box.X, part.Box.Y, part.Box.W, part.Box.H);
            for (var b = TouchButton.Slot1; b <= TouchButton.Cancel; b++)
                if (touch.Radius(b) is > 0f and var radius) { var at = new Vector2(touch.X(b), touch.Y(b)); Of(b.ToString(), at.DistanceTo(at.Clamp(me.Position, me.End)) - radius); }
            var stick = new Vector2(touch.StickX, touch.StickY);
            Of("stick", stick.DistanceTo(stick.Clamp(me.Position, me.End)) - touch.StickRadius);
            if (House is { } h) { h.Settle(); if (!h.BuildRow.Hidden) foreach (var p in h.BuildRow.Parts.Where(p => p.Tap != null)) Of("row " + p.Name, Between(me, p.Box)); }
            string keys = House is { BuildRow: { Hidden: false } row } ? string.Join(", ", row.Parts.Where(p => p.Tap != null).Select(p => $"{p.Name.Replace("$s_construct_slot_", "")} {Between(me, p.Box) * mm:0}")) : "none";
            GD.Print($"phone furniture {when}: {name} {part.Box.W * mm:0.0} x {part.Box.H * mm:0.0} mm, nearest other button {of} at {least:0.0} mm; the build keys at (mm) {keys}");
            Check(least >= ApartMm, $"{when}: {name} is only {least:0.0} mm from {of}");
        }
    }

    static double Between(Rect2 a, PhoneRect b)
    {
        double x = Math.Max(0, Math.Max(b.X - a.End.X, a.Position.X - b.Right)), y = Math.Max(0, Math.Max(b.Y - a.End.Y, a.Position.Y - b.Bottom));
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>What gives the screen back to the strip (a list's or a question's button) is not where undo and redo then stand: a second tap there hits neither.
    /// They also take no tap in the first moment.</summary>
    void Beside(string what, Rect2 box, double least = ApartMm)
    {
        double mm = 25.4 / Win.M.Screen.Dpi;
        foreach (var part in steps)
        {
            double at = Between(new Rect2(box.Position, box.Size), part.Box) * mm;
            GD.Print($"phone furniture: {what} {box} is {at:0.0} mm from {part.Name}");
            Check(at >= least, $"{what} is only {at:0.0} mm from {part.Name}");
        }
    }
    List<PhonePart> steps = [];

    async Task Look(string name, bool measure = true)
    {
        await Seconds(0.3);
        Win?.Settle();
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        shots++;
        if (shotDir != null)
        {
            using var seen = GetViewport().GetTexture().GetImage();
            seen.SavePng(Path.Combine(shotDir, $"{shots:00}-{tag.Trim()}{(tag.Length > 0 ? "-" : "")}{name}.png"));
        }
        if (!measure || Win is not { } w) return;
        // the strip lets the world through, whose lines are none of its: measured over a plain ground
        var ground = new CanvasLayer { Layer = -1 };
        ground.AddChild(new ColorRect { Color = new Color(0.35f, 0.42f, 0.4f), Size = GetViewport().GetVisibleRect().Size, MouseFilter = Control.MouseFilterEnum.Ignore });
        AddChild(ground);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        ground.QueueFree();
        var c = PhoneMeasure.Of(w, Canvas.Set.Ink, Canvas.Set.Art, image);
        GD.Print($"phone furniture {tag}{name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        // the strip lies where there is room, not from edge to edge
        // where the controls leave it no more it has its pictures only: the name is what a held finger says then
        bool pictures = !w.Strip.Hidden && w.Strip.Find("in hand") is { Shows: not null } && w.Strip.Find("list") != null && w.Strip.Find("hand") is { Hold: not null, Texts.Count: 0 } hand
            && hand.Box.W == hand.Box.H;
        foreach (var f in c.Faults.Where(f => !f.Contains("strip / area: begins at") && !f.Contains("strip / area: ends at") && !(pictures && f == "window: nothing to measure"))) Check(false, $"{name}: {f}");
        double least = (Wanted.Y * 25.4 / w.M.Screen.Dpi < 60 ? 6.4 : 7) / 25.4 * w.M.Screen.Dpi - 1;
        foreach (var a in w.Areas.Where(a => !a.Hidden))
            foreach (var p in a.Parts.Concat(a.List?.Parts ?? []).Where(p => p.Tap != null))
                Check(p.Box.W >= least && p.Box.H >= least, $"{name}: {p.Name} {p.Box} is under 7 mm");
        foreach (var p in (w.Open ? w.Goods.List.Parts : w.Strip.Parts).Where(p => p.Slot >= 0)) Check(p.Box.W * 25.4 / w.M.Screen.Dpi >= 8.95, $"{name}: {p.Name} {p.Box} is under 9 mm");
    }

    async Task Build(bool on)
    {
        session.CubeCraft.Set(on ? 1 : 0, 0, null, false);
        await Until(() => PaletteOpen == on, $"the palette is {(on ? "open" : "closed")}");
        await Seconds(0.6);
        if (on) await Answer();
    }

    /// <summary>Some pieces placed before, for the strip.</summary>
    void PlacedBefore(params int[] rows) { foreach (int row in rows) if (Palette.Holder.FindByIndex(row) is { } c) Palette.Holder.Palette.AddHead(CubePalette.RecentBox, c.ItemId); Win?.RecentChanged(); }

    // ---- every form in one language

    async Task Looks()
    {
        await Build(true);
        await Expect("building", Shows.Strip);
        await Look("strip-first");
        Free("first");
        PlacedBefore(3, 9, 14, 20, 27, 33);
        await Look("strip");
        Free("strip");
        await Tap(Win.Strip, "list");
        await Expect("list", Shows.List);
        await Look("list");
        await Tap(Win.Filters, "order");
        await Look("order");
        await Back();
        await Tap(Win.Filters, "main category", 0.6);
        if (!Win.Popup.Hidden) { await Look("main"); Win.ClosePopup(); }
        // the longest of the lists of categories
        foreach (var c in Palette.MainCategories.Skip(1).ToArray()) { Palette.OnCallback("onMainCategoryChange", [c.Id]); await Answer(); await Look("main" + c.Id); }
        foreach (var t in Palette.Types.Skip(1).ToArray())
        {
            await Tap(Win.Types, "type " + t.Id);
            await Answer();
            await Look("type" + t.Id);
        }
        await Tap(Win.Types, "type " + Palette.Types[0].Id);
        await Answer();
        await Tap(Win.Goods, "piece 5");
        await Answer();
        await Look("chosen");
        await Tap(Win.Filters, "usable");
        await Answer();
        await Look("usable");
        await Tap(Win.Filters, "owned");
        await Answer();
        await Look("nothing");
        await Tap(Win.Filters, "owned");
        await Tap(Win.Bar, "close");
        await Expect("closed", Shows.Strip);
        await Build(false);
    }

    /// <summary>The movie as a PC, a tablet and a phone with the original windows have it.</summary>
    async Task Pc()
    {
        await Build(true);
        Check(Win == null, "the phone's window opens");
        await Look("palette", false);
        Palette.OnCallback("onSubCategoryChange", [(uint)Palette.SubCategories[3].Id]);
        await Answer();
        await Look("category", false);
        await Build(false);
        await Look("closed", false);
    }

    // ---- what happens

    async Task Walk()
    {
        var clock = Stopwatch.StartNew();
        session.CubeCraft.Set(1, 0, null, false);
        await Until(() => PaletteOpen, "the palette opens");
        await Answer();
        await Expect("building", Shows.Strip);
        Free("building");
        Check(Win.Strip.Find("in hand") != null, "the piece in the hand shows");
        PlacedBefore(3, 9, 14, 20, 27, 33);
        await Look("strip");
        Free("with pieces");
        await Rest("strip");
        steps = Win.Strip.Parts.Where(p => p.Name is "undo" or "redo").ToList();
        Check(steps.Count == 2 && steps.All(p => p.Off), "undo and redo are there, both grey without a step");

        clock.Restart();
        var open = Win.Strip.Find("list").Box;
        Finger(0, open.X + open.W / 2.0, open.Y + open.H / 2.0, true); await Frames(2);
        clock.Restart();
        Finger(0, open.X + open.W / 2.0, open.Y + open.H / 2.0, false);
        await Until(() => Win.Open, "a tap opens the list");
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print($"phone furniture: first open {clock.Elapsed.TotalMilliseconds:0} ms, {Palette.Holder.Cubes.Count} pieces, {Win.Goods.List.Parts.Count} parts");
        await Seconds(0.6);
        await Expect("list", Shows.List);
        await Look("list");
        await Rest("list");
        await Swipe();
        await Rest("list after a swipe");

        // a piece: a tap asks for it, a second one goes back to the house with it
        Win.Goods.List.Scroll.Jump(0); Win.Mark(Win.Goods);
        await Tap(Win.Goods, "piece 5");
        Check(Palette.ShownRow == 5, $"the sixth piece is chosen, not {Palette.ShownRow}");
        await Answer();
        await Look("chosen");
        // the list's "use" lies where the strip comes back: the strip's undo and redo wait a moment then
        if (Win.Bar.Find("close") is { } shut) Beside("the list's cross", new Rect2(shut.Box.X, shut.Box.Y, shut.Box.W, shut.Box.H)); else Check(false, "the list has no cross");
        int item = Palette.Holder.Cubes[5].ItemId;
        Check(session.CubeCraft.Current.Item?.ItemId == item, "it is in the hand");
        await Tap(Win.Details, "use");
        await Expect("use", Shows.Strip);
        await Look("used");

        // the back key: a menu, the list, then the building
        await Tap(Win.Strip, "hand");
        await Expect("the hand's button", Shows.List);
        await Tap(Win.Filters, "order");
        Check(!Win.Popup.Hidden, "the orders open");
        await Back();
        Check(Win.Popup.Hidden, "the back key closes the orders");
        await Expect("the first back", Shows.List);
        await Back();
        await Expect("the second back", Shows.Strip);
        int off = 0;
        var end = Palette.CraftModeOff;
        Palette.CraftModeOff = () => off++;
        await Back();
        Check(off == 1, $"the third back asks to end the building {off} times");
        Palette.CraftModeOff = end;

        // the search, typed
        await Tap(Win.Strip, "list");
        int all = Palette.Holder.Cubes.Count;
        string word = Palette.Holder.Cubes[7].Name;
        await Tap(Win.Bar, "search");
        Check(Win.Searching, "a tap on the search field gives it the keyboard");
        foreach (char ch in word) { Input.ParseInputEvent(new InputEventKey { Unicode = ch, Pressed = true, Keycode = Key.Unknown }); await Frames(1); }
        await Seconds(0.8);
        await Answer();
        Check(Win.SearchText == word && Palette.Filter.Text == word, $"'{Win.SearchText}' is written and '{Palette.Filter.Text}' searched, not '{word}'");
        Check(Palette.Holder.Cubes.Count is > 0 and var found && found < all, $"{Palette.Holder.Cubes.Count} of {all} are found");
        await Look("search");
        TouchDisplay.TestKeyboard = Wanted.Y * 0.48f;       // the system's keyboard is up: one press for it, the next for the list
        await Back();
        TouchDisplay.TestKeyboard = 0;
        Check(!Win.Searching, "the back key leaves the search");
        await Expect("back from the search", Shows.List);
        await Tap(Win.Bar, "clear search");
        await Answer();
        Check(Palette.Holder.Cubes.Count == all, "the cross shows them all again");

        // everything else that opens takes its place
        await Controls(1);
        await Expect("the menu", Shows.Nothing);
        await Controls(0);
        await Expect("the menu closed", Shows.Strip);
        await Controls(2);
        await Expect("the map", Shows.Nothing);
        await Controls(0);
        if (House is { } house)
        {
            house.OpenPage(true);
            await Frames(6);
            Win.OpenList(true);
            await Frames(6);
            Check(!house.Open, "the house's page stays over the list");
            house.OpenPage(true);
            await Expect("the house's page", Shows.Nothing);
            await Frames(4);
            Check(!Win.Open, "the list stays under the house's page");
            house.OpenPage(false);
            await Expect("the house's page closed", Shows.Strip);
        }

        // the build mode's own button asks as on a PC, once
        if (House is { } row)
        {
            row.Settle();
            var place = row.BuildRow.Find("$s_construct_slot_place").Box;
            await Tap(place.X + place.W / 2.0, place.Y + place.H / 2.0, 0.05);
            await Tap(place.X + place.W / 2.0, place.Y + place.H / 2.0, 0.6);
            var question = MessageBoxLayer.Instance?.Controller?.CurrentBox;
            GD.Print($"phone furniture: two quick taps on the place button ask \"{question?.Msg}\", price {Palette.Holder.Selected?.SalePrice}");
            Check(question != null, "a piece that costs something asks first");
            await Look("question", false);
            if (question != null && MessageBoxLayer.NativeWindow is { Laid: { } laid } box)
                for (int n = 0; laid.Find(BoxItem.Button, n) is { } b; n++)
                {
                    var (x, y) = box.PlaceOf(box.Current);
                    var on = MessageBoxLayer.NativeLayer.View.GetGlobalTransformWithCanvas();
                    var from = on * new Vector2((float)(x + b.X * box.Scale), (float)(y + b.Y * box.Scale));
                    Beside($"the question's button {n}", new Rect2(from, on * new Vector2((float)(x + (b.X + b.Width) * box.Scale), (float)(y + (b.Y + b.Height) * box.Scale)) - from), 1);
                }
            if (question != null) await Back();
            await Seconds(0.5);
            Check(MessageBoxLayer.Instance?.Controller?.CurrentBox == null, "one back key and no second question");
        }

        // the left hand, the controls with everything on the screen, and none
        Settings.TouchLeftHanded = true;
        await Seconds(0.8);
        await Expect("left-handed", Shows.Strip);
        Free("left-handed");
        Win.Settle();
        Check(Win.Strip.Find("list").Box.X < Win.Strip.Find("hand").Box.X, "left-handed: the list's button is not at the left");
        await Look("left");
        Settings.TouchLeftHanded = false;
        var compact = Settings.TouchCompactControls;
        Settings.TouchCompactControls = TouchOptions.Mode.Off;
        await Seconds(0.8);
        await Expect("full controls", Shows.Strip);
        await Look("full");
        Free("full controls");
        await Tap(Win.Strip, "list");
        await Expect("full controls, list", Shows.List);
        await Look("full-list");
        await Back();
        Settings.TouchCompactControls = compact;
        await Seconds(0.8);
        await Expect("small controls", Shows.Strip);

        // another text size while the list is open: it is made anew with what was chosen
        await Tap(Win.Strip, "list");
        await Tap(Win.Categories, "category " + Palette.SubCategories[2].Id);
        await Answer();
        await Tap(Win.Goods, "piece 1");
        await Answer();
        var (sub, had, size) = (Palette.Filter.Tag, Palette.Holder.SelectedItemId, Settings.TextSize);
        Settings.TextSize = size == 100 ? 150 : 100;
        await Seconds(1.2);
        await Answer();
        await Expect("another text size", Shows.List);
        Check((Palette.Filter.Tag, Palette.Holder.SelectedItemId) == (sub, had), $"another text size: {Palette.Filter.Tag}, {Palette.Holder.SelectedItemId} chosen, not {sub}, {had}");
        await Look("other-text");
        Settings.TextSize = size;
        await Seconds(1.2);
        await Answer();

        // the build mode ends with the list open, and begins again
        await Expect("still open", Shows.List);
        await Build(false);
        Check(Win == null && !PhoneWindows.HasScreen, "the building is over: the list is still there");
        clock.Restart();
        session.CubeCraft.Set(1, 0, null, false);
        await Until(() => PaletteOpen, "the palette opens again");
        GD.Print($"phone furniture: opened again in {clock.Elapsed.TotalMilliseconds:0} ms");
        await Answer();
        await Expect("again", Shows.Strip);
        await Build(false);

        // a helper in somebody else's house
        Cube("Owner", Own + 1);
        await Build(true);
        await Expect("a helper", Shows.Strip);
        await Tap(Win.Strip, "list");
        await Look("helper");
        await Build(false);
    }

    async Task Controls(int open)
    {
        var m = typeof(HudScene).GetMethod("SetTouchOpen", Private)!;
        m.Invoke(hud, [Enum.ToObject(m.GetParameters()[0].ParameterType, open)]);
        await Seconds(0.4);
    }

    /// <summary>Swipes through the list with a finger: what a frame takes, and how many parts there are at the most.</summary>
    async Task Swipe()
    {
        var list = Win.Goods.List;
        double x = list.View.X + list.View.W / 2.0, low = list.View.Bottom - 40, high = list.View.Y + 40;
        var times = new List<double>();
        long bytes = 0;
        int most = 0;
        var watch = Stopwatch.StartNew();
        async Task Next()
        {
            long b = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            await Frames(1);
            times.Add(watch.Elapsed.TotalMilliseconds);
            bytes += GC.GetAllocatedBytesForCurrentThread() - b;
            most = Math.Max(most, list.Parts.Count);
        }
        for (int i = 0; i < 60; i++) await Next();
        times.Sort();
        double still = times[times.Count / 2];
        times.Clear(); bytes = 0;
        for (int swipe = 0; swipe < 12; swipe++)
        {
            Finger(0, x, low, true); await Next();
            for (int i = 1; i <= 6; i++) { double y = low + (high - low) * i / 6; Drag(x, y, (high - low) / 6); await Next(); }
            Finger(0, x, high, false);
            for (int i = 0; i < 24; i++) await Next();
        }
        int frames = times.Count;
        times.Sort();
        GD.Print($"phone furniture swipe: {frames} frames, median {times[frames / 2]:0.0} ms (at rest {still:0.0}), 99% {times[frames * 99 / 100]:0.0}, worst {times[^1]:0.0}; {bytes / frames / 1024} KB a frame; {most} parts; at {list.Scroll.Offset} of {list.Content}");
        Check(list.Scroll.Offset > list.View.H * 3, "the swipes move the list");
        Check(most < 260, $"{most} parts are laid out");
        await Look("swiped");
    }

    /// <summary>At rest it makes nothing and draws nothing.</summary>
    async Task Rest(string when)
    {
        await Seconds(1.2);
        var tick = (Action<double>)typeof(HudScene).GetMethod("TickCubePalette", Private)!.CreateDelegate(typeof(Action<double>), hud);
        for (int i = 0; i < 50; i++) tick(0.001);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) tick(0.001);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(bytes == 0, $"{when} at rest: {bytes} bytes in 1000 frames");
        Check(!Win.Dirty, $"{when} at rest: something waits to be drawn: {string.Join(", ", Win.Areas.Where(a => a.Stale || a.Dirty || a.Reframed || a.ChangedSlots.Count > 0).Select(a => $"{a.Name} {a.Stale} {a.Dirty} {a.Reframed} {a.ChangedSlots.Count}"))}");
        int marks = 0;
        var changed = Win.Changed;
        Win.Changed = () => { marks++; changed?.Invoke(); };
        await Frames(120);
        Win.Changed = changed;
        Check(marks == 0, $"{when} at rest: drawn again {marks} times in 120 frames");
        GD.Print($"phone furniture {when} at rest: {bytes} bytes, {marks} draws");
    }

    // ---- what the whole list and many opens cost

    /// <summary>What is alive: the engine's objects and nodes, those out of the tree, the handlers that hear the house, and the item pictures.</summary>
    (long Objects, long Nodes, long Orphans, int Handlers, int Pictures) Alive()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        static long Of(Performance.Monitor m) => (long)Performance.GetMonitor(m);
        int handlers = 0;
        foreach (var o in new object[] { session, session.CubeMap, session.CubeCraft, hud, Field<UiModel>("hudModel"), Field<UiModel>("hudModel").Player })
            for (var t = o.GetType(); t != null && t.Namespace?.StartsWith("Ms2", StringComparison.Ordinal) == true; t = t.BaseType)
                foreach (var f in t.GetFields(Private | BindingFlags.DeclaredOnly))
                    if (f.GetValue(o) is Delegate d) handlers += d.GetInvocationList().Length;
        return (Of(Performance.Monitor.ObjectCount), Of(Performance.Monitor.ObjectNodeCount), Of(Performance.Monitor.ObjectOrphanNodeCount), handlers, Field<UiAssets>("assets").LiveImageCount);
    }

    /// <summary>The list from its first piece to the last one and back by swipes: no picture is read by the frame's own thread, and the
    /// pictures that went by are let go. Then it and the building open and end many times, which leaves nothing.</summary>
    async Task Cost()
    {
        await Build(true);
        await Tap(Win.Strip, "list");
        await Expect("list", Shows.List);
        await Seconds(1);
        var assets = Field<UiAssets>("assets");
        var list = Win.Goods.List;
        double x = list.View.X + list.View.W / 2.0, low = list.View.Bottom - 20, high = list.View.Y + 20;
        var start = Alive();
        int decodes = assets.ImageDecodes, read = assets.ImagesRead, most = 0;
        long held = 0;
        async Task To(bool end)
        {
            var (from, to) = end ? (low, high) : (high, low);
            for (int swipe = 0; swipe < 700 && list.Scroll.Offset != (end ? list.Scroll.Max : 0); swipe++)
            {
                Finger(0, x, from, true); await Frames(1);
                for (int i = 1; i <= 4; i++) { Drag(x, from + (to - from) * i / 4, (to - from) / 4); await Frames(1); }
                Finger(0, x, to, false);
                for (int i = 0; i < 8; i++) { await Frames(1); most = Math.Max(most, list.Parts.Count); held = Math.Max(held, assets.RecentImageBytesHeld); }
            }
            Check(list.Scroll.Offset == (end ? list.Scroll.Max : 0), $"the swipes come to the list's {(end ? "end" : "begin")}: {list.Scroll.Offset} of {list.Scroll.Max}");
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!Canvas.AllDrawn && wait.ElapsedMilliseconds < 10000) await Frames(1);
            GD.Print($"phone furniture cost: at the {(end ? "end" : "begin")} every picture stands after {wait.ElapsedMilliseconds} ms");
            Check(Canvas.AllDrawn, "the pictures arrive");
            await Seconds(2);
            await Look(end ? "end" : "begin");
        }
        await To(true);
        await To(false);
        var after = Alive();
        GD.Print($"phone furniture cost: {Palette.Holder.Cubes.Count} pieces, {assets.ImageDecodes - decodes} pictures read in a frame, {assets.ImagesRead - read} by the readers, " +
                 $"{most} parts at the most, {held >> 20} MB of pictures at the most; alive before {start}, after {after}");
        Check(assets.ImageDecodes == decodes, $"{assets.ImageDecodes - decodes} pictures are read and decoded in a frame of a swipe");
        Check(held <= UiAssets.RecentImageBytes, $"{held} bytes of pictures are held");
        await Tap(Win.Bar, "close");
        await Expect("closed", Shows.Strip);
        // the shared store of recent pictures keeps them up to its budget; with a small one only the window could still hold them
        assets.RecentBudget = 1 << 20;
        Win.OpenList(true); await Seconds(1); Win.OpenList(false); await Seconds(1);
        var small = Alive();
        assets.RecentBudget = UiAssets.RecentImageBytes;
        GD.Print($"phone furniture cost: with a small store {small}");
        Check(small.Pictures < start.Pictures + 120, $"the window holds {small.Pictures} pictures after the swipes, {start.Pictures} before");

        async Task Opens(string what, Func<Task> once)
        {
            for (int i = 0; i < 3; i++) await once();
            await Seconds(1);
            var before = Alive();
            for (int i = 0; i < 20; i++) await once();
            await Seconds(1);
            var now = Alive();
            GD.Print($"phone furniture cost: {what} 20 times: before {before}, after {now}");
            Check(now.Nodes <= before.Nodes && now.Orphans <= before.Orphans && now.Handlers <= before.Handlers, $"{what} 20 times leaves nodes or handlers: {before} -> {now}");
            Check(now.Objects - before.Objects < 20, $"{what} 20 times leaves {now.Objects - before.Objects} objects");
        }
        await Opens("the list opens and closes", async () => { Win.OpenList(true); await Frames(6); Win.OpenList(false); await Frames(4); });
        await Opens("the building begins and ends", async () => { await Build(false); await Build(true); });
        await Build(false);
    }
}

using System;
using System.Collections.Generic;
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

/// <summary>The house on a phone (<see cref="PhoneHouseWindow"/>) in place of the windows the client opens by itself in a house: the
/// owner's words on a card that is clear of everything else, the page with its tabs, the build mode's row, for the owner, a guest and a
/// looked at blueprint, with real touches; and the drawn parts measured (<see cref="PhoneMeasure"/>).
/// <c>--size WxH --text 100..150 --part walk|looks|keys|lab --shot-dir D --hands</c>; "looks" opens every form in each language the data has,
/// "keys" the lists of keys of the build mode and the free camera, "lab" a Design Lab room with its project window.</summary>
public partial class PhoneHomeCheck : Node
{
    public override void _Ready()
    {
        var size = new Vector2I(3120, 1440);
        if (MailWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TouchMode = TouchOptions.Mode.On;
        TouchDisplay.TestDevice = true;
        if (GameOptions.LanguagePickNeeded) GameOptions.ConfirmLanguage(GameOptions.PreselectedLanguage);
        Settings.TouchHelpRead = true;
        Settings.TextSize = int.Parse(MailWindowCheck.Arg("--text") ?? "100");
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PhoneHomeDriver { Name = "PhoneHomeDriver", Wanted = size });
    }
}

public partial class PhoneHomeDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const long Own = 7001;
    const int HomeField = 62000000;
    const string ShortWords = "Mind the step", LongWords = "Welcome to my house! Feel free to look around, sit down at the piano and leave a line in the book before you go home again.";
    public Vector2I Wanted;
    readonly List<string> fails = new();
    LiveSession session;
    HudScene hud;
    string shotDir, tag = "";
    int shots;

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print($"phone home FAIL: {tag}{what}"); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> done, string what, int frames = 300)
    {
        for (int i = 0; i < frames; i++) { if (done()) return true; await Frames(1); }
        Check(false, what);
        return false;
    }
    T Field<T>(string name) => typeof(HudScene).GetField(name, Private)?.GetValue(hud) is T t ? t : default;
    MovieDialog Movie(string name) => Field<MovieDialog>(name);
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);
    void Cube(string name, object value) => typeof(CubeMapInfo).GetProperty(name)!.SetValue(session.CubeMap, value);

    PhoneHouseWindow House => Field<PhoneHouseWindow>("phoneHouse");
    PhoneHouseCanvas Canvas => Movie("phoneHouseMovie")?.View?.Native as PhoneHouseCanvas;

    public override void _Ready()
    {
        shotDir = MailWindowCheck.Arg("--shot-dir");
        _ = Guarded();
    }

    async Task Guarded()
    {
        try
        {
            if (MailWindowCheck.Arg("--part") == "looks")
            {
                var only = MailWindowCheck.Arg("--langs")?.Split(',');
                // the languages the data has no choice of too: our own texts are there, and the client's where the data has them
                if (only != null) typeof(GameOptions).GetField("offered", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, Enumerable.Range(0, 8).ToArray());
                for (int i = 0; i < 8; i++)
                {
                    string name = GameOptionLocale.StringDirectory(i);
                    if (only != null && !only.Contains(name) || !GameOptions.CanSwitchLanguage(i)) continue;
                    tag = name + " ";
                    GameOptions.SwitchLanguageNow(i);
                    if (await Enter()) await Looks(name);
                }
            }
            else if (await Enter()) await (MailWindowCheck.Arg("--part") switch { "keys" => Keys(), "lab" => Lab(), _ => Walk() });
        }
        catch (Exception e) { Check(false, e.ToString()); }
        Check(shots > 0, "nothing was looked at");
        if (LiveSession.Instance == session && !session.IsInsideTree())
        {
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
        }
        GD.Print("phone home: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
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
        session.CubeMap.SetMessage(LongWords);
        session.CubeMap.SetArchitectScores(3, 128);
        session.CubeMap.SetBalance(1234567, 890);
        if (InLab)
        {
            ((FieldEntry)typeof(LiveSession).GetField("fieldEntry", Private)!.GetValue(session)).Enter(new RequestFieldEnter(0,
                Ms2.Formats.World.DesignLabField.MapId, 0, Ms2.Formats.World.DesignLabField.GameMakerInstanceType, 0, 0, default, default, 0));
            Field<UiModel>("hudModel").HasLocalPlayer = true;
            Call("OpenGameMakerOnEntry");
            await Seconds(.3);
            Check(House == null, "a guest of the room has the builder's button");
            Builder(true);
        }
        else Windows();
        // the game start opens the daily missions: a window over all of this
        await Seconds(1);
        if ((bool)typeof(HudScene).GetProperty("DailyMissionOpen", Private)!.GetValue(hud)!) Call("ToggleDailyMission");
        await Seconds(1);
        return true;
    }

    /// <summary>The server names the room's builder with the field.</summary>
    void Builder(bool on) => session.Construction.Apply(new GameEventMessage((byte)(on ? 0 : 2), [], on ? [] : [7], false)
        { ConstructionEvents = on ? [new MassiveConstructionEvent(7, [(uint)Ms2.Formats.World.DesignLabField.MapId], 1, [Own])] : [] });

    static bool InLab => MailWindowCheck.Arg("--part") == "lab";

    void Windows() { Call("OpenHomeInfo"); Call("OpenHomeMenu"); Call("OpenHousingPointOnEntry"); }

    // ---- fingers

    Vector2 Event(double x, double y) => GetWindow().GetFinalTransform().AffineInverse() * new Vector2((float)x, (float)y);
    void Finger(int index, double x, double y, bool down) => Input.ParseInputEvent(new InputEventScreenTouch { Index = index, Position = Event(x, y), Pressed = down });

    async Task Tap(double x, double y, double wait = 0.4)
    {
        Finger(0, x, y, true); await Frames(3);
        Finger(0, x, y, false); await Frames(3);
        await Seconds(wait);        // the next tap there is not a second one
    }

    async Task Tap(PhoneArea area, string name, double wait = 0.4)
    {
        House.Settle();
        if (area.Find(name) is not { } p) { Check(false, $"{name} is not there: {string.Join(", ", area.Parts.Concat(area.List?.Parts ?? []).Select(q => q.Name))}"); return; }
        bool swipes = !area.Parts.Contains(p);
        if (swipes) { area.List.Show(p); House.Mark(area); House.Settle(); p = area.Find(name); }
        var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
        await Tap(b.X + b.W / 2.0, b.Y + b.H / 2.0, wait);
    }

    /// <summary>A phone's back key or back gesture: a keyboard's key would put the touch controls away.</summary>
    async Task Back() { GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest); await Frames(8); }

    // ---- what shows

    static readonly string[] Movies = ["homeInfoMovie", "homeMenuMovie", "housingPointMovie"];
    static bool Drawn(MovieDialog m) => m != null && GodotObject.IsInstanceValid(m) && !m.Released && m.IsVisibleInTree() && !m.Folded;
    void Expect(string when, bool drawn, params string[] names) { foreach (var name in names) Check(Drawn(Movie(name)) == drawn, $"{when}: {name} is {(drawn ? "away" : "on the screen")}"); }

    enum Shows { Nothing, Card, Row, Page }
    async Task Expect(string when, Shows shows, bool movies = false)
    {
        await Frames(4);
        if (House is not { } h) throw new InvalidOperationException(when + ": there is no page");
        h.Settle();
        var now = !h.Page.Hidden ? Shows.Page : !h.BuildRow.Hidden ? Shows.Row : !h.Card.Hidden ? Shows.Card : Shows.Nothing;
        Check(now == shows, $"{when}: {now} shows, not {shows}");
        if (now != shows) GD.Print($"phone home: button {h.M.Button}, gap {h.M.Gap}, room {Field<PhoneRect>("phoneHouseCardRoom")}, taken {string.Join(" ", Field<List<PhoneRect>>("phoneHouseTaken"))}");
        Expect(when, movies, Movies);
    }

    /// <summary>The full controls: the house's windows are the original's, and while the build mode is on the row is there beside them, for it
    /// has only keys.</summary>
    async Task FullBuild(string when)
    {
        await Build(true);
        await Expect(when, Shows.Row, movies: true);
        Free(when, House.BuildRow.Box, false);
        var row = Boxed("PhoneHouseBox");
        // a phone has its strip in the palette's place, a tablet the palette
        var strip = Boxed("PhoneFurnitureBox");
        Check(!strip.Intersects(row), $"{when}: the strip {strip} lies under the row {row}");
        foreach (var movie in Movies.Append(strip.Size.X > 0f ? null : "cubePaletteMovie").Append("constructHelpMovie").Where(n => n != null))
        {
            var box = Seen(movie);
            GD.Print($"phone home {when}: {movie} {box}, the row {row}");
            Check(box.Size.X > 0f && !box.Intersects(row), $"{when}: {movie} is not there or lies under the row");
        }
        ChatLine(when);
        await Look(when.Replace(' ', '-'));
        int asked = 0;
        var real = House.CraftTapped;
        House.CraftTapped = () => asked++;
        await Tap(House.BuildRow, "craft");
        House.CraftTapped = real;
        Check(asked == 1, $"{when}: the row's first button asked {asked} times for the end");
        await Build(false);
        await Frames(4);
        Check(House == null, when + ": the row is still there");
        Expect(when + " over", true, Movies);
    }

    /// <summary>No part of the HUD and no button lies under a box.</summary>
    void Free(string when, PhoneRect r, bool overParts)
    {
        var box = new Rect2(r.X, r.Y, r.W, r.H);
        var touch = Field<TouchLayout>("touchLayout");
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touch.Radius(b) is > 0f and var radius)
            {
                var at = new Vector2(touch.X(b), touch.Y(b));
                Check(at.DistanceTo(at.Clamp(box.Position, box.End)) >= radius, $"{when}: {b} lies under it");
            }
        var stick = new Vector2(touch.StickX, touch.StickY);
        Check(stick.DistanceTo(stick.Clamp(box.Position, box.End)) >= touch.StickRadius, when + ": the stick lies under it");
        Check(new Rect2(Vector2.Zero, Wanted).Encloses(box), $"{when}: {box} is not whole on the screen");
        bool narrow = Wanted.X < Wanted.Y * 1.4f;       // the row may lie over the quests there
        foreach (var part in Enum.GetValues<TouchHudPart>())
            if (!(narrow && part is (TouchHudPart.Quests or TouchHudPart.QuestStrip)) && part >= TouchHudPlaces.FirstPlaced && part is not (TouchHudPart.KillCount or TouchHudPart.EventEntrance) && (!overParts || part is TouchHudPart.StatBar or TouchHudPart.CastBar)
                && Call("TouchPlaceBox", part) is Rect2 { Size.X: > 0f } p && MovieDialog.IsViewShown(Call("TouchPartMovie", part) as MovieDialog))
                Check(!p.Intersects(box), $"{when}: {part} {p} lies under {box}");
    }

    async Task Look(string name, bool measure = true)
    {
        await Seconds(0.25);
        if (House is { } settled) settled.Settle();
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        shots++;
        if (shotDir != null)
        {
            using var seen = GetViewport().GetTexture().GetImage();
            seen.SavePng(Path.Combine(shotDir, $"{shots:00}-{tag.Trim()}{(tag.Length > 0 ? "-" : "")}{name}.png"));
        }
        if (!measure || House is not { } h) return;
        // the card and the build row let the world through, whose lines are none of theirs: measured over a plain ground
        var ground = new CanvasLayer { Layer = -1 };
        ground.AddChild(new ColorRect { Color = new Color(0.35f, 0.42f, 0.4f), Size = GetViewport().GetVisibleRect().Size, MouseFilter = Control.MouseFilterEnum.Ignore });
        AddChild(ground);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        ground.QueueFree();
        var c = PhoneMeasure.Of(h, Canvas.Set.Ink, Canvas.Set.Art, image);
        GD.Print($"phone home {tag}{name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        // it is no window over the whole screen: where it stands is checked by itself; and the row of the build mode has no texts
        foreach (var f in c.Faults.Where(f => !(f.Contains("/ area: begins at") || f.Contains("/ area: ends at") || !h.BuildRow.Hidden && f == "window: nothing to measure") && (h.Note.Hidden || !f.Contains("something of it shows")))) Check(false, $"{name}: {f}");
        foreach (var a in h.Areas.Where(a => !a.Hidden))
            foreach (var p in a.Parts.Concat(a.List?.Parts ?? []).Where(p => p.Tap != null))
            {
                double least = 7 / 25.4 * h.M.Screen.Dpi - 1;
                Check(p.Box.W >= least && p.Box.H >= least, $"{name}: {p.Name} {p.Box} is under 7 mm");
            }
    }

    async Task Controls(int open)
    {
        var m = typeof(HudScene).GetMethod("SetTouchOpen", Private)!;
        m.Invoke(hud, [Enum.ToObject(m.GetParameters()[0].ParameterType, open)]);
        await Seconds(0.4);
    }

    bool PaletteOpen => (bool)typeof(HudScene).GetProperty("CubePaletteOpen", Private)!.GetValue(hud)!;

    async Task Owner(bool own, int mode)
    {
        Cube("Owner", own ? Own : Own + 1);
        Cube("PlotMode", mode);
        foreach (var name in new[] { "homeInfo", "homeMenu", "housingPoint" }) Field<UiController>(name)?.Close();
        await Frames(4);
        Windows();
        await Seconds(0.4);
    }

    async Task Build(bool on)
    {
        session.CubeCraft.Set(on ? 1 : 0, 0, null, false);
        await Until(() => PaletteOpen == on, $"the palette is {(on ? "open" : "closed")}");
        await Seconds(0.6);
    }

    // ---- every form in one language

    async Task Looks(string lang)
    {
        await Expect("card", Shows.Card);
        Free("card", House.Card.Box, false);
        await Look("card");
        await Tap(House.Card, "card");
        await Expect("page", Shows.Page);
        Free("page", House.Page.Box, true);
        foreach (var t in House.Tabs.ToArray())
        {
            await Tap(House.Page, "tab " + t);
            Check(House.Shown == t, $"the tab {t} opens");
            await Look(t.ToString().ToLowerInvariant());
            if (House.Page.List is { } list && list.Content > list.View.H) { list.Scroll.Jump(list.Content - list.View.H); House.Mark(House.Page); await Look(t.ToString().ToLowerInvariant() + "-end"); }
        }
        await Tap(House.Page, "close");
        await Owner(false, 0);
        await Expect("a guest", Shows.Card);
        await Look("guest-card");
        await Tap(House.Card, "card");
        await Look("guest");
        House.OpenPage(false);
        await Owner(true, 0);
        await Build(true);
        await Expect("building", Shows.Row);
        Free("building", House.BuildRow.Box, false);
        await Look("build");
        await Tap(House.BuildRow, "house");
        await Look("build-page");
        House.OpenPage(false);
        await Build(false);
    }

    // ---- what happens

    async Task Walk()
    {
        foreach (var name in Movies) Check(Movie(name) != null, name + " did not open");
        await Expect("closed", Shows.Card);
        Free("closed", House.Card.Box, false);
        Check(House.CardWords == LongWords, "the card says the owner's words");
        await Look("closed");
        foreach (var (open, name) in new[] { (1, "menu"), (2, "map") })
        {
            await Controls(open);
            await Expect(name, Shows.Nothing);
            await Look(name, false);
        }
        await Controls(0);
        await Expect("again", Shows.Card);

        // new words while it shows
        session.CubeMap.SetMessage(ShortWords);
        Call("OnHomeInfoRefresh", LiveSession.HomeInfoRefresh.Notice);
        await Expect("words", Shows.Card);
        Check(House.CardWords == ShortWords, "the new words show");
        Free("words", House.Card.Box, false);
        await Look("words");

        // the page: a finger opens it, the key and the cross close it, and what else opens takes its place
        await Tap(House.Card, "card");
        await Expect("page", Shows.Page);
        Free("page", House.Page.Box, true);
        await Look("tools");
        await Back();
        await Expect("the back key", Shows.Card);
        await Tap(House.Card, "card");
        await Tap(House.Page, "close");
        await Expect("the cross", Shows.Card);
        await Tap(House.Card, "card");
        await Controls(1);
        await Expect("the menu over the page", Shows.Nothing);
        await Controls(0);
        await Expect("the page closed by the menu", Shows.Card);
        await Tap(House.Card, "card");

        // the stick beside the open page
        var touch = Field<TouchLayout>("touchLayout");
        var reader = Field<TouchReader>("touchReader");
        Finger(1, touch.StickX, touch.StickY, true); await Frames(3);
        Input.ParseInputEvent(new InputEventScreenDrag { Index = 1, Position = Event(touch.StickX + touch.StickRadius * .8f, touch.StickY), Relative = Vector2.One });
        await Frames(4);
        Check(reader.StickHeld, "the stick works beside the page");
        await Expect("walking", Shows.Page);
        Finger(1, touch.StickX, touch.StickY, false); await Frames(4);

        // a tap calls what the movie's click calls: the camera is on, and the button shows it
        bool Camera() => Field<CameraModeHelpDialogController>("cameraModeHelp") is { IsClosed: false };
        await Tap(House.Page, "m_freeCamera");
        Check(Camera(), "the free camera is not on");
        await Expect("the free camera", Shows.Card);
        await Tap(House.Card, "card");
        await Look("camera");
        await Tap(House.Page, "m_freeCamera");
        Check(!Camera(), "the free camera is not off again");

        await Rest();
        if (House is { Open: true }) House.OpenPage(false);

        // the windows opened anew: no frame shows one
        Call("OpenHomeInfo");
        Call("OpenHomeMenu");
        bool seen = false;
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePreDraw);
            seen |= Drawn(Movie("homeInfoMovie")) || Drawn(Movie("homeMenuMovie"));
        }
        Check(!seen, "opened anew: a movie shows");
        await Expect("opened anew", Shows.Card);

        // the controls with everything on the screen, and none: the windows of the original
        var compact = Settings.TouchCompactControls;
        Settings.TouchCompactControls = TouchOptions.Mode.Off;
        await Seconds(0.8);
        Expect("full controls", true, Movies);
        Check(House == null, "full controls: the page is there");
        await Look("full", false);
        await FullBuild("full building");
        Settings.TouchCompactControls = compact;
        await Seconds(0.8);
        await Expect("small controls again", Shows.Card);
        Settings.TouchMode = TouchOptions.Mode.Off;
        await Seconds(0.8);
        Expect("no controls", true, Movies);
        Settings.TouchMode = TouchOptions.Mode.On;
        await Seconds(0.8);
        await Expect("controls again", Shows.Card);

        Settings.TouchLeftHanded = true;
        await Seconds(0.8);
        await Expect("left-handed", Shows.Card);
        Free("left-handed card", House.Card.Box, false);
        await Tap(House.Card, "card");
        Free("left-handed page", House.Page.Box, true);
        await Look("left");
        House.OpenPage(false);
        await Build(true);
        await Expect("left-handed building", Shows.Row);
        Free("left-handed building", House.BuildRow.Box, false);
        await Look("left-build");
        await Build(false);
        Settings.TouchLeftHanded = false;
        await Seconds(0.8);

        // the player dies with the page open, and is up again
        await Tap(House.Card, "card");
        var player = Field<UiModel>("hudModel").Player;
        player.HpCur = 0;
        await Seconds(0.5);
        player.HpCur = player.HpMax;
        await Seconds(0.5);
        if (House is { Open: true }) House.OpenPage(false);
        await Expect("after a death", Shows.Card);

        // somebody else's house
        await Owner(false, 0);
        await Expect("a guest", Shows.Card);
        Check(House.CardWords == ShortWords, "a guest reads the owner's words");
        await Tap(House.Card, "card");
        await Look("guest");
        Check(House.Tabs.Count == 1 && (House.Page.Find("book") != null) == Field<HomeInfoDialogController>("homeInfo").BookShown && House.Page.Find("vote") != null && House.Page.Find("edit") == null, "a guest has the guest's buttons");
        House.OpenPage(false);
        await Owner(true, 2);
        await Look("preview-card");
        await Tap(House.Card, "card");
        await Look("preview");
        House.OpenPage(false);
        foreach (int mode in new[] { 1, 3 })
        {
            await Owner(true, mode);
            await Tap(House.Card, "card");
            await Look("mode" + mode);
            House.OpenPage(false);
        }

        // the build mode: each button gives the palette's key
        await Owner(true, 0);
        await Build(true);
        await Expect("building", Shows.Row);
        Free("building", House.BuildRow.Box, false);
        await Look("build");
        var given = new List<int>();
        var real = House.BuildTapped;
        House.BuildTapped = given.Add;
        var keys = House.BuildRow.Parts.Where(p => p.Tap != null && p.Name != "house").Select(p => p.Name).ToArray();
        foreach (var k in keys) await Tap(House.BuildRow, k, 0.1);
        Check(given.SequenceEqual([0x39, 0x12, 0x13, 0x11, 0x1f, 0x21, 0x2e, 0x1e]), "the row's keys: " + string.Join(",", given.Select(g => g.ToString("x"))));
        House.BuildTapped = real;
        await Tap(House.BuildRow, "house");
        await Expect("the page in the build mode", Shows.Page);
        await Look("build-page");
        Check(House.Page.Find("m_craftMode") is { Look: PhoneLook.CellOn }, "the building mode is on");
        await Back();
        await Expect("the back key in the build mode", Shows.Row);
        await Build(false);

        // the first-use help waits for no one, but does not lie on the card
        Settings.TouchHelpRead = false;
        await Frames(10);
        var help = Field<Rect2>("touchHelpBox");
        Check(help.Size.X > 0f && !help.Intersects(new Rect2(House.Card.Box.X, House.Card.Box.Y, House.Card.Box.W, House.Card.Box.H)), $"the help {help} lies on the card {House.Card.Box}");
        await Look("help", false);
        hud.GuideEvent.ShowSummary(1, 110);
        await Frames(40);
        Check(Field<Rect2>("touchHelpBox").Size.X <= 0f, "guide line: the help lies under it");
        hud.GuideEvent.HideSummary(1);
        await Frames(10);
        Check(Field<Rect2>("touchHelpBox").Size.X > 0f, "guide line: the help is not back after it");
        Settings.TouchHelpRead = true;

        // out of the house with the page open: it goes, and the menu stays
        await Tap(House.Card, "card");
        foreach (var name in new[] { "homeInfo", "homeMenu", "housingPoint" }) Field<UiController>(name)?.Close();
        await Frames(20);
        Check(House == null, "left: the page is still there");
        foreach (var name in Movies) Check(!Drawn(Movie(name)), $"left: {name} is still there");
        await Controls(1);
        Expect("left", true, "gameMenuMovie");
        await Controls(0);
        Expect("left", false, "gameMenuMovie");
    }

    // ---- the two lists of keys

    Rect2 Seen(string movie) => Movie(movie) is { } m && Drawn(m) && m.Host?.Entity is Ms2.Avm2.Flash.AsDisplayObject e
        ? (Rect2)typeof(HudScene).GetMethod("TouchRect", BindingFlags.Static | BindingFlags.NonPublic, [typeof(MovieDialog), typeof(Ms2.Avm2.Flash.AsDisplayObject)])!.Invoke(null, [m, e])! : default;

    /// <summary>One of them stands whole on the screen, its letters are readable, and it is clear of the chat's button, the minimap and the menu.</summary>
    async Task Clear(string when, string movie, float units)
    {
        await Seconds(0.6);
        var box = Seen(movie);
        Check(box.Size.X > 0f, when + ": it is not there");
        if (box.Size.X <= 0f) return;
        float mm = box.Size.X / units * 15f / Field<TouchLayout>("touchLayout").PxPerMm;
        GD.Print($"phone home {when}: {box}, letters {mm:0.00} mm");
        Check(mm >= 1.25f, $"{when}: its letters have {mm:0.00} mm");
        Check(new Rect2(Vector2.Zero, Wanted).Encloses(box), $"{when}: {box} is not whole on the screen");
        foreach (var part in new[] { TouchHudPart.ChatLine, TouchHudPart.Minimap })
            Check(Call("TouchPlaceBox", part) is Rect2 p && !p.Intersects(box), $"{when}: {part} lies under it");
        Check(!Field<Rect2>("touchMenuBox").Intersects(box), when + ": the menu lies under it");
        await Look(when.Replace(' ', '-'), false);
    }

    async Task Keys()
    {
        bool BuildList() => Field<ConstructHelpDialogController>("constructHelp") is { IsClosed: false };
        bool CameraList() => Field<CameraModeHelpDialogController>("cameraModeHelp") is { IsClosed: false };
        void Question() => Field<UgcCubePaletteDialogController>("cubePalette").ToggleConstructHelp();
        foreach (bool left in new[] { false, true })
        {
            string hand = left ? "left " : "";
            Settings.TouchLeftHanded = left;
            await Seconds(0.8);
            await Build(true);
            await Expect(hand + "building", Shows.Row);
            Free(hand + "building", House.BuildRow.Box, false);
            Check(!BuildList(), hand + "building: the list of keys is open by itself");
            if (BuildList()) Question();
            await Frames(4);
            Question();
            await Clear(hand + "build keys", "constructHelpMovie", 302f);
            var at = Seen("constructHelpMovie").GetCenter();
            Finger(1, at.X, at.Y, true); await Frames(3);
            Input.ParseInputEvent(new InputEventScreenDrag { Index = 1, Position = Event(at.X + 200, at.Y), Relative = Vector2.One }); await Frames(3);
            Finger(1, at.X + 200, at.Y, false); await Frames(4);
            Check(BuildList(), hand + "build keys: a finger that turns the camera closes the list");
            await Tap(at.X, at.Y);
            Check(!BuildList(), hand + "build keys: a tap does not close the list");
            await Expect(hand + "building after the list", Shows.Row);

            // one key for a tap, a double one and a held one
            var given = new List<int>();
            var real = House.BuildTapped;
            House.BuildTapped = given.Add;
            foreach (var part in House.BuildRow.Parts.Where(q => q.Tap != null && q.Name != "house").ToArray())
            {
                given.Clear();
                var (x, y) = (part.Box.X + part.Box.W / 2.0, part.Box.Y + part.Box.H / 2.0);
                await Tap(x, y, 0.02);
                await Tap(x, y, 0.45);
                int twice = given.Count;
                given.Clear();
                Finger(0, x, y, true); await Seconds(0.8);
                Finger(0, x, y, false); await Seconds(0.45);
                GD.Print($"phone home {hand}key {part.Name}: {twice} for two quick taps, {given.Count} for a held one");
                Check(twice <= 2 && given.Count <= 1, $"{hand}key {part.Name}: {twice} and {given.Count}");
            }
            House.BuildTapped = real;

            // the controls with everything on the screen while building, and the small ones again
            var compact = Settings.TouchCompactControls;
            Settings.TouchCompactControls = TouchOptions.Mode.Off;
            await Seconds(0.8);
            Check(BuildList() && Movie("constructHelpMovie").Fitted == null, hand + "full controls while building: the list is not at the original's place");
            await Expect(hand + "full controls while building", Shows.Row, movies: true);
            Settings.TouchCompactControls = compact;
            await Seconds(0.8);
            Check(!BuildList(), hand + "small controls while building: the list stays");
            await Expect(hand + "small controls while building", Shows.Row);
            Question();
            await Seconds(0.4);
            await Build(false);
            Check(!BuildList(), hand + "the build mode is over: the list stays");

            hud.SetCameraModeHelp(true);
            await Clear(hand + "camera keys", "cameraModeHelpMovie", 302f);
            var card = House.Card.Box;
            Check(!Seen("cameraModeHelpMovie").Intersects(new Rect2(card.X, card.Y, card.W, card.H)), hand + "camera keys: the card lies under it");
            var tick = (Action)typeof(HudScene).GetMethod("TickPhoneHelps", Private)?.CreateDelegate(typeof(Action), hud) ?? (() => { });
            for (int i = 0; i < 50; i++) tick();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) tick();
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            GD.Print($"phone home {hand}keys at rest: {bytes} bytes");
            Check(bytes == 0, $"{hand}camera keys at rest: {bytes} bytes in 100 frames");
            at = Seen("cameraModeHelpMovie").GetCenter();
            await Tap(at.X, at.Y);
            Check(!CameraList(), hand + "camera keys: a tap does not close the list");
        }
        Settings.TouchLeftHanded = false;
    }

    // ---- a Design Lab room

    Rect2 Boxed(string property) => (Rect2)typeof(HudScene).GetProperty(property, Private)!.GetValue(hud)!;

    /// <summary>The chat's closed line does not show through a window over it, and its button stays.</summary>
    void ChatLine(string when)
    {
        if (Field<PhoneChat>("phoneChat") is not { } chat) return;
        var line = (Rect2)Call("TouchPlaceBox", TouchHudPart.ChatLine)!;
        bool under = Boxed("LabConsoleBox").Intersects(line) || Boxed("BuildKeysHelpBox").Intersects(line);
        Check(chat.StripRect.W <= 0 == under && chat.BubbleDrawn.W > 0, $"{when}: the chat's line under the project window or the list of keys ({chat.StripRect})");
    }

    /// <summary>Nothing of the room lies on another thing of it, the first-use help neither.</summary>
    void Apart(string when)
    {
        var all = new[] { ("the buttons", Boxed("PhoneHouseBox")), ("the project window", Boxed("LabConsoleBox")), ("the strip", Boxed("PhoneFurnitureBox")), ("the help", Field<Rect2>("touchHelpBox")) };
        Check(!Boxed("PhoneHouseBox").Intersects(Boxed("BuildKeysHelpBox")), $"{when}: the buttons and the list of keys lie on each other");
        Check(!Boxed("LabConsoleBox").Intersects(Boxed("BuildKeysHelpBox")), $"{when}: the project window and the list of keys lie on each other");
        ChatLine(when);
        foreach (var (name, box) in all) GD.Print($"phone home {when}: {name} {box}");
        for (int i = 0; i < all.Length; i++)
            for (int k = i + 1; k < all.Length; k++)
                Check(all[i].Item2.Size.X <= 0f || all[k].Item2.Size.X <= 0f || !all[i].Item2.Intersects(all[k].Item2), $"{when}: {all[i].Item1} and {all[k].Item1} lie on each other");
    }

    /// <summary>The room has none of the house's windows: a button begins the build mode, the row does the rest and ends it, and the
    /// first-use help is clear of both and of the project window.</summary>
    async Task Lab()
    {
        Check(Boxed("LabConsoleBox").Size.X > 0f, "the project window is not there");
        foreach (bool left in new[] { false, true })
        {
            string hand = left ? "left " : "";
            Settings.TouchLeftHanded = left;
            Settings.TouchHelpRead = false;
            await Seconds(0.8);
            await Expect(hand + "lab", Shows.Card);
            Free(hand + "lab", House.Card.Box, false);
            Apart(hand + "lab");
            // a tablet has no such help
            Check(Field<Rect2>("touchHelpBox").Size.X > 0f == Field<TouchLayout>("touchLayout").IsCompact, hand + "lab: the first-use help has no place");
            Check(House.Card.Parts.All(p => p.Texts.All(t => !t.Text.EndsWith('…'))), hand + "lab: the button's words are cut off");
            await Look(hand + "lab");
            int asked = 0;
            var real = House.CraftTapped;
            House.CraftTapped = () => asked++;
            await Tap(House.Card, "card");
            Check(asked == 1 && !House.Open, $"{hand}lab: the button asked {asked} times for the build mode");
            await Build(true);
            await Expect(hand + "lab building", Shows.Row);
            Free(hand + "lab building", House.BuildRow.Box, false);
            Apart(hand + "lab building");
            await Look(hand + "lab-build");
            // notice buttons over the health globe: the help goes to another place
            var notices = Field<HighlightGameMenuController>("highlightMenu").Native;
            notices.ShowKinds(0b1110);
            await Frames(10);
            Check(Boxed("NoticeButtonsBox").Size.X > 0f, hand + "lab: the notice buttons do not show");
            Check(Field<Rect2>("touchHelpBox").Size.X > 0f == Field<TouchLayout>("touchLayout").IsCompact, hand + "lab: no first-use help beside the notice buttons");
            Check(!Boxed("NoticeButtonsBox").Intersects(Field<Rect2>("touchHelpBox")), $"{hand}lab: the notice buttons {Boxed("NoticeButtonsBox")} lie on the first-use help {Field<Rect2>("touchHelpBox")}");
            await Look(hand + "lab-notices");
            notices.ShowKinds(0);
            var given = new List<int>();
            var keys = House.BuildTapped;
            House.BuildTapped = given.Add;
            foreach (var k in House.BuildRow.Parts.Where(p => p.Tap != null && p.Name != "craft").Select(p => p.Name).ToArray()) await Tap(House.BuildRow, k, 0.1);
            Check(given.SequenceEqual([0x39, 0x12, 0x13, 0x11, 0x1f, 0x21, 0x2e, 0x1e]), hand + "lab: the row's keys: " + string.Join(",", given.Select(g => g.ToString("x"))));
            House.BuildTapped = keys;
            await Tap(House.BuildRow, "craft");
            Check(asked == 2, $"{hand}lab: the row's first button asked {asked - 1} times for the end");
            House.CraftTapped = real;
            await Build(false);
            await Expect(hand + "lab again", Shows.Card);
        }
        Settings.TouchLeftHanded = false;
        Settings.TouchHelpRead = true;
        // the full controls, as a tablet has them: no window of the room has these buttons
        Settings.TouchCompactControls = TouchOptions.Mode.Off;
        await Seconds(0.8);
        await Expect("lab, full controls", Shows.Card);
        Apart("lab, full controls");
        await Look("lab-full", false);
        await Build(true);
        await Expect("lab building, full controls", Shows.Row);
        Apart("lab building, full controls");
        await Look("lab-full-build", false);
        await Build(false);
        // a lifted thing is carried: that build mode has no buttons
        session.CubeCraft.Set(1, 2, null, false);
        await Expect("lab, carrying", Shows.Nothing);
        session.CubeCraft.Set(0, 2, null, false);
        await Expect("lab, put down", Shows.Card);
        // without the project window: the list of keys stands where the original has it, and beside the window again
        await Build(true);
        var beside = Boxed("BuildKeysHelpBox");
        Field<GameMakerMainDialogController>("gameMaker").Close();
        await Frames(10);
        Check(House != null, "without the project window: the button is gone");
        var alone = Boxed("BuildKeysHelpBox");
        // on a small screen it has given its place to the row, and stays away until the build mode ends
        bool gaveWay = beside.Size.X == 0f;
        Check(!gaveWay || GetViewport().GetVisibleRect().Size.X < 1600f, "the list of keys is gone on a wide screen");
        Check(gaveWay ? alone.Size.X == 0f : alone.Size.X > 0f && alone.Position.X > beside.Position.X + 20f, $"the list of keys keeps its place {alone} without the project window, {beside} with it");
        Call("OpenGameMakerOnEntry");
        await Frames(10);
        Check(Boxed("BuildKeysHelpBox") == beside, $"the project window again: the list of keys is at {Boxed("BuildKeysHelpBox")}, not {beside}");
        await Build(false);
        Builder(false);
        await Frames(10);
        Check(House == null, "no builder any more: the button is there");
        Builder(true);
        await Frames(10);
        ((FieldEntry)typeof(LiveSession).GetField("fieldEntry", Private)!.GetValue(session)).Enter(new RequestFieldEnter(0, HomeField, 0, 0, 0, 0, default, default, 0));
        await Frames(10);
        Check(House == null, "out of the room: the button is there");
    }

    /// <summary>At rest the open page makes nothing and draws nothing.</summary>
    async Task Rest()
    {
        await Seconds(0.6);
        var tick = (Action<double>)typeof(HudScene).GetMethod("TickPhoneHouse", Private)!.CreateDelegate(typeof(Action<double>), hud);
        for (int i = 0; i < 50; i++) tick(0.001);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) tick(0.001);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Check(bytes == 0, $"at rest: {bytes} bytes in 100 frames");
        Check(!House.Dirty, "at rest: something waits to be drawn");
        int marks = 0;
        var changed = House.Changed;
        House.Changed = () => { marks++; changed?.Invoke(); };
        await Frames(60);
        House.Changed = changed;
        Check(marks == 0, $"at rest: drawn again {marks} times in 60 frames");
        GD.Print($"phone home at rest: {bytes} bytes, {marks} draws");
    }
}

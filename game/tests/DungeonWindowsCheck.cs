using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// godot --path game res://tests/dungeon_windows.tscn -- [--phone] [--size 1920x1080] [--scale 50..200] [--text 100|150|200] [--state least|most] [--quick] [--only finder,room,...] [--shot-dir dir]:
/// the dungeon windows of a HudScene without a session, one after the other. On the PC each stands where its movie stands, rests without
/// drawing, survives a close and an open in one frame and a turn of "Original windows" both ways, and closes with the Escape key. With
/// --phone each fills the screen and is measured (<see cref="PhoneMeasure"/>). --scale is the interface size of the options; --quick only opens
/// each once and scrolls it. --rounds 1280x720/150/100,3120x1440/100/200/L,... takes only pictures and measures, one after the other in the
/// same run: screen, interface size, text size and, for a phone, the side of its cut-out. Quits with 0 when every state holds.
/// </summary>
public partial class DungeonWindowsCheck : Node
{
    public static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();
    public static bool Has(string name) => OS.GetCmdlineUserArgs().Contains(name);

    public override void _Ready()
    {
        bool phone = Has("--phone");
        var size = phone ? new Vector2I(3120, 1440) : new Vector2I(1920, 1080);
        if (Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TextSize = int.Parse(Arg("--text") ?? "100");
        UiScale.SetExtraScale(int.Parse(Arg("--scale") ?? "100"));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new DungeonWindowsDriver { Name = "DungeonWindowsDriver", Wanted = size, Phone = phone });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class DungeonWindowsDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const double LeastMm = 7;

    /// <summary>One window: how it opens, the field its movie stands in, and where its entity stands beside the movie's (window units).</summary>
    sealed record Case(string Name, string Movie, Action Open, Action Shut, double Dx = 0, double Dy = 0, bool Shown = false, bool OwnPlace = false);

    public Vector2I Wanted;
    public bool Phone;
    readonly List<string> fails = new();
    string shotDir;
    (double X, double Y)? pulled;
    int shot;
    HudScene hud;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("dungeon windows FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private | BindingFlags.Public)!.Invoke(hud, args);
    MovieDialog Of(Case c) => Field<MovieDialog>(c.Movie) is { } m && IsInstanceValid(m) ? m : null;

    /// <summary>What the engine draws of the window or the part, null for a movie.</summary>
    static NativeWindowCanvas Drawn(Node n)
    {
        if (n is null or NativeWindowCanvas) return (NativeWindowCanvas)n;
        for (int i = 0; i < n.GetChildCount(); i++) if (Drawn(n.GetChild(i)) is { } c) return c;
        return null;
    }

    // ---- the hand

    Vector2 Unit(Vector2 pixel) => GetWindow().GetFinalTransform().AffineInverse() * pixel;
    void Button(Vector2 at, bool down) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0,
    });
    async Task Move(Vector2 at)
    {
        GetViewport().WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = Vector2.One });
        await Frames(2);
    }
    async Task Click(Vector2 at) { await Move(at); Button(at, true); await Frames(2); Button(at, false); await Frames(3); }
    async Task Key(Key key)
    {
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
        await Frames(3);
    }
    static Vector2 At(MovieDialog m, double x, double y)
    {
        var e = (AsDisplayObject)m.Host.Entity;
        return m.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x * e.scaleX), (float)(e.y + y * e.scaleY));
    }

    async Task<Image> Picture(string name)
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shotDir != null) image.SavePng(Path.Combine(shotDir, $"{++shot:00}-{name}.png"));
        return image;
    }

    // ---- the run

    public override void _Ready()
    {
        shotDir = DungeonWindowsCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("dungeon windows: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    IEnumerable<Case> Cases()
    {
        yield return new("boss", "bossRewardPreviewMovie", () =>
        {
            var previews = Field<UiModel>("hudModel").Tables.RewardPreviews;
            int npc = previews.BossIds.OrderByDescending(id => previews.GetBoss(id).Count).ThenBy(static id => id).First();
            Call("OpenBossRewardPreview", npc);
        }, () => Call("CloseBossRewardPreviewMovie"));
        yield return new("popup", "dungeonPopupRewardMovie", () => Call("ToggleDungeonPopupReward"), () => Call("CloseDungeonPopupRewardMovie"));
        if (FieldRewardsCanvas.In(Field<UiAssets>("assets")))
            yield return new("fields", "fieldRewardsMovie", () => Call("FieldRewardsShot"), () => Call("CloseFieldRewardsMovie"));
        yield return new("bookmarks", "dungeonSearchSettingMovie", () =>
        {
            Call("OpenDungeonSearchSetting", new object[] { Array.Empty<uint>() });
            Rooms(Field<DungeonSearchSettingController>("dungeonSearchSetting"));
        }, () => Field<DungeonSearchSettingController>("dungeonSearchSetting").Close());
        yield return new("search", "dungeonSearchMovie", () => Call("OpenDungeonSearch"), () => Field<DungeonSearchController>("dungeonSearch").Close());
        yield return new("searching", "dungeonSearchMovie", () => { Book(Searching()); Call("OpenDungeonSearch"); }, () =>
        {
            Field<DungeonSearchController>("dungeonSearch").Close();
            Book(null);
        });
        yield return new("searchrooms", "dungeonSearchSelectMovie", () =>
        {
            Call("OpenDungeonSearchSelect", 1, SomeRooms(), Array.Empty<uint>());
            Rooms(Field<DungeonSearchSelectController>("dungeonSearchSelect"));
        }, () => Field<DungeonSearchSelectController>("dungeonSearchSelect").Close());
        yield return new("finder", "dungeonControlCenterMovie", () => Call("OpenDungeonControlCenter"), () => Call("CloseDungeonControlCenterMovie"));
        yield return new("room", "dungeonRoomMovie", () => Call("OpenDungeonRoom", (Func<DungeonRoomDialogController, bool>)null), () => Call("CloseDungeonRoomMovie"));
        yield return new("roomsearching", "dungeonRoomMovie", () =>
        {
            Book(Searching(0x7f));
            uint room = (uint)Field<UiModel>("hudModel").Tables.DungeonRooms.RoomList.First(static r => r.IsUseRandomMatch && Ms2.Quest.QuestCommon.ClubBuffTypeOf(r.GroupType) > 0).Id;
            Call("OpenDungeonRoom", (Func<DungeonRoomDialogController, bool>)(d => d.OpenRoom(room)));
            Check(Field<DungeonRoomDialogController>("dungeonRoom").Panel.Board.SearchSign, "the room window does not say that a party is searched for");
        }, () =>
        {
            Call("CloseDungeonRoomMovie");
            Book(null);
        });
        yield return new("lobby", "dungeonLobbyMovie", () => Call("OnDungeonWaiting", new DungeonWaiting(LobbyRoom(), 4)), () => Call("CloseDungeonLobby"), Shown: true);
        yield return new("clock", "timerDialogMovie", () => Room(RoomTimerMessage.TimerDialog, 754), () => Room(0, 0), Shown: true);
        // its two seconds do not run out: the check's clock stands
        yield return new("flag", "teamFlagGaugeMovie", () =>
        {
            Call("HostTeamFlagGauge", new PvPTeamFlagGagueDialogController { NowMs = static () => 0 });
            Field<PvPTeamFlagGagueDialogController>("teamFlagGauge").SetRedTeamGaugePercent(49);
        }, () => Field<PvPTeamFlagGagueDialogController>("teamFlagGauge")?.CloseAtSceneLeave(), Shown: true);
        yield return new("prize", "prizeMoneyMovie", () => Prize(1_250_000, 125_000), () => Field<PrizeMoneyDialogController>("prizeMoney")?.CloseAtSceneLeave(), Shown: true);
        yield return new("gauge", "timerGaugeMovie", () => Room(RoomTimerMessage.TimerDialog + 1, 900), () => Room(0, 0), Shown: true);
        yield return new("trigger", "triggerTimerMovie", () =>
        {
            fieldTimer.Set(tick, 754_000, 0);
            Call("OpenTriggerTimer", fieldTimer);
            Field<TriggerTimerDialogController>("triggerTimer").ServerTick = () => tick;
        }, () => Call("CloseTriggerTimer"), Shown: true);
        foreach (int members in new[] { 4, 10, 1 })
            yield return new("photo" + members, "closingPhotoMovie", () => Photo(members), () => Call("CloseClosingPhotoAtOnce"), OwnPlace: true);   // the movie counts its ground, which reaches over the stage's edges
        foreach (var c in Rewards()) yield return c;
    }

    PartyBook own;
    void Book(PartyBook to)
    {
        var field = typeof(HudScene).GetField("partyBook", Private)!;
        if (to != null) own = (PartyBook)field.GetValue(hud);
        field.SetValue(hud, to ?? own);
    }

    /// <summary>A party the server looks for a dungeon for: the window shows that it searches, and how to stop it.</summary>
    static PartyBook Searching(int groups = 1 << 1)
    {
        var book = new PartyBook();
        book.Apply(new PartyDungeonMatchRegister(1, true, false, groups), 1, true);
        return book;
    }

    /// <summary>The names and lines of the photo's members: short, long, and none.</summary>
    static readonly string[] names = ["Ayla", "WWWWWWWWWWWW", "Mister Longname", "Bo", "Sunflower", "Q", "Nightingale", "Trianglehat", "Penguin", "Marshmallow"];
    static readonly int[] jobs = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

    /// <summary>The server's photo of a dungeon's members, whose time does not run out.</summary>
    void Photo(int members)
    {
        var w = (DungeonClosingPhotoWindow)Call("ClosingPhotoWindow");
        w.NowMs = static () => 1000;
        w.FindPlayer = static id => new ClosingActor(id, names[id - 1], jobs[id - 1], Look(id));
        w.OpenReward = static () => { };
        w.Refused = static () => { };
        Call("OnDungeonClosingPhoto", (byte)0,
            Enumerable.Range(1, members).Select(static i => new ClosingPhotoEntry(i, i - 2, i % 8, i == 4 ? 0 : 1234567L * i)).ToList());
    }

    static Ms2Godot.Net.CharacterLook Look(long id) => new(id, names[id - 1], (byte)(id % 2), jobs[id - 1], [], new(new(0xb8, 0xd8, 0xff, 0xff), new(0x88, 0xa8, 0xe8, 0xff)));

    /// <summary>Each figure of the photo is its member's, whoever of them is still in the field: a view without a look shows the own character.</summary>
    void Figures(Case c, int members)
    {
        var views = Field<Dictionary<int, AvatarView>>("closingPhotoViews");
        var look = typeof(AvatarView).GetField("otherLook", Private)!;
        Check(views.Count == members, $"{c.Name}: {views.Count} figures of {members} members");
        foreach (var (i, view) in views)
            Check(look.GetValue(view) is Ms2Godot.Net.CharacterLook l && l.CharacterId == i + 1, $"{c.Name}: figure {i} is {look.GetValue(view) ?? "the own character"}");
    }

    /// <summary>The photo and the result follow the phone windows' option while they are open: letters and buttons for a finger, or a mouse's.</summary>
    async Task OtherForm(Case c)
    {
        bool was = Of(c).PlacedByOwner;
        foreach (bool phone in new[] { !Phone, Phone })
        {
            Settings.TouchWindows = phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
            Call("RelayoutDisplayParts");
            await Seconds(0.8);
            Check(Of(c) is { } m && Drawn(m) != null && m.PlacedByOwner == phone, $"{c.Name} keeps its form when the option for {(phone ? "fingers" : "a mouse")} is chosen");
            using (await Picture($"{c.Name}-form-{(phone ? "phone" : "pc")}")) { }
            if (c.Movie == "closingPhotoMovie") Figures(c, int.Parse(c.Name["photo".Length..]));
        }
        Check(was == Phone, $"{c.Name} opens in the other form");
    }

    /// <summary>A result window that goes away is not made anew by the option: its end plays on and it stays closed.</summary>
    async Task EndsOnce(Case c)
    {
        if (c.Movie != RewardMovie) return;
        var m = Of(c);
        Check(Field<DungeonRewardDialogController>("dungeonReward").Native.Close(), $"{c.Name} was closing already");
        Settings.TouchWindows = Phone ? TouchOptions.Mode.Off : TouchOptions.Mode.On;
        Call("RelayoutDisplayParts");
        Check(Of(c) == m, $"{c.Name} is made anew while it closes");
        await Seconds(1);
        Check(Of(c) == null, $"{c.Name} stands open again after its end");
        Settings.TouchWindows = Phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
        if (Of(c) != null) c.Shut();
        c.Open();
        await Seconds(1.2);
    }

    readonly WorldTimer fieldTimer = new();
    /// <summary>The server's clock, which stands: a timer at rest shows one time.</summary>
    int tick = 1000;

    /// <summary>The server's word on the room timer: its type and seconds, or its end.</summary>
    void Room(int type, int seconds)
    {
        Call("RoomTimerPane");
        Field<TimerDialogController>("timerDialog").ServerTick = () => tick;
        Field<TimerGaugeDialogController>("timerGauge").ServerTick = () => tick;
        Field<RoomTimerManager>("roomTimer").Dispatch(new RoomTimerMessage(type == 0 ? RoomTimerMessage.Stop : RoomTimerMessage.Start)
            { Type = (byte)type, Duration = seconds * 1000 });
    }

    /// <summary>What a window that darkens the stage leaves of the field beside it.</summary>
    static Color Ground(Image shot) => shot.GetPixel(shot.GetWidth() / 48, shot.GetHeight() * 13 / 25);

    readonly Dictionary<string, Color> faces = new();

    /// <summary>The middle colour of a clock's face has to be its movie's: neither its red ground nor a light that does not play may differ.</summary>
    void Face(Case c, string what, string way, Image shot)
    {
        if (c.Name is not ("clock" or "trigger") || Of(c) is not { } m) return;
        var (from, to) = (At(m, 20, 15), At(m, 250, 80));
        double r = 0, g = 0, b = 0;
        int n = 0;
        for (int y = (int)from.Y; y < to.Y; y++)
            for (int x = (int)from.X; x < to.X; x++, n++)
            {
                var p = shot.GetPixel(Math.Clamp(x, 0, shot.GetWidth() - 1), Math.Clamp(y, 0, shot.GetHeight() - 1));
                (r, g, b) = (r + p.R, g + p.G, b + p.B);
            }
        if (n == 0) { Check(false, $"{c.Name} {what} has no face on the screen"); return; }
        var face = new Color((float)(r / n), (float)(g / n), (float)(b / n));
        GD.Print($"dungeon windows: {c.Name} {what} {way} face {face.R * 255:0} {face.G * 255:0} {face.B * 255:0}");
        if (way == "native") { faces[c.Name + what] = face; return; }
        var ours = faces[c.Name + what];
        Check(Math.Abs(ours.R - face.R) < 0.05f && Math.Abs(ours.G - face.G) < 0.05f && Math.Abs(ours.B - face.B) < 0.05f, $"{c.Name} {what}: its face is {ours}, its movie's {face}");
    }

    /// <summary>The server's word on the prizes of a quiz in a house.</summary>
    void Prize(long total, long each) => Call("OnUgcOxStage", new UgcOxStage(UgcOxStage.First, 1, 1, 1, total, each));

    /// <summary>The clock turns, shines and beats; the bar fills and an icon shines.</summary>
    async Task Timers(Case c, string way)
    {
        async Task At(string what, double wait)
        {
            await Seconds(wait);
            using var shot = await Picture($"{c.Name}-{what}-{way}");
            if (what == "low" && !Phone) Face(c, what, way, shot);
        }
        if (c.Name == "gauge")
        {
            var g = Field<TimerGaugeDialogController>("timerGauge");
            g.SetLap(1, 300_000);
            g.SetLap(2, 600_000);
            g.SetTime(0, 900_000, 280);
            await At("near", 1);
            g.SetTime(0, 900_000, 0);
            await Seconds(0.8);
            return;
        }
        if (c.Name == "flag")
        {
            foreach (int percent in new[] { 50, 60, 20, 100, 0 })
            {
                Field<PvPTeamFlagGagueDialogController>("teamFlagGauge").SetRedTeamGaugePercent(percent);
                await At("percent" + percent, 0.5);
            }
            return;
        }
        if (c.Name == "prize")
        {
            Prize(98_765_432, 0);
            for (int i = 0; i < 4; i++) await At("new" + i, 0.02);
            await At("news", 1);
            var e = (AsDisplayObject)Of(c).Host.Entity;
            var stood = (e.x, e.y);
            await Move(DungeonWindowsDriver.At(Of(c), 60, 30));
            Button(DungeonWindowsDriver.At(Of(c), 60, 30), true);
            for (int i = 1; i <= 5; i++) await Move(new Vector2(700 + 10 * i, 300 + 10 * i));
            await At("pulled", 0.2);
            Button(new Vector2(750, 350), false);
            await Frames(3);
            var by = (e.x - stood.Item1, e.y - stood.Item2);
            GD.Print($"dungeon windows: {c.Name} {way} pulled from {stood} by {by}");
            if (Phone)
            {
                // ours stays where it is under a finger, only the original goes with it
                if (way == "native") Check(by == (0, 0), $"{c.Name} {way} went by {by} on a phone");
                (e.x, e.y) = stood;
                return;
            }
            Check(Math.Abs(by.Item1) > 20 && Math.Abs(by.Item2) > 20, $"{c.Name} {way} does not follow the mouse, it went by {by}");
            if (pulled is { } other) Check(Math.Abs(other.X - by.Item1) < 1 && Math.Abs(other.Y - by.Item2) < 1, $"{c.Name} {way} was pulled by {by}, the other form by {other}");
            pulled = pulled == null ? by : null;
            (e.x, e.y) = stood;
            return;
        }
        // from now on, so that the time passes the tenth second: a movie whose clock jumps past it does not turn red, ours does
        void Set(int seconds)
        {
            if (c.Name == "clock") Field<TimerDialogController>("timerDialog").SetTime((uint)tick, (uint)seconds * 1000, 0);
            else fieldTimer.Set(tick, seconds * 1000, 0);
        }
        if (c.Name == "clock")
        {
            Field<TimerDialogController>("timerDialog").ShowIncreaseEffect();
            await At("more", 0.3);
            Field<TimerDialogController>("timerDialog").ShowDecreaseEffect();
            await At("less", 0.3);
            await Seconds(1);
        }
        tick += 1000;
        await At("turn", 0.25);
        Set(12);
        await Seconds(0.8);
        for (int i = 0; i < 3; i++) { tick += 1000; await Seconds(1); }
        await At("low", 0.3);
        Set(754);
        await Seconds(1.5);
    }

    uint[] SomeRooms() => [.. Field<UiModel>("hudModel").Tables.DungeonRooms.RoomList.Select(static r => (uint)r.Id).Distinct().Take(24)];

    /// <summary>A character of the check's own: one room in three is closed to it.</summary>
    static void Rooms(DungeonSearchSettingController c)
    {
        c.HasLocalPlayer = static () => true;
        c.CanEnterRoom = static id => id % 3 != 0;
        c.UpdateListCount();
    }

    static void Rooms(DungeonSearchSelectController c)
    {
        c.HasLocalPlayer = static () => true;
        c.CanEnterRoom = static id => id % 3 != 0;
        c.UpdateListCount();
    }

    int LobbyRoom() => (int)Field<UiModel>("hudModel").Tables.DungeonRooms.RoomList[0].Id;

    async Task Run()
    {
        for (int i = 0; i < 1200 && (hud = GetTree().CurrentScene as HudScene) == null; i++) await Frames(1);
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Frames(1);
        await Seconds(2);
        var have = ScreenMode.PixelSize(GetWindow());
        Check((int)have.X == Wanted.X && (int)have.Y == Wanted.Y, $"the window is {have}, not {Wanted}");
        GetViewport().Disable3D = true;
        bool original = Settings.OriginalInventory;
        var touch = Settings.TouchWindows;
        try
        {
            (Settings.OriginalInventory, Settings.TouchWindows) = (false, Phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off);
            if (Phone)
            {
                PhoneUi.Prepare(Field<UiAssets>("assets"), GetWindow());
                for (int i = 0; i < 6000 && PhoneUi.Working; i++) await Frames(1);
                Check(!PhoneUi.Working, "a worker is still preparing the phone windows");
            }
            // a field's loading reads these; the room's rewards also need the drop table, whose time is told apart
            var packs = Field<UiAssets>("assets").Packs;
            WindowTables.Prefetch(packs, GameOptions.StringLanguage);
            await Seconds(2.5);
            var tables = Field<UiModel>("hudModel").Tables;
            var drops = Stopwatch.StartNew();
            tables.IndividualDrops.Has(1);
            GD.Print($"dungeon windows: the drop table takes {drops.Elapsed.TotalMilliseconds:0.0} ms");
            string[] only = DungeonWindowsCheck.Arg("--only")?.Split(',');
            if (DungeonWindowsCheck.Arg("--rounds") is { } rounds)
            {
                foreach (string round in rounds.Split(',')) await Round(round, Cases().Where(c => only == null || only.Contains(c.Name)));
                return;
            }
            foreach (var c in Cases().Where(c => only == null || only.Contains(c.Name)))
            {
                try { await (Phone && !c.Shown && !c.OwnPlace ? OnPhone(c) : OnPc(c)); }
                catch (Exception e) { Check(false, $"{c.Name}: {e}"); }
                if (Of(c) != null) c.Shut();
                await Seconds(0.4);
            }
        }
        finally { (Settings.OriginalInventory, Settings.TouchWindows) = (original, touch); }
    }

    /// <summary>The windows on one screen: each is whole, its lists reach their end, and there is a picture of it.</summary>
    async Task Round(string round, IEnumerable<Case> cases)
    {
        const double Inches = 6.7;
        var p = round.Split('/');
        var wh = p[0].Split('x');
        Wanted = new Vector2I(int.Parse(wh[0]), int.Parse(wh[1]));
        Settings.TextSize = int.Parse(p[2]);
        if (Phone)
        {
            TouchDisplay.TestDpi = (float)(new Vector2(Wanted.X, Wanted.Y).Length() / Inches);
            float cut = p.Length > 3 && p[3] != "-" ? Wanted.X * 0.046f : 0;
            TouchDisplay.TestSafe = p.Length > 3 && p[3] == "R" ? new(0, 0, cut, 0) : new(cut, 0, 0, 0);
        }
        UiScale.SetExtraScale(int.Parse(p[1]));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, Wanted.X, Wanted.Y));
        await Seconds(1.5);
        var have = ScreenMode.PixelSize(GetWindow());
        Check((int)have.X == Wanted.X && (int)have.Y == Wanted.Y, $"{round}: the window is {have}");
        string name = round.Replace('/', '-');
        foreach (var c in cases)
        {
            c.Open();
            await Seconds(0.7);
            if (Fill(c)) await Seconds(1.2);
            if (Of(c) is not { } m) { Check(false, $"{round} {c.Name} does not open"); continue; }
            if (m.View?.Native is PhonePageCanvas canvas)
            {
                await Measure($"{name}-{c.Name}", canvas);
                foreach (var area in canvas.Page.Areas.Where(a => !a.Hidden && a.List is { } l && l.Content > l.View.H).ToArray())
                {
                    area.List.Scroll.Jump(area.List.Content - area.List.View.H);
                    canvas.Page.Mark(area);
                    await Measure($"{name}-{c.Name}-{area.Name}-end", canvas);
                }
            }
            else
            {
                await Move(new Vector2(3, 3));
                await Seconds(0.3);
                using (await Picture($"{name}-{c.Name}")) { }
                Whole(m, $"{round} {c.Name}");
                if ((m.PadWindow as FinderWindowHost)?.Window.Scroll is { Last: > 0 } f)
                {
                    f.MoveTo(f.Last);
                    using (await Picture($"{name}-{c.Name}-end")) { }
                }
                if ((m.PadWindow as RoomWindowHost)?.Window.Text.Bar is { Last: > 0 } r)
                {
                    r.MoveTo(r.Last);
                    using (await Picture($"{name}-{c.Name}-end")) { }
                }
            }
            c.Shut();
            await Seconds(0.3);
        }
    }

    // ---- the PC

    async Task OnPc(Case c)
    {
        double idle = await LongestFrame(Stopwatch.StartNew());   // what the machine needs for a frame without the window
        var watch = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        c.Open();
        GD.Print($"dungeon windows {c.Name}: first open {watch.Elapsed.TotalMilliseconds:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - before) / 1024} KB");
        GD.Print($"dungeon windows {c.Name}: longest frame of the first open {await LongestFrame(watch):0.0} ms, before it {idle:0.0} ms");
        await Seconds(1.2);
        if (Fill(c)) await Seconds(1.5);   // its pictures are read
        if (Of(c) is not { } m) { Check(false, $"{c.Name} does not open"); return; }
        Check(Drawn(m) != null, $"{c.Name} is not drawn by the engine");
        if (Drawn(m) == null)
        {
            using (await Picture($"{c.Name}-only-movie")) { }
            await Seconds(3);
            using (await Picture($"{c.Name}-only-movie-later")) { }
            return;
        }
        await Move(new Vector2(3, 3));
        await Seconds(0.8);
        Color ground;
        using (var shot = await Picture($"{c.Name}-native"))
        {
            ground = Ground(shot);
            if (!Phone) Face(c, "rest", "native", shot);
        }
        var place = Place(m, c.Name + " native");
        Whole(m, c.Name);
        bool ran = false, smaller = ((AsDisplayObject)m.Host.Entity).scaleX < 1;   // drawn to fit a small stage: not where the movie stands
        var stage = new Vector2((float)m.Host.Player.StageW, (float)m.Host.Player.StageH);
        // the results come in one after the other: the rank's clip ends last
        if (c.Name.StartsWith("reward")) for (int i = 0; i < 25 && Drawn(Of(c)).IsProcessing(); i++) await Seconds(0.2);
        for (int i = 0; i < 60; i++) { ran |= Drawn(Of(c)).IsProcessing(); await Frames(1); }
        Check(!ran || DungeonWindowsCheck.Arg("--state") == "most" && c.Name == "room" || c.Name == "roomsearching", $"{c.Name} works while it rests");   // the sign of its event sways, and so does the one of the search
        await Lists(c);
        if (Phone && Of(c).PadWindow is ClosingPhotoHost photo) Fingers(c, photo.Window);
        if (Phone && Of(c).PadWindow is DungeonResultHost result) Fingers(c, result.Window);
        if (c.Shown && c.Name != "lobby") await Timers(c, "native");
        if (c.Movie == "closingPhotoMovie") Figures(c, int.Parse(c.Name["photo".Length..]));
        if (DungeonWindowsCheck.Has("--quick")) { c.Shut(); await Frames(3); return; }
        if (c.OwnPlace) await OtherForm(c);
        await EndsOnce(c);

        // "Original windows" while it is open, both ways
        Settings.OriginalInventory = true;
        Call("ShowNativeParts");
        await Seconds(1.5);
        Check(Of(c) is { } old && Drawn(old) == null, $"{c.Name}: the original window did not come");
        if (Of(c) is { } movie)
        {
            if (DungeonWindowsCheck.Arg("--state") == "most" && c.Name == "room") DungeonWindowsStates.EventOfMovie(movie, Field<DungeonRoomDialogController>("dungeonRoom"));
            if (c.Name == "finder") await Seconds(3);   // the original fades its tiles in as their pictures come
            using (var shot = await Picture($"{c.Name}-movie"))
            {
                if (!Phone) Face(c, "rest", "movie", shot);
                // on a phone the movie is a window drawn larger, which darkens the screen once more
                if (!Phone && c.Movie == "closingPhotoMovie") Check(Mathf.Abs(Ground(shot).G - ground.G) < 0.1f, $"{c.Name} lies on {ground}, its movie on {Ground(shot)}");
            }
            if (c.Shown && c.Name != "lobby") await Timers(c, "movie");
            var its = Place(movie, c.Name + " movie");
            // a movie as large as its ground, which covers the stage, stands around the middle; a phone's own stage is not the movie's
            if (c.OwnPlace) its = (stage - new Vector2((float)ClosingPhotoLayout.Width, (float)ClosingPhotoLayout.Height)) / 2;
            if (c.Movie == RewardMovie) Words(movie);
            // the room's movie counts what its panel scrolls away as part of its height, so on a stage with room for all of it it stands too high
            // a phone's result stands with its middle on the screen's, its movie with all its hidden parts
            float middle = Phone && c.Movie == RewardMovie ? (float)(DungeonResultLayout.Width / 2 - DungeonResultLayout.Middle) : 0;
            var off = (place - its - new Vector2((float)c.Dx + middle, (float)c.Dy)).Abs();
            Check(smaller || off.X < 1.5f && (off.Y < 1.5f || c.Name == "room" && place.Y > its.Y), $"{c.Name} stands at {place}, its movie at {its}");
        }
        Settings.OriginalInventory = false;
        Call("ShowNativeParts");
        await Seconds(1.2);
        Check(Drawn(Of(c)) != null, $"{c.Name}: the engine's window did not come back");
        using (await Picture($"{c.Name}-again")) { }

        // closed and opened in one frame
        for (int i = 0; i < 3; i++) { c.Shut(); c.Open(); }
        await Seconds(0.8);
        Check(Drawn(Of(c)) != null, $"{c.Name}: opened again in the same frame it is not there");
        if (!c.Shown)
        {
            await Key(Godot.Key.Escape);
            await Seconds(0.8);
            Check(Of(c) == null, $"{c.Name}: the Escape key does not close it");
            if (Of(c) != null) c.Shut();
        }
        else c.Shut();
        var times = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            await Frames(4);
            before = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            c.Open();
            double ms = watch.Elapsed.TotalMilliseconds;
            times.Add($"{ms:0.0} ms {(GC.GetAllocatedBytesForCurrentThread() - before) / 1024} KB");
            await Frames(4);
            c.Shut();
        }
        GD.Print($"dungeon windows {c.Name}: opened again {string.Join(", ", times)}");
    }

    /// <summary>The work of the frame that opens a window and of the ten after it, up to the frame's drawing: the wait for the screen is
    /// not in it.</summary>
    async Task<double> LongestFrame(Stopwatch sinceOpen)
    {
        double most = 0;
        for (int i = 0; i < 11; i++)
        {
            if (i > 0) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); sinceOpen.Restart(); }
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            most = Math.Max(most, sinceOpen.Elapsed.TotalMilliseconds);
        }
        return most;
    }

    bool Fill(Case c)
    {
        if (DungeonWindowsCheck.Arg("--state") is not { } state || Of(c) == null) return false;
        new DungeonWindowsStates(state == "most", Field<UiModel>("hudModel"), name => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as UiController).Fill(c.Name);
        return true;
    }

    /// <summary>No part of the window lies beside the screen.</summary>
    void Whole(MovieDialog m, string what)
    {
        if (Drawn(m) is FinderCanvas f) Check(f.RewardHeadEnd <= FinderWindow.InfoBox.X, $"{what}: the heading ends at {f.RewardHeadEnd:0.0}, under the info sign at {FinderWindow.InfoBox.X}");
        if (Drawn(m) is RoomCanvas r) for (int tab = 0; tab < 5; tab++) Check(r.HeadingGap(tab) >= 2, $"{what}: heading {tab} ends {r.HeadingGap(tab):0.0} before its info sign");
        if (m.PadWindow is not NativeWindowHost) return;
        // a phone's result says itself how wide it is: it stands in the middle by that, not by the stage of a PC
        if (Drawn(m) is DungeonResultCanvas { ForPhone: true } o)
        {
            // larger letters of the option go back to their usual size where a long list leaves no room for them, not below it
            double letters = o.ObjectiveLetters * Settings.TextSize / 100;
            Check(letters >= (DungeonWindowsCheck.Arg("--objectives") == null ? 0.95 : 0.7), $"{what}: an objective's letters are {letters:0.00} of their usual size");
            Check(o.ObjectiveRoom >= 8, $"{what}: an objective's name ends {o.ObjectiveRoom:0.0} before the scores");
        }
        if (!Phone && m.PadWindow is (ClosingPhotoHost or DungeonResultHost)) { Parts(m, what); return; }
        double own = Drawn(m) is DungeonResultCanvas { ForPhone: true } ? 2 * DungeonResultLayout.Middle : ((AsDisplayObject)m.Host.Entity).width / ((AsDisplayObject)m.Host.Entity).scaleX;
        var (a, b) = (At(m, 0, 0), At(m, own, ((AsDisplayObject)m.Host.Entity).height / ((AsDisplayObject)m.Host.Entity).scaleY));
        Check(a.X >= -1 && a.Y >= -1 && b.X <= Wanted.X + 1 && b.Y <= Wanted.Y + 1, $"{what} is drawn from {a} to {b}");
    }

    /// <summary>What a dungeon ends with covers a stage that may be larger than a PC's screen: all its parts lie on the screen.</summary>
    void Parts(MovieDialog m, string what)
    {
        void On(string part, double x, double y, double right, double bottom)
        {
            var (a, b) = (At(m, x, y), At(m, right, bottom));
            Check(a.X >= -1 && a.Y >= -1 && b.X <= Wanted.X + 1 && b.Y <= Wanted.Y + 1, $"{what}: {part} is drawn from {a} to {b}");
        }
        if (m.PadWindow is ClosingPhotoHost photo)
        {
            var l = photo.Window.Layout;
            for (int i = 0; i < l.Count; i++)
            {
                var (x, y) = l.CardAt(i);
                On($"card {i}", x, y, x + ClosingPhotoLayout.CardWidth * l.Scale, y + ClosingPhotoLayout.CardHeight * l.Scale);
            }
        }
        if (m.PadWindow is not DungeonResultHost result) return;
        var lay = result.Window.Layout;
        On("the columns", lay.AvatarX, DungeonResultLayout.Top, result.Window.View.Rank != null ? DungeonResultLayout.RankEnd : lay.BarX + 25, lay.Close.Y);
        On("the buttons", lay.Close.X, lay.Close.Y, lay.Leave.X + lay.Leave.Width, lay.Close.Y + lay.Close.Height);
    }

    static Vector2 Place(MovieDialog m, string what)
    {
        var e = (AsDisplayObject)m.Host.Entity;
        GD.Print($"dungeon windows {what}: {e.x:0.0},{e.y:0.0} {e.width:0.0}x{e.height:0.0} on {m.Host.Player.StageW}x{m.Host.Player.StageH}");
        return new((float)e.x, (float)e.y);
    }

    /// <summary>Each button of the photo is large enough for a finger, and whole on the screen.</summary>
    void Fingers(Case c, ClosingPhotoBoard photo)
    {
        double mm = PhoneUi.ScreenOf(GetWindow()).Dpi / 25.4;
        int asked = 0;
        for (int i = 0; i < photo.View.Cards.Length; i++)
        {
            if (!photo.View.Cards[i].CanAsk) continue;
            asked++;
            if (photo.PlaceOf(new((int)ClosingPhotoSpot.AddFriend, i)) is not { } b) { Check(false, $"{c.Name}: card {i} has no button"); continue; }
            Vector2 from = At(Of(c), b.X, b.Y), to = At(Of(c), b.X + b.Width, b.Y + b.Height);
            Check(Math.Min(to.X - from.X, to.Y - from.Y) / mm >= LeastMm - 0.02, $"{c.Name}: button {i} is {(to - from) / (float)mm} mm");
            Check(from.X >= 0 && from.Y >= 0 && to.X <= Wanted.X && to.Y <= Wanted.Y, $"{c.Name}: button {i} leaves the screen, {from} to {to}");
        }
        GD.Print($"dungeon windows {c.Name}: {asked} buttons for a finger");
    }

    /// <summary>The lists taken to their middle and their end, the room's menu opened, each with a picture.</summary>
    async Task Lists(Case c)
    {
        if (Of(c).PadWindow is RoomWindowHost room)
        {
            var w = room.Window;
            foreach (var (name, first) in new[] { ("middle", w.Text.Bar.Last / 2), ("end", w.Text.Bar.Last) })
            {
                w.Text.Bar.MoveTo(first);
                using (await Picture($"room-{name}")) { }
            }
            w.Text.Bar.MoveTo(0);
            var combo = w.BoxOf(new((int)RoomPart.Combo, 0));
            await Click(At(Of(c), combo.X + combo.W / 2, combo.Y + combo.H / 2));
            using (await Picture("room-menu")) { }
            await Key(Godot.Key.Escape);
            Check(Of(c) != null, "the Escape key closed the room window over its open menu");
        }
        else if (Of(c).PadWindow is FinderWindowHost finder)
        {
            finder.Window.Scroll.MoveTo(finder.Window.Scroll.Last);
            using (await Picture("finder-end")) { }
            finder.Window.Scroll.MoveTo(0);
        }
    }

    // ---- the phone

    async Task OnPhone(Case c)
    {
        c.Open();
        await Seconds(1);
        if (Of(c)?.View?.Native is not PhonePageCanvas canvas) { Check(false, $"{c.Name} has no page for a phone"); return; }
        var page = canvas.Page;
        if (Fill(c)) await Seconds(1.5);
        await Measure(c.Name, canvas);
        bool ran = false;
        for (int i = 0; i < 60; i++) { ran |= canvas.IsProcessing(); await Frames(1); }
        Check(!ran, $"{c.Name} works while it rests");
        foreach (var area in page.Areas.Where(a => !a.Hidden && a.List is { } l && l.Content > l.View.H).ToArray())
        {
            area.List.Scroll.Jump(area.List.Content - area.List.View.H);
            page.Mark(area);
            await Measure($"{c.Name}-{area.Name}-end", canvas);
            area.List.Scroll.Jump(0);
            page.Mark(area);
        }
        if (c.Name == "room" && page.Areas.FirstOrDefault(a => a.Find("group") != null) is { } rooms)
        {
            var box = rooms.Find("group").Box;
            await Seconds(0.36);
            await Click(Unit(new Vector2(box.X + box.W / 2f, box.Y + box.H / 2f)));
            Check(!page.Popup.Hidden, "the groups of rooms do not open");
            await Measure("room-groups", canvas);
            await Key(Godot.Key.Escape);
            Check(page.Popup.Hidden && Of(c) != null, "the way back does not close the groups alone");
        }
        for (int i = 0; i < 3; i++) { c.Shut(); c.Open(); }
        await Seconds(0.8);
        Check(Of(c)?.View?.Native is PhonePageCanvas, $"{c.Name}: opened again in the same frame it is not there");
        await Key(Godot.Key.Escape);
        await Seconds(0.8);
        Check(Of(c) == null, $"{c.Name}: the way back does not close it");
    }

    async Task Measure(string name, PhonePageCanvas canvas)
    {
        var page = canvas.Page;
        await Move(Unit(new Vector2(Wanted.X / 2f, Wanted.Y - 1)));       // the hand is drawn below the screen, not in the picture
        await Seconds(0.3);
        using var image = await Picture("phone-" + name);
        var c = PhoneMeasure.Of(page, canvas.Set.Ink, canvas.Set.Art, image);
        GD.Print($"dungeon windows {name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (var f in c.Faults) Check(false, $"{name}: {f}");
        double mm = page.M.Screen.Dpi / 25.4;
        foreach (var a in page.Popup.Hidden ? page.Areas.Where(a => !a.Hidden) : new[] { page.Popup })
        {
            foreach (var p in a.Parts.Concat(a.List?.Parts ?? Enumerable.Empty<PhonePart>()).Where(p => p.Tap != null))
                Check(Math.Min(p.Box.W, p.Box.H) / mm >= LeastMm - 0.02, $"{name}: {p.Name} is {Math.Min(p.Box.W, p.Box.H) / mm:0.00} mm");
            if (a.List is { View.Empty: false } l) Check(a.Box.Has(l.View), $"{name}: the list of {a.Name} leaves its panel");
        }
    }
}

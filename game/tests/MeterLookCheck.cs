using System.Reflection;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// The damage meters drawn natively beside the movies' (res://tests/meter_look.tscn): the offline HUD gets the same group and the same
/// hits in both modes, with and without the mouse over the meter, for one to ten members, in every mode of the values, at several
/// window, interface and text sizes. <c>-- --out DIR</c> gets a picture per case (the movie's, ours, the difference). Quits with 1 when
/// more than <c>--allow N</c> pixels (80) of a case differ clearly, when the switch of the option loses a meter or its place, when a
/// meter at rest keeps running, or when a fight makes garbage in it. <c>-- --phone --size WxH --text N</c>: the form for fingers
/// instead, closed and opened, each in the safe area and clear of the buttons and the bars.
/// </summary>
public partial class MeterLookCheck : Node
{
    public override void _Ready()
    {
        bool phone = Phone;
        var size = Arg("--size")?.Split('x') is [var w, var h] ? new Vector2I(int.Parse(w), int.Parse(h)) : phone ? new Vector2I(3120, 1440) : new Vector2I(1280, 720);
        if (phone)
        {
            Settings.TouchMode = TouchOptions.Mode.On;
            TouchDisplay.TestDevice = true;
            Settings.TextSize = int.Parse(Arg("--text") ?? "100");
            ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        }
        else GetTree().Root.Size = size;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new MeterLookDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    internal static bool Phone => OS.GetCmdlineUserArgs().Contains("--phone");
    internal static string Arg(string name)
    {
        var a = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
}

public partial class MeterLookDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Self = 2;
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    BattleRecordManager records;
    PartyBook book;
    uint now = 1_000_000;
    int wait, failures;
    bool started;

    static object Get(object o, string name) => o.GetType().GetField(name, Private)?.GetValue(o);
    void Set(string name, object value) => typeof(HudScene).GetField(name, Private).SetValue(hud, value);
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private, args.Select(a => a.GetType()).ToArray()).Invoke(hud, args);
    static bool Asked(string name) => MeterLookCheck.Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);
    void Fail(string what) { failures++; GD.Print("meter look: FAIL " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Ms2Godot.Field.LoadComplete || ++wait < 30) return;
        (hud, started) = (h, true);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { if (MeterLookCheck.Phone) await RunPhone(); else await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        GD.Print($"meter look: {(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s))");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    // ---- the meters

    static readonly string[] Names = { "Somebody", "Aelin", "Thunderstruck", "Bo", "The Longest Name", "\uC724\uC11C", "Mirabelle", "Oz", "Katvan Two", "Lieutenant" };
    static readonly short[] Jobs = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };

    void Group(int members)
    {
        records = new BattleRecordManager { Tick = () => now, CharacterIdOf = id => id, NpcClassOf = _ => 6, ChaosRoomMeter = () => true };
        book = new PartyBook { BattleRecords = records };
        if (members > 0)
            book.Apply(new PartyInfo(false, 7, 1, Enumerable.Range(1, members).Select(i => new PartyInfoMember(false,
                new PartyUser { CharacterId = i, Name = Names[i - 1], Level = (short)(i * 9), Job = Jobs[i - 1] })).ToArray(), false, 0), 1, true);
    }

    UiController meter;
    MovieDialog Shown => (MovieDialog)Get(hud, movie);
    string movie;
    NativeDamageMeter Native => (meter as PartyDpsController)?.Native ?? (meter as IndividualDpsController)?.Native;

    /// <summary>Opens a meter as the display does, over the check's own group.</summary>
    void Open(string kind)
    {
        if (Get(hud, "menuModel") == null) Set("menuModel", typeof(HudScene).GetMethod("NewModel", Private).Invoke(hud, [null]));
        MovieDialog view;
        if (kind == "own")
        {
            var c = new IndividualDpsController(records) { SelfCharacterId = () => Self };
            (meter, movie) = (c, "individualDpsMovie");
            Set("individualDps", c);
            view = (MovieDialog)Call("NewMeterView", c);
        }
        else
        {
            var c = kind == "chaos" ? new ChaosDpsController(book, records) : new PartyDpsController(book, records);
            c.SelfCharacterId = () => Self;
            (meter, movie) = (c, kind + "DpsMovie");
            Set(kind + "Dps", c);
            view = (MovieDialog)Call("NewMeterView", c, Get(hud, kind + "MeterLook"));
        }
        Set(movie, view);
        ((Node)Get(hud, "uiRoot")).AddChild(view);
        if (!view.Loaded) Fail($"{kind}: not loaded");
    }

    void Close()
    {
        if (Shown is { } m) { m.Host.Unload(); m.QueueFree(); Set(movie, null); }
        Set(movie[..^"Movie".Length], null);
        meter = null;
    }

    void Hits(int members, long times = 1)
    {
        for (int i = 1; i <= members; i++) records.RecordDamage(i, 99, [new Hit((byte)(i % 2), -(12_345L * i * (11 - i) * times)), new Hit(2, 0)]);
        for (int i = 1; i <= members; i++) records.RecordDamage(99, i, [new Hit(0, -77L * i * times)]);
    }

    void Mouse(double x, double y) => Shown.Player.MouseMove(x, y);

    void Mode(bool classic)
    {
        Settings.OriginalInventory = classic;
        typeof(HudScene).GetMethod("ShowNativeParts", Private).Invoke(hud, null);
    }

    Node2D Canvas => Shown.View.GetChildren().OfType<Ms2Godot.Ui.Native.DamageMeterCanvas>().FirstOrDefault();

    // ---- the pictures

    /// <summary>The rest of the interface blinks and changes by itself.</summary>
    void Alone()
    {
        Node own = Shown.View;
        while (own.GetParent() is { } above && own != hud)
        {
            foreach (var n in above.GetChildren())
                if (n != own && n is CanvasItem item && item.Modulate.A > 0) item.Modulate = Colors.Transparent;
                else if (n != own && n is CanvasLayer layer) layer.Visible = false;
            own = above;
        }
    }

    async Task<Image> Drawn(bool alone = true)
    {
        if (alone) Alone();
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        if (!alone) return all;
        var xf = Shown.View.GetGlobalTransformWithCanvas();
        var part = new Rect2I((Vector2I)(xf * new Vector2(0, 395)), (Vector2I)(xf.Scale * new Vector2(320, 440))).Intersection(new Rect2I(Vector2I.Zero, all.GetSize()));
        var cut = all.GetRegion(part);
        cut.Convert(Image.Format.Rgb8);
        all.Dispose();
        return cut;
    }

    void Judge(string name, Image a, Image b)
    {
        int allow = int.TryParse(MeterLookCheck.Arg("--allow"), out int n) ? n : 80;
        var (apart, lines, picture) = a.GetSize() == b.GetSize() ? TargetBarLookDriver.Compare(a, b) : (int.MaxValue, 0, a);
        GD.Print($"meter look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (apart > allow) Fail($"{name}: {apart} pixels differ");
        if (MeterLookCheck.Arg("--out") is { } dir) picture.SavePng($"{dir}/{name}.png");
    }

    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    /// <summary>The same meter in both modes: as it stands, under the mouse, and in another mode of its values.</summary>
    async Task Case(string name, string kind, int members, int modes = 1, bool over = true)
    {
        if (!Asked(name)) return;
        var seen = new List<Image>();
        foreach (bool classic in new[] { true, false })
        {
            Mode(classic);
            now = 1_000_000;
            Group(members);
            Open(kind);
            if (meter.PartHost == null != classic) Fail($"{name}: the mode did not change (original {classic})");
            await Frames(3);
            now += 83_000;
            Hits(Math.Max(members, Self));
            await Seconds(1.7);         // the ranking, and the light over its first row
            seen.Add(await Drawn());
            if (over)
            {
                Mouse(60, 470);
                await Seconds(.6);
                seen.Add(await Drawn());
            }
            for (int m = 1; m < modes; m++)
            {
                meter.OnCallback("onTextToggle", []);
                await Seconds(1.4);
                seen.Add(await Drawn());
            }
            Close();
            await Frames(2);
        }
        for (int i = 0; i < seen.Count / 2; i++) Judge($"{name}-{(i == 0 ? "rest" : i == 1 && over ? "mouse" : "mode" + i)}", seen[i], seen[i + seen.Count / 2]);
        foreach (var p in seen) p.Dispose();
    }

    /// <summary>The option switched under an open meter: it stays, at its place among the display's parts.</summary>
    async Task Switch()
    {
        if (!Asked("switch")) return;
        Mode(true);
        Group(4);
        Open("party");
        Hits(4);
        await Seconds(.5);
        int slot = Shown.GetIndex();
        meter.OnCallback("onTextToggle", []);
        int mode = ((PartyDpsController)meter).Mode;
        foreach (bool classic in new[] { false, true, false })
        {
            Mode(classic);
            await Seconds(.5);
            if (Shown.GetIndex() != slot || Canvas != null == classic) Fail($"switch to original {classic}: place {Shown.GetIndex()} for {slot}, canvas {Canvas != null}");
            if (((PartyDpsController)meter).Mode != mode || !records.IsGroupActive(BattleRecordGroup.Party)) Fail("the switch changed the meter's mode or its group");
        }
        Close();
    }

    /// <summary>The bytes of the main thread in the middle one of some frames.</summary>
    async Task<long> Bytes(int frames, Action each)
    {
        var all = new List<long>();
        long was = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++)
        {
            each();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            long at = GC.GetAllocatedBytesForCurrentThread();
            all.Add(at - was);
            was = at;
        }
        all.Sort();
        return all.Sum() / frames;
    }

    /// <summary>A fight of ten: the frames cost what they cost without a meter. At rest nothing runs and nothing is drawn.</summary>
    async Task Costs()
    {
        if (!Asked("cost")) return;
        Mode(false);
        Group(10);
        var hits = Enumerable.Range(1, 10).Select(i => new[] { new Hit(0, -1234L * i) }).ToArray();
        int turn = 0;
        void Fight() { turn++; now += 16; for (int i = 1; i <= 10; i++) records.RecordDamage(i, 99, hits[(i + turn / 40) % 10]); }
        records.StartGroup(BattleRecordGroup.Party);
        await Frames(60);
        long without = await Bytes(600, Fight);
        foreach (string kind in new[] { "party", "own" })
        {
            Open(kind);
            Mouse(60, 470);
            Fight();
            await Seconds(1);
            await Bytes(300, Fight);
            long with = await Bytes(600, Fight);
            GD.Print($"meter look: cost {kind}: {without} B a frame without it, {with} B with it in a fight");
            if (with > without + 40) Fail($"{kind}: {with - without} B a frame in a fight");
            await Seconds(1.5);
            int drawn = 0, ran = 0;
            void Draws() => drawn++;
            Canvas.Draw += Draws;
            for (int i = 0; i < 120; i++) { await Frames(1); if (Canvas.IsProcessing()) ran++; }
            Canvas.Draw -= Draws;
            GD.Print($"meter look: cost {kind}: at rest it ran in {ran} of 120 frames, drew {drawn} times");
            if (ran > 0 || drawn > 0) Fail($"{kind}: a meter at rest works");
            Close();
        }
    }

    async Task Run()
    {
        AddChild(new CanvasLayer { Layer = 9 });
        GetChild<CanvasLayer>(0).AddChild(new ColorRect { Color = new Color(0.45f, 0.55f, 0.4f), Size = new Vector2(4000, 3000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory, font = Settings.ReadableFont;
        (int text, int scale) = (Settings.TextSize, Settings.UiScale);
        void Scale(int percent) { Settings.UiScale = percent; UiScale.SetExtraScale(percent); }

        await Costs();
        await Switch();
        await Case("party4", "party", 4, modes: 7);
        await Case("party1", "party", 1);
        await Case("party10", "party", 10);
        await Case("chaos4", "chaos", 4);
        await Case("own", "own", 0, modes: 9);
        async Task Some(string how) { await Case("party4-" + how, "party", 4); await Case("own-" + how, "own", 0); }
        Settings.TextSize = 150;
        await Some("text150");
        Settings.TextSize = 200;
        await Some("text200");
        Settings.TextSize = text;
        Settings.ReadableFont = !font;
        await Some("font");
        Settings.ReadableFont = font;
        Scale(150);
        await Frames(10);
        await Some("scale150");
        Scale(scale);
        foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(3840, 2160) })
        {
            GetWindow().Size = size;
            await Frames(10);
            await Some("window" + size.Y);
        }
        Mode(original);
    }

    // ---- the phone's form

    async Task Whole(string name)
    {
        using var all = await Drawn(alone: false);
        if (MeterLookCheck.Arg("--out") is { } dir) all.SavePng($"{dir}/{name}.png");
    }

    async Task RunPhone()
    {
        Settings.OriginalInventory = false;
        await Seconds(4);
        Group(6);
        Open("own");
        var own = Native;
        var ownView = Shown;
        Hits(6);
        await Seconds(1.5);
        await Whole("own");
        Open("party");
        now += 83_000;
        Hits(6, 7);
        await Seconds(1.5);
        await Whole("both");
        Places("both");
        void Tap(MovieDialog on, double x, double y)
        {
            on.Player.MouseMove(on.Host.Entity is Ms2.Avm2.Flash.AsDisplayObject e ? e.x + x : x, ((Ms2.Avm2.Flash.AsDisplayObject)on.Host.Entity).y + y);
            on.Player.MouseButton(true);
            on.Player.MouseButton(false);
        }
        Tap(Shown, 60, NativeDamageMeter.FirstRow + 5);
        if (!Native.Open) Fail("a tap does not open the party's meter");
        await Seconds(1.5);
        await Whole("party open");
        Places("party open");
        Tap(ownView, 60, NativeDamageMeter.FirstRow + 5);
        if (!own.Open || Native.Open) Fail("a tap opens the own meter and closes the other");
        await Seconds(1.5);
        await Whole("own open");
        Places("own open");
    }

    void Places(string when)
    {
        var window = GetWindow().Size;
        foreach (var part in new[] { TouchHudPart.Meter, TouchHudPart.OwnMeter })
        {
            var box = (Rect2)Call("TouchPlaceBox", part);
            GD.Print($"meter look: {when}: {part} at {box}");
            if (box.Size.X <= 0) { Fail($"{when}: {part} has no place"); continue; }
            if (box.Position.X < 0 || box.Position.Y < 0 || box.End.X > window.X || box.End.Y > window.Y) Fail($"{when}: {part} leaves the screen");
            foreach (var other in new[] { TouchHudPart.StatBar, TouchHudPart.Buffs, TouchHudPart.Debuffs, TouchHudPart.Meter, TouchHudPart.OwnMeter })
                if (other != part && (Rect2)Call("TouchPlaceBox", other) is { Size.X: > 0 } o && o.Intersects(box)) Fail($"{when}: {part} lies on {other} {o}");
        }
    }
}

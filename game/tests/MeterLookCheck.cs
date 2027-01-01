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
/// more than <c>--allow N</c> pixels (without it each case has its own limit) of a case differ clearly, when the switch of the option loses a meter or its place, when a
/// meter at rest keeps running, or when a fight makes garbage in it. <c>-- --phone --size WxH --text N</c>: the form for fingers
/// instead, closed and opened, each in the safe area and clear of the buttons and the bars. <c>-- --values none|most</c>: nobody has hit
/// yet, or all have the widest names, the highest level and tallies of a very long fight; pictures to look at, not compared.
/// </summary>
public partial class MeterLookCheck : Node
{
    public override void _Ready()
    {
        bool phone = Phone;
        Settings.UiScale = 100;     // not the size a run before this one kept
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
        if (Time.GetTicksMsec() - startMs > 600_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Ms2Godot.Field.LoadComplete || ++wait < 30) return;
        (hud, started) = (h, true);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { if (MeterLookCheck.Phone) await RunPhone(); else await Run(); }
        catch (Exception e) { Fail(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) Fail("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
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
                new PartyUser { CharacterId = i, Name = NameOf(i - 1), Level = (short)(Values == "most" ? 99 : i * 9), Job = Jobs[i - 1] })).ToArray(), false, 0), 1, true);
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

    static readonly string Values = MeterLookCheck.Arg("--values");
    static string NameOf(int i) => Values == "most" ? new string("WMQ\uBDC1"[i % 4], 12) : Names[i];

    void Hits(int members, long times = 1)
    {
        if (Values == "none") return;
        if (Values == "most") times *= 987_654_321;
        for (int i = 1; i <= members; i++) records.RecordDamage(i, 99, [new Hit((byte)(i % 2), -(12_345L * i * (11 - i) * times)), new Hit(2, 0)]);
        for (int i = 1; i <= members; i++) records.RecordDamage(99, i, [new Hit(0, -77L * i * times)]);
    }

    void Mouse(double x, double y) => Shown.Player.MouseMove(x, y);

    void Mode(bool classic)
    {
        Settings.OriginalInventory = classic;
        typeof(HudScene).GetMethod("ShowNativeParts", Private).Invoke(hud, null);
    }

    Node2D Canvas => Shown.View.FindChildren("*", "", true, false).OfType<Ms2Godot.Ui.Native.DamageMeterCanvas>().FirstOrDefault();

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

    /// <summary>Just over what is known of each case. The digits of a value stand up to half a pixel beside the movie's, which at the
    /// largest interface is all of them; a readable font's stand-in letters may stand on the next row of pixels; a name too long for its
    /// place is made smaller, not cut; and the chaos meter's note is wrapped at a larger text, where the movie shows its first line only:
    /// German and Portuguese have the longest second line.</summary>
    static int Allowed(string name)
    {
        bool own = name.StartsWith("own"), chaos = name.StartsWith("chaos");
        if (name.Contains("-scale200")) return own ? 300 : 1950;
        if (name.Contains("-font")) return own ? 780 : chaos ? 1550 : 1150;
        if (chaos) return name.Contains("-text") && name.EndsWith("-mouse") ? GameOptions.StringLanguage is "de" or "pt" ? 2700 : 2200 : 200;
        return own ? 150 : name.StartsWith("party10") ? 780 : 350;
    }

    void Judge(string name, Image a, Image b)
    {
        int allow = int.TryParse(MeterLookCheck.Arg("--allow"), out int n) ? n : Allowed(name);
        var (apart, lines, picture) = a.GetSize() == b.GetSize() ? TargetBarLookDriver.Compare(a, b) : (int.MaxValue, 0, a);
        GD.Print($"meter look: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide");
        if (apart > allow && Values == null) Fail($"{name}: {apart} pixels differ, not {allow}");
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
        // other parts of the display come and go with the option; the ones that stay keep their order around the meter
        var parts = ((Node)Get(hud, "uiRoot")).GetChildren();
        int slot = Shown.GetIndex();
        bool InPlace()
        {
            for (int i = 0; i < parts.Count; i++)
                if (i != slot && IsInstanceValid(parts[i]) && parts[i].GetParent() == Shown.GetParent() && parts[i].GetIndex() < Shown.GetIndex() != i < slot) return false;
            return true;
        }
        meter.OnCallback("onTextToggle", []);
        int mode = ((PartyDpsController)meter).Mode;
        foreach (bool classic in new[] { false, true, false })
        {
            Mode(classic);
            await Seconds(.5);
            if (!InPlace() || Canvas != null == classic) Fail($"switch to original {classic}: in place {InPlace()}, canvas {Canvas != null}");
            if (((PartyDpsController)meter).Mode != mode || !records.IsGroupActive(BattleRecordGroup.Party)) Fail("the switch changed the meter's mode or its group");
        }
        Close();
    }

    /// <summary>What the meter makes in a frame of a fight: its values written, its rows moved on and drawn. Not the whole frame's bytes,
    /// in which the rest of the game makes more than a meter ever may.</summary>
    (long Bytes, int Slides) Made(Action each)
    {
        var flush = typeof(Ms2Godot.Ui.Native.NativeWindowCanvas).GetMethod("Flush", Private).CreateDelegate<Action>(Canvas);
        long all = 0;
        int slides = 0;
        for (int i = 0; i < 600; i++)
        {
            each();
            if (Native.Moving) slides++;
            long was = GC.GetAllocatedBytesForCurrentThread();
            if (meter is PartyDpsController party) party.RebuildRanking(); else ((IndividualDpsController)meter).UpdateMeterText();
            Native.Step(16.7);
            flush();
            all += GC.GetAllocatedBytesForCurrentThread() - was;
        }
        return (all, slides);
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
        foreach (string kind in new[] { "party", "own" })
        {
            Open(kind);
            Fight();
            await Seconds(1);
            for (int i = 0; i < 480; i++) { Fight(); await Frames(1); }       // every order of the ten once: what is made for good is made
            var (bytes, slides) = Made(Fight);
            GD.Print($"meter look: cost {kind}: {bytes} B in 600 frames of a fight, {slides} of them with a row that slides");
            if (bytes > 200) Fail($"{kind}: {bytes} B in 600 frames of a fight");
            if (kind == "party" && slides == 0) Fail("no row changed its place");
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

    /// <summary>Whole frames of a fight of ten without a meter, with both of the movies and with both of ours, by turns: the middle frame's
    /// time, everything it makes and what it draws. The time is the computer's, so it is only told.</summary>
    async Task WholeFrames(string where)
    {
        if (!Asked("frames")) return;
        bool original = Settings.OriginalInventory;
        int most = Engine.MaxFps;
        Engine.MaxFps = 0;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var hits = Enumerable.Range(1, 10).Select(i => new[] { new Hit(0, -1234L * i) }).ToArray();
        int turn = 0;
        var best = new Dictionary<string, (double Ms, long Bytes, long Draws)>();
        for (int round = 0; round < 3; round++)
            foreach (string how in new[] { "no meter", "movies", "ours" })
            {
                Mode(how == "movies");
                Group(10);
                records.StartGroup(BattleRecordGroup.Party);
                if (how != "no meter") { Open("own"); Open("party"); }
                async Task Go(int frames, List<double> times)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        turn++;
                        now += 16;
                        for (int k = 1; k <= 10; k++) records.RecordDamage(k, 99, hits[(k + turn / 40) % 10]);
                        long from = System.Diagnostics.Stopwatch.GetTimestamp();
                        await Frames(1);
                        times?.Add(System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds);
                    }
                }
                await Seconds(1);
                await Go(round == 0 ? 480 : 60, null);
                var all = new List<double>(600);
                long was = GC.GetAllocatedBytesForCurrentThread();
                await Go(600, all);
                long bytes = (GC.GetAllocatedBytesForCurrentThread() - was) / 600;
                all.Sort();
                long draws = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
                if (!best.TryGetValue(how, out var b) || all[300] < b.Ms) best[how] = (all[300], bytes, draws);
                if (how == "no meter") continue;
                Close();
                (movie, meter) = ("individualDpsMovie", (UiController)Get(hud, "individualDps"));
                Close();
                await Frames(5);
            }
        Mode(original);
        Engine.MaxFps = most;
        foreach (var (how, b) in best) GD.Print($"meter look: whole frames {where}: {how}: {b.Ms:0.00} ms, {b.Bytes} B, {b.Draws} draw calls");
        if (best["ours"].Bytes > best["no meter"].Bytes + 400) Fail($"{where}: our meters make {best["ours"].Bytes - best["no meter"].Bytes} B in a frame");
    }

    async Task Run()
    {
        AddChild(new CanvasLayer { Layer = 9 });
        GetChild<CanvasLayer>(0).AddChild(new ColorRect { Color = new Color(0.45f, 0.55f, 0.4f), Size = new Vector2(4000, 3000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory, font = Settings.ReadableFont;
        (int text, int scale) = (Settings.TextSize, Settings.UiScale);
        void Scale(int percent) { Settings.UiScale = percent; UiScale.SetExtraScale(percent); }

        await Costs();
        await WholeFrames("PC");
        await Switch();
        await Case("party4", "party", 4, modes: 7);
        await Case("party2", "party", 2);
        await Case("party10", "party", 10);
        await Case("chaos4", "chaos", 4);
        await Case("own", "own", 0, modes: 9);
        async Task Some(string how) { await Case("party4-" + how, "party", 4); await Case("own-" + how, "own", 0); await Case("chaos4-" + how, "chaos", 4); }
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
        Scale(200);             // the client draws its interface no larger in a window of 3840 than in one of 1920
        await Frames(10);
        await Some("window2160-scale200");
        Scale(scale);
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
        bool hand = Settings.TouchLeftHanded;
        await Seconds(4);
        // without a phone's density the screen counts as a tablet, whose bars and meters stand as on a PC
        if (PhoneWindows.Form != WindowForm.Phone) { Fail($"the form is {PhoneWindows.Form}: MS2_TOUCH_DPI gives a phone's density"); return; }
        await WholeFrames("phone");
        foreach (int members in new[] { 6, 10 })
            foreach (bool left in new[] { false, true })
            {
                Settings.TouchLeftHanded = left;
                await Seconds(2);           // the places follow every 1.5 s
                await PhoneGroup(members, $"{members}{(left ? "-left" : "")}-");
            }
        Settings.TouchLeftHanded = hand;
    }

    /// <summary>Both meters of a group, closed, and each opened by a tap, which closes the other.</summary>
    async Task PhoneGroup(int members, string name)
    {
        now = 1_000_000;
        Group(members);
        Open("own");
        var own = Native;
        var ownView = Shown;
        Hits(members);
        await Seconds(1.5);
        await Whole(name + "own");
        Open("party");
        now += 83_000;
        Hits(members, 7);
        await Seconds(1.5);
        await Whole(name + "both");
        Places(name + "both");
        void Tap(MovieDialog on, NativeDamageMeter of, double x, double y)
        {
            var at = of.Root.LocalToGlobal(x, y);       // the places for fingers move and size the whole movie
            on.Player.MouseMove(at.X, at.Y);
            on.Player.MouseButton(true);
            on.Player.MouseButton(false);
        }
        Tap(Shown, Native, 60, NativeDamageMeter.FirstRow + 5);
        if (!Native.Open) Fail("a tap does not open the party's meter");
        await Seconds(1.5);
        await Whole(name + "party open");
        Places(name + "party open");
        Tap(ownView, own, 60, NativeDamageMeter.FirstRow + 5);
        if (!own.Open || Native.Open) Fail("a tap opens the own meter and closes the other");
        await Seconds(1.5);
        await Whole(name + "own open");
        Places(name + "own open");
        Close();
        await Frames(2);
        (movie, meter) = ("individualDpsMovie", (UiController)Get(hud, "individualDps"));
        Close();
        await Frames(5);
    }

    void Places(string when)
    {
        var window = GetWindow().Size;
        var places = (TouchHudPlaces)Get(hud, "touchPlaces");
        var layout = (TouchLayout)Get(hud, "touchLayout");
        for (var p = TouchHudPart.BossBar; (int)p < TouchHudPlaces.Parts; p++)
            if (places.HasPlace(p)) GD.Print($"meter look: {when}: {p} {places.X(p):0},{places.Y(p):0} {places.Width(p):0}x{places.Height(p):0} scale {places.Scale(p):0.00}");
        var help = (Rect2)Get(hud, "touchHelpBox");
        if (((Rect2)Call("TouchPlaceBox", TouchHudPart.ChatLine)).Intersects(help)) Fail($"{when}: the help at {help} lies under the chat's line");
        foreach (var part in new[] { TouchHudPart.Meter, TouchHudPart.OwnMeter })
        {
            var box = (Rect2)Call("TouchPlaceBox", part);
            GD.Print($"meter look: {when}: {part} at {box}");
            if (box.Size.X <= 0) { Fail($"{when}: {part} has no place"); continue; }
            if (box.Position.X < 0 || box.Position.Y < 0 || box.End.X > window.X || box.End.Y > window.Y) Fail($"{when}: {part} leaves the screen");
            for (var b = TouchButton.None + 1; b < TouchButton.Cancel; b++)
            {
                if (!layout.Shown(b)) continue;
                var (x, y) = (Mathf.Clamp(layout.X(b), box.Position.X, box.End.X), Mathf.Clamp(layout.Y(b), box.Position.Y, box.End.Y));
                if (new Vector2(layout.X(b) - x, layout.Y(b) - y).Length() < layout.Radius(b)) Fail($"{when}: {part} lies under the finger's button {b}");
            }
            foreach (var other in new[] { TouchHudPart.StatBar, TouchHudPart.Buffs, TouchHudPart.Debuffs, TouchHudPart.MenuRow, TouchHudPart.MenuIcons, TouchHudPart.Navigator,
                TouchHudPart.QuestStrip, TouchHudPart.ChatLine, TouchHudPart.SidePopup, TouchHudPart.Meter, TouchHudPart.OwnMeter })
                if (other != part && (Rect2)Call("TouchPlaceBox", other) is { Size.X: > 0 } o && o.Intersects(box)) Fail($"{when}: {part} lies on {other} {o}");
        }
    }
}

using System.Reflection;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// The bars of special fights drawn natively beside the movies' (res://tests/fight_bar_look.tscn): the field game's gauge with and
/// without a title, the npc duel with two to seven bars and in its last seconds, and a target's shield, whole, hit, about to run out and
/// broken, at several window, interface and text sizes. <c>-- --out DIR</c> gets a picture per case (the movie's, ours, the
/// difference). Quits with 1 when more than <c>--allow N</c> pixels (100, four times as many in a larger interface, six times in the largest) of a case differ clearly, when the switch of the option loses a
/// bar or its state, or when a bar at rest is drawn. <c>-- --phone --size WxH --text N</c>: all of them on a phone, each
/// in the safe area and clear of the other parts.
/// </summary>
public partial class FightBarLookCheck : Node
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
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FightBarLookDriver());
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

public partial class FightBarLookDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Npc = 77;
    const uint ShieldEffect = 62100016;
    readonly ulong startMs = Time.GetTicksMsec();
    readonly List<AdditionalLevelData> effects = new();
    HudScene hud;
    UiModel model;
    uint now = 1_000_000, server = 5_000_000;
    long npcHp = 1000, hp = 800;
    int portraitOf, wait, failures;
    string portrait = "";
    bool started;

    static object Get(object o, string name) => o.GetType().GetField(name, Private)?.GetValue(o);
    void Set(string name, object value) => typeof(HudScene).GetField(name, Private).SetValue(hud, value);
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private, args.Select(a => a.GetType()).ToArray()).Invoke(hud, args);
    static bool Asked(string name) => FightBarLookCheck.Arg("--only") is not { } only || only.Split(',').Any(name.StartsWith);
    void Fail(string what) { failures++; GD.Print("fight bars: FAIL " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 600_000) { Fail("timed out"); GetTree().Quit(1); SetProcess(false); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Ms2Godot.Field.LoadComplete || ++wait < 30) return;
        (hud, started) = (h, true);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try
        {
            Prepare();
            if (FightBarLookCheck.Phone) await RunPhone(); else await Run();
        }
        catch (Exception e) { Fail(e.ToString()); }
        if (Ms2Godot.Ui.Native.NativePictures.InFrame is { Count: > 0 } made) Fail("frames flattened or read what no worker was asked for: " + string.Join(", ", made));
        GD.Print($"fight bars: {(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s))");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    void Prepare()
    {
        model = (UiModel)Get(hud, "hudModel");
        for (uint id = 10000001; id < 90000000 && effects.Count < 6; id += id % 1000 == 999 ? 9002u : 1u)
            if (model.Tables.Additional.GetLevel(id, 1) is { Icon.Length: > 0, IsHideBuffIcon: false } l && l.ShowIcon(true) && effects.All(e => e.Icon != l.Icon)) effects.Add(l);
        var npcs = World.FieldContents.Npcs(((UiAssets)Get(hud, "assets")).Packs);
        for (int id = 23000001; id < 23300000 && portrait.Length == 0; id++)
            if (npcs.Find(id)?.Portrait is { Length: > 0 } p) (portraitOf, portrait) = (id, p);
        GD.Print($"fight bars: {effects.Count} effects, the npc {portraitOf} with {portrait}");
        Set("duelBar", null);
        Call("NpcDuelHpBarPane");
        Duel.NowMs = () => now;
        Duel.LocalPlayer = () => new NpcDuelHpBarController.Player("Thunderstruck", 100, "", hp, 800);
        Duel.LocalHp = () => (hp, 800);
        Duel.FindNpc = id => id == Npc ? new NpcDuelHpBarController.Npc(portraitOf, 3, portrait, 57, npcHp, 1000) : null;
        Duel.IsUpperTargetId = _ => true;
        Duel.NpcBuffs = _ => Buffs();
        Call("LapenshardShieldBarPane");
        Shield.NowMs = () => now;
        Shield.ServerTick = () => server;
    }

    NpcDuelHpBarController Duel => (NpcDuelHpBarController)Get(hud, "duelBar");
    LapenshardShieldBarController Shield => (LapenshardShieldBarController)Get(hud, "lapenshardBar");
    ShadowExpeditionBossBarController Gauge => (ShadowExpeditionBossBarController)Get(hud, "bossBar");
    MovieDialog Shown(string movie) => (MovieDialog)Get(hud, movie);
    const string DuelMovie = "duelBarMovie", ShieldMovie = "lapenshardBarMovie", GaugeMovie = "bossBarMovie";

    IEnumerable<AdditionalBuff> Buffs()
    {
        var list = new AdditionalBuffList(model.Tables.Additional.GetLevel) { OwnerIsNpc = true, ServerTick = () => server };
        for (int i = 0; i < effects.Count; i++)
            list.Apply(new BuffPacket(BuffPacket.Add, Npc, 700 + i, Npc, 0, new BuffState(0, 0, effects[i].Parent.Id, effects[i].Level, 1 + i % 3, 1), 0));
        return list.Buffs;
    }

    void StartDuel(int ms, int bars) => Duel.Apply(new TriggerDuelHpBar(true, Npc, ms, bars), _ => { });
    void StopDuel() => Duel.Apply(new TriggerDuelHpBar(false, 0, 0, 0), _ => { });

    void OpenGauge(string title, int cur)
    {
        var c = new ShadowExpeditionBossBarController();
        Set("bossBar", c);
        c.SetTitle(title);
        c.SetCurMax(cur, 1000);
        Call("OpenScoreBoardDialog", c);
    }

    AdditionalBuff NewShield()
    {
        var list = new AdditionalBuffList(model.Tables.Additional.GetLevel) { OwnerIsNpc = true, ServerTick = () => server };
        list.Apply(new BuffPacket(BuffPacket.Add, 30, 7, 30, 0, new BuffState(server, server + 15_000, ShieldEffect, 1, 1, 1), 95_000));
        return list.ShieldBuff;
    }

    void Mode(bool classic)
    {
        Settings.OriginalInventory = classic;
        Call("ShowNativeParts");
    }

    // ---- the pictures

    /// <summary>The rest of the interface blinks and changes by itself.</summary>
    void Alone(MovieDialog m)
    {
        Node own = m.View;
        while (own.GetParent() is { } above && own != hud)
        {
            foreach (var n in above.GetChildren())
                if (n != own && n is CanvasItem item && item.Modulate.A > 0) item.Modulate = Colors.Transparent;
                else if (n != own && n is CanvasLayer layer) layer.Visible = false;
            own = above;
        }
        m.Modulate = Colors.White;
    }

    async Task<Image> Drawn(MovieDialog m, Rect2 box, string movieOf = null)
    {
        if (m != null) Alone(m);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        if (m == null) return all;
        var xf = m.View.GetGlobalTransformWithCanvas();
        var e = (Ms2.Avm2.Flash.AsDisplayObject)m.Host.Entity;
        var part = new Rect2I((Vector2I)(xf * (new Vector2((float)e.x, (float)e.y) + (movieOf == ShieldMovie ? shieldAt : Vector2.Zero) + box.Position)), (Vector2I)(xf.Scale * box.Size)).Intersection(new Rect2I(Vector2I.Zero, all.GetSize()));
        var cut = all.GetRegion(part);
        cut.Convert(Image.Format.Rgb8);
        all.Dispose();
        return cut;
    }

    void Judge(string name, Image a, Image b, bool judge)
    {
        judge &= !name.Contains("-font") && !(name.StartsWith("duel") && name.Contains("-text"));     // letters on the next row of pixels; a long name filling its place a little better
        int allow = (int.TryParse(FightBarLookCheck.Arg("--allow"), out int n) ? n : 100) * (name.Contains("-window2160-scale") ? 6 : name.Contains("-scale") || name.Contains("-window") ? 4 : 1);
        var (apart, lines, picture) = a.GetSize() == b.GetSize() ? TargetBarLookDriver.Compare(a, b) : (int.MaxValue, 0, a);
        GD.Print($"fight bars: {name}: {apart} pixels differ clearly, {lines} in lines one pixel wide{(judge ? "" : ", only looked at")}");
        if (apart > allow && judge) Fail($"{name}: {apart} pixels differ");
        if (FightBarLookCheck.Arg("--out") is { } dir) picture.SavePng($"{dir}/{name}.png");
    }

    readonly List<(string Name, Image Picture, bool Judged)> seen = new();
    async Task See(string name, string movie, Rect2 box, bool judged = true) => seen.Add((name, await Drawn(Shown(movie), box, movie), judged));

    /// <summary>The same steps in both modes.</summary>
    async Task Case(string name, Func<Task> steps)
    {
        if (!Asked(name)) return;
        seen.Clear();
        foreach (bool classic in new[] { true, false })
        {
            Mode(classic);
            await steps();
            await Frames(2);
        }
        int half = seen.Count / 2;
        for (int i = 0; i < half; i++) Judge($"{name}-{seen[i].Name}", seen[i].Picture, seen[i + half].Picture, seen[i].Judged);
        foreach (var p in seen) p.Picture.Dispose();
    }

    static readonly Rect2 GaugeBox = new(-10, -10, 344, 80), DuelBox = new(-10, -10, 1044, 190), ShieldBox = new(-60, -60, 728, 190);

    async Task GaugeCase(string title)
    {
        OpenGauge(title, 640);
        if (Gauge.PartHost == null != Settings.OriginalInventory) Fail("the gauge's mode did not change");
        await Seconds(.6);
        await See("part", GaugeMovie, GaugeBox);
        Gauge.SetCur(1000);
        Gauge.Refresh();
        await Seconds(.4);
        await See("full", GaugeMovie, GaugeBox);
        Gauge.SetCur(3);
        Gauge.Refresh();
        await Seconds(.4);
        await See("least", GaugeMovie, GaugeBox);
        Gauge.Close();
        await Seconds(.6);
        if (Shown(GaugeMovie) != null) { Call("CloseBossBar"); }
    }

    async Task DuelCase(int bars)
    {
        (npcHp, hp) = (1000, 800);
        StartDuel(125_000, bars);
        if (Shown(DuelMovie) is not { Loaded: true }) { Fail("no duel bar"); return; }
        if (Duel.PartHost == null != Settings.OriginalInventory) Fail("the duel's mode did not change");
        await Seconds(1.5);
        await See("whole", DuelMovie, DuelBox);
        (npcHp, hp) = (1000 - 1000 / bars - 300 / bars, 480);
        now += 1000;
        await Seconds(1.6);
        await See("hit", DuelMovie, DuelBox);
        (npcHp, hp) = (120 / bars, 30);
        now += 125_000 - 1000 - 10_300;     // the time does not jump over its tenth second, as in a fight
        await Seconds(.6);
        now += 2_000;
        await Seconds(1.6);
        await See("last", DuelMovie, DuelBox);
        StopDuel();
        await Seconds(.6);
    }

    async Task ShieldCase()
    {
        var buff = NewShield();
        Shield.SetBuff(buff);
        if (Shown(ShieldMovie) is not { Loaded: true }) { Fail("no shield bar"); return; }
        if (Shield.PartHost == null != Settings.OriginalInventory) Fail("the shield's mode did not change");
        await Seconds(.5);
        Aside();
        await See("light", ShieldMovie, new Rect2(-100, -100, 1300, 700), judged: false);
        Dark();
        await See("whole", ShieldMovie, ShieldBox);
        buff.Shield = 33_333;
        server += 2_000;
        now += 1_000;
        await Seconds(.3);
        await See("hit", ShieldMovie, ShieldBox);
        server += 9_000;
        now += 1_000;
        await Seconds(.5);
        await See("glow", ShieldMovie, ShieldBox, judged: false);
        Shield.PlayEnd();
        await Seconds(.25);
        await See("breaks", ShieldMovie, ShieldBox, judged: false);
        await Seconds(1.5);
        if (Shown(ShieldMovie) != null) Fail("the broken shield's bar stays");
        Shield.Hide();
    }

    /// <summary>The movie's bar stands right of the middle, ours in it: for the pictures both have their gauge at the same place.</summary>
    void Aside()
    {
        var e = (Ms2.Avm2.Flash.AsDisplayObject)Shield.Host.Entity;
        var gauge = Shield.Native == null ? (Ms2.Avm2.Flash.AsDisplayObject)Shield.Host.Child("m_gauge") : null;
        shieldAt = new((float)(gauge?.x ?? 0), (float)(gauge?.y ?? 0));
        (e.x, e.y) = (100 - shieldAt.X, 100 - shieldAt.Y);
    }
    Vector2 shieldAt;

    /// <summary>Away for the pictures that are compared: the light over the screen, which runs by itself, and the skill in the slot, whose
    /// icon the movie never shows here.</summary>
    void Dark()
    {
        if (Shield.Native == null)
        {
            Shield.Host.Set(Shield.Host.Get(Shield.Host.Entity, "m_screenEffect"), "visible", false);
            Shield.Host.Set(Shield.Host.Get(Shield.Host.Child("m_gauge"), "m_slot"), "visible", false);
            return;
        }
        var canvas = Shown(ShieldMovie).View.FindChildren("*", "", true, false).OfType<Ms2Godot.Ui.Native.ShieldBarCanvas>().First();
        foreach (string layer in new[] { "glow", "slot", "clock" }) RenderingServer.CanvasItemSetModulate(((Ms2Godot.Ui.Native.DrawLayer)Get(canvas, layer)).Id, Colors.Transparent);
    }

    /// <summary>The option switched under open bars: they stay, with their values.</summary>
    async Task Switch()
    {
        if (!Asked("switch")) return;
        Mode(true);
        OpenGauge("A field's boss", 700);
        (npcHp, hp) = (640L, 500L);
        StartDuel(60_000, 3);
        var buff = NewShield();
        Shield.SetBuff(buff);
        buff.Shield = 50_000;
        await Seconds(.5);
        foreach (bool classic in new[] { false, true, false })
        {
            Mode(classic);
            await Seconds(.5);
            foreach (string movie in new[] { GaugeMovie, DuelMovie, ShieldMovie })
                if (Shown(movie) is not { Loaded: true } m || !IsInstanceValid(m)) Fail($"switch to original {classic}: {movie} is gone");
            foreach (var c in new UiController[] { Gauge, Duel, Shield })
                if (c.PartHost != null == classic) Fail($"switch to original {classic}: {c.TypeName} did not follow");
            if (Gauge.Cur != 700 || Gauge.Title != "A field's boss" || Duel.LeftMs != 60_000 || Duel.BarCount != 3 || Shield.Buff != buff)
                Fail($"switch to original {classic}: {Gauge.Cur} {Gauge.Title} {Duel.LeftMs} {Duel.BarCount}");
        }
        // at rest: the gauge and the duel's bar are not drawn again
        foreach (string movie in new[] { GaugeMovie, DuelMovie })
        {
            var canvas = Shown(movie).View.FindChildren("*", "", true, false).OfType<Ms2Godot.Ui.Native.NativeWindowCanvas>().First();
            int drawn = 0, ran = 0;
            void Draws() => drawn++;
            await Seconds(1);
            canvas.Draw += Draws;
            for (int i = 0; i < 120; i++) { await Frames(1); if (canvas.IsProcessing()) ran++; }
            canvas.Draw -= Draws;
            GD.Print($"fight bars: at rest {movie} ran in {ran} of 120 frames, drew {drawn} times");
            if (ran > 0 || drawn > 0) Fail($"{movie} at rest works");
        }
        CloseAll();
        await Seconds(.6);
    }

    void CloseAll()
    {
        Call("CloseBossBar");
        StopDuel();
        Shield.Hide();
    }

    async Task Run()
    {
        AddChild(new CanvasLayer { Layer = 9 });
        GetChild<CanvasLayer>(0).AddChild(new ColorRect { Color = new Color(0.45f, 0.55f, 0.4f), Size = new Vector2(4000, 3000), MouseFilter = Control.MouseFilterEnum.Ignore });
        bool original = Settings.OriginalInventory, font = Settings.ReadableFont;
        (int text, int scale) = (Settings.TextSize, Settings.UiScale);
        void Scale(int percent) { Settings.UiScale = percent; UiScale.SetExtraScale(percent); }

        await Switch();
        await Case("gauge", () => GaugeCase(""));
        await Case("titled", () => GaugeCase("The Shadow Expedition's boss"));
        await Case("duel3", () => DuelCase(3));
        await Case("duel7", () => DuelCase(7));
        await Case("shield", ShieldCase);
        async Task Some(string how)
        {
            await Case("titled-" + how, () => GaugeCase("The Shadow Expedition's boss"));
            await Case("duel3-" + how, () => DuelCase(3));
            await Case("shield-" + how, ShieldCase);
        }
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
        GetWindow().Size = new Vector2I(3840, 2160);
        await Frames(10);
        await Some("window2160");
        Scale(200);             // the client draws its interface no larger in a window of 3840 than in one of 1920
        await Frames(10);
        await Some("window2160-scale200");
        Scale(scale);
        Mode(original);
    }

    // ---- a phone

    async Task Whole(string name)
    {
        using var all = await Drawn(null, default);
        if (FightBarLookCheck.Arg("--out") is { } dir) all.SavePng($"{dir}/{name}.png");
    }

    async Task RunPhone()
    {
        Settings.OriginalInventory = false;
        await Seconds(4);
        // without a phone's density the screen counts as a tablet, whose bars and meters stand as on a PC
        if (PhoneWindows.Form != WindowForm.Phone) { Fail($"the form is {PhoneWindows.Form}: MS2_TOUCH_DPI gives a phone's density"); return; }
        OpenGauge("The Shadow Expedition's boss", 640);
        var buff = NewShield();
        Shield.SetBuff(buff);
        await Seconds(2);
        await Whole("both");
        Places("both", GaugeMovie, ShieldMovie);
        // a duel's trigger and a field game are different maps': the duel's bar with a shield is the most there is
        Call("CloseBossBar");
        await Seconds(.6);
        (npcHp, hp) = (560, 480);
        StartDuel(125_000, 3);
        await Seconds(2);
        await Whole("duel");
        Places("duel", DuelMovie, ShieldMovie);
        NamesOfADuel();
        ShieldUnderTheEffects();
        CloseAll();
        await Seconds(.6);
        if (((Rect2)Get(hud, "fightBarsBox")).Size.X != 0) Fail("the notices still stand under the closed bars");
    }

    /// <summary>The duel's names are as large as the smallest letters of a phone, or as the parts beside the bar allow.</summary>
    void NamesOfADuel()
    {
        var movie = Shown(DuelMovie);
        var name = (PictureText)Get(movie.View.FindChild("DuelBar", true, false), "leftName");
        float scale = movie.View.GetGlobalTransformWithCanvas().Scale.X, letters = name.Style.Size * name.Scale.X;
        double mm = letters * scale / PhoneUi.ScreenOf(GetWindow()).Dpi * 25.4;
        GD.Print($"fight bars: a duel's names of {letters} at {scale:0.###} (the client's {movie.PcPlace.Scale:0.###}) are {mm:0.00} mm");
        if (Math.Abs(letters - NativeDuelBar.Letters) > .1) Fail($"the names are {letters} large, not {NativeDuelBar.Letters}");
    }

    /// <summary>The npc's effects hang under the duel's bar: the shield bar, whose number stands at its right end, clears them.</summary>
    void ShieldUnderTheEffects()
    {
        var harmful = Duel.Native.Strip.Debuffs;
        if (harmful.Count == 0) { Fail("the npc has no harmful effect"); return; }
        float foot = At(DuelMovie, harmful.Y + BuffIcon.Size), top = At(ShieldMovie, 0);
        GD.Print($"fight bars: the effects end at {foot:0}, the shield bar begins at {top:0}");
        if (top < foot) Fail($"the shield bar at {top:0} lies under the npc's effects, which end at {foot:0}");

        float At(string name, double y)
        {
            var d = Shown(name);
            return (d.View.GetGlobalTransformWithCanvas() * new Vector2(0, (float)(((Ms2.Avm2.Flash.AsDisplayObject)d.Host.Entity).y + y))).Y;
        }
    }

    void Places(string when, params string[] movies)
    {
        var window = GetWindow().Size;
        var boxes = movies.Select(m =>
        {
            var d = Shown(m);
            var e = (Ms2.Avm2.Flash.AsDisplayObject)d.Host.Entity;
            var size = m switch { GaugeMovie => new Vector2(324, 57), DuelMovie => new Vector2((float)NativeDuelBar.Width, (float)NativeDuelBar.Height), _ => new Vector2(608, 68) };
            var xf = d.View.GetGlobalTransformWithCanvas();
            return (Name: m, Box: new Rect2(xf * new Vector2((float)e.x, (float)e.y), xf.Scale * size));
        }).ToArray();
        foreach (var (name, box) in boxes)
        {
            GD.Print($"fight bars: {when}: {name} at {box}");
            if (box.Position.X < 0 || box.Position.Y < 0 || box.End.X > window.X || box.End.Y > window.Y) Fail($"{when}: {name} leaves the screen");
            foreach (var part in Enum.GetValues<TouchHudPart>())
                if (part is not (TouchHudPart.Home or TouchHudPart.Safe or TouchHudPart.Across or TouchHudPart.Screen or TouchHudPart.BossBar or TouchHudPart.FightBars)
                    && (Rect2)Call("TouchPlaceBox", part) is { Size.X: > 0 } o && o.Intersects(box)) Fail($"{when}: {name} lies on {part} {o}");
            foreach (var other in boxes) if (other.Name != name && other.Box.Intersects(box)) Fail($"{when}: {name} lies on {other.Name}");
        }
    }
}

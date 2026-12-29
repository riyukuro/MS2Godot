using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.World;
using Clock = Ms2Godot.Tests.CrowdCostCheck.Clock;

namespace Ms2Godot.Tests;

/// <summary>
/// What the signs over the heads cost (res://tests/overhead_cost.tscn, in a window: a headless run draws nothing): name tags with
/// title, guild, symbol and skin, health bars and damage numbers, without the bodies under them. For each count of players in
/// MS2_OVERHEAD_CASES (default 1,30,60) in a 1920x1080 viewport, in three states: "rest" (nothing moves), "walk" (the camera turns,
/// so every sign moves in every frame) and "fight" (that, twelve mobs beside the players, every bar on and changing, a hit's number
/// in every frame). Printed per frame: the draws and items of the canvas, the CPU time of the main and the render thread, the
/// GPU time and the bytes the main thread allocated; then the same with the signs away, and the nodes they are made of. "arrive" is
/// the frame in which all of them appear, and the thirty after it.
/// MS2_OVERHEAD_STATES: which are measured, in this order (default rest,walk,fight).
/// MS2_OVERHEAD_SECONDS (default 1) for each of MS2_OVERHEAD_ROUNDS turns (default 5), the medians are printed.
/// MS2_OVERHEAD_ARRIVE=1: only that. MS2_OVERHEAD_LETTERS=1: names of Korean, Chinese and Japanese letters and emoji that no other name had.
/// It fails when the main thread reads a picture file for signs that come after the first ones, or makes one of the shared pages after
/// the first while the signs are drawn.
/// MS2_OVERHEAD_SHOT=prefix: a picture of each. --window-ui=classic|native after -- picks the way they are drawn, as for the windows.
/// </summary>
public partial class OverheadCostCheck : Node
{
    const int Mobs = 12;
    static string Env(string name, string or) => System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : or;
    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    readonly List<string> fails = new();
    SubViewport screen;
    Camera3D camera;
    PackSet packs;
    LiveNameTags tags;
    LiveHpBars bars;
    DamageText numbers;
    Player player;
    readonly List<(Node3D Root, PcHpBar Bar)> players = new();
    readonly List<(FieldNpcs.Placed Npc, NpcHpBar Bar)> mobs = new();
    int tick, letter;

    // six letters that were not drawn yet, one of them an emoji
    string Fresh()
    {
        var s = new System.Text.StringBuilder();
        for (int i = 0; i < 5; i++, letter++) s.Append((char)((letter % 3) switch { 0 => 0xac00 + letter * 23 % 11000, 1 => 0x4e00 + letter * 29 % 20000, _ => 0x30a1 + letter % 80 }));
        return s.Append(char.ConvertFromUtf32(0x1f600 + letter / 5 % 80)).ToString();
    }

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "overhead cost: ALL OK" : $"overhead cost: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        AddChild(screen = new SubViewport { Size = new Vector2I(1920, 1080), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always });
        RenderingServer.ViewportSetMeasureRenderTime(screen.GetViewportRid(), true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 60;
        Clock.FindRenderThread();
        RenderingServer.RenderLoopEnabled = false;      // a virtual display would copy the window; the viewport is drawn by hand
        GD.Print("libraries: " + Precompiled.Describe(true));
        packs = PackSet.Shared(Settings.DataDir);
        await Pages();
        GameOptions.Current.StatusOption.DisplayPartyHpGauge = true;
        GameOptions.Current.StatusOption.DisplayMonsterHpGauge = true;
        screen.AddChild(camera = new Camera3D { Current = true, Position = new Vector3(0, 260, 900), Near = 1, Far = 20000 });
        foreach (var n in Env("MS2_OVERHEAD_CASES", "1,30,60").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)))
        {
            await Arrive(n);
            if (Env("MS2_OVERHEAD_ARRIVE", "") != "1") foreach (var state in Env("MS2_OVERHEAD_STATES", "rest,walk,fight").Split(',')) await Measure(n, state);
            Leave();
            for (int i = 0; i < 5; i++) await Frame();
            if (Env("MS2_OVERHEAD_ARRIVE", "") != "1") continue;
            // another field, and the shared pages were filled up meanwhile: the next crowd's symbols come from their atlases again,
            // which nobody holds any more
            Ui.Native.SignSheet.Anew();
            FieldContents.Ui(packs).ReleaseKeptAtlases();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Frame();
        }
    }

    // pages that fill up one after the other: each lies ready when it is needed, and holds what is copied into it
    async Task Pages()
    {
        const int Side = 320, OnAPage = 9;
        using var picture = Image.CreateEmpty(Side + 64, Side, false, Image.Format.Rgba8);
        for (int x = 0; x < Side + 64; x++) picture.FillRect(new Rect2I(x, 0, 1, Side), Color.Color8((byte)(x / 2), (byte)(255 - x / 2), 90));
        var source = ImageTexture.CreateFromImage(picture);
        Ui.Native.SignSheet.Anew();
        int before = Ui.Native.SignSheet.MadeInDraw;
        double longest = 0;
        Ui.Native.SignSheet.Slot slot = default;
        for (int page = 0; page < 4; page++)
        {
            long at = System.Diagnostics.Stopwatch.GetTimestamp();
            slot = Ui.Native.SignSheet.Take(source, new Rect2(page * OnAPage, 0, Side, Side));
            if (page > 0) longest = Math.Max(longest, System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            for (int i = 1; i < OnAPage; i++) Ui.Native.SignSheet.Take(source, new Rect2(page * OnAPage + i, 0, Side, Side));
            for (int i = 0; i < 20; i++) await Frame();
            if (Ui.Native.SignSheet.Count.Pages != page + 1) fails.Add($"pages: {Ui.Native.SignSheet.Count.Pages} after {page + 1} were filled");
        }
        int made = Ui.Native.SignSheet.MadeInDraw - before;
        GD.Print(FormattableString.Invariant($"pages: four filled, {made} made while drawing, longest wait for one {longest:F2} ms"));
        if (made > 0) fails.Add($"pages: {made} were made while the signs were drawn");
        using var held = slot.Page.GetImage();
        var to = slot.Shift + new Vector2(3 * OnAPage + 10, 10);
        if (!held.GetPixelv((Vector2I)to).IsEqualApprox(picture.GetPixel(3 * OnAPage + 10, 10))) fails.Add($"pages: the last page holds {held.GetPixelv((Vector2I)to)} where {picture.GetPixel(3 * OnAPage + 10, 10)} was copied");

        // more in one frame than lies ready, and the pages begun anew while a worker makes one: none is handed out twice, and the last is whole
        for (int round = 0; round < 3; round++)
        {
            Ui.Native.SignSheet.Anew();
            var had = new HashSet<Texture2D>();
            for (int i = 0; i < 4 * OnAPage; i++) had.Add((slot = Ui.Native.SignSheet.Take(source, new Rect2(i, 0, Side, Side))).Page);
            if (had.Count != 4) fails.Add($"pages: {had.Count} for what fills four, in one frame");
        }
        for (int i = 0; i < 3; i++) await Frame();
        using var last = slot.Page.GetImage();
        to = slot.Shift + new Vector2(4 * OnAPage - 1 + 10, 10);
        if (!last.GetPixelv((Vector2I)to).IsEqualApprox(picture.GetPixel(4 * OnAPage - 1 + 10, 10))) fails.Add("pages: the last of four filled in one frame does not hold what was copied");
        Ui.Native.SignSheet.Anew();
    }

    Node3D Body(Vector3 at)
    {
        var root = new Node3D { Position = at };
        root.AddChild(new Node3D { Name = "Model" });
        screen.AddChild(root);
        return root;
    }

    void Enter(int count)
    {
        screen.AddChild(tags = new LiveNameTags(packs));
        screen.AddChild(bars = new LiveHpBars(packs));
        numbers = new DamageText(new UiAssets(packs), Ms2.Ui.FeatureElements.Constants(packs), screen.Size);
        screen.AddChild(numbers);
        screen.AddChild(player = new Player { ProcessMode = ProcessModeEnum.Disabled, Visible = false, Position = new Vector3(0, 0, 300) });
        numbers.Warm();
        var file = packs.List("Resource/Gfx").First(e => System.IO.Path.GetFileNameWithoutExtension(e).Equals("commonnametag", StringComparison.OrdinalIgnoreCase));
        var lib = Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", file));
        var skins = lib.Exports.Values.Concat(lib.SymbolClasses.Values).Where(c => c.StartsWith("nametag_bg_")).Select(c => c[11..]).Distinct().OrderBy(c => c).ToList();
        var table = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).NametagSymbols;
        for (int i = 0; i < count; i++)
        {
            // rows of ten, 90 units apart, all within the distance the names are shown to
            var root = Body(new Vector3((i % 10 - 4.5f) * 90, 0, 450 - i / 10 * 110));
            var add = new FieldAddUser
            {
                ObjectId = i + 1, Title = i % 2 == 0 ? 10000001 + i : 0,
                User = new UserBlock { CharacterId = 100 + i, Name = Env("MS2_OVERHEAD_LETTERS", "") == "1" ? Fresh() : "Player" + i, GuildName = i % 3 == 0 ? "Guild" + i / 3 : null, Level = 50 },
            };
            tags.AddPc(root, (Node3D)root.GetChild(0), "Model", add, false);
            if (i % 2 == 0) tags.SetSymbol(root, table.Ids[i % table.Ids.Count], true);
            if (i % 5 == 1) tags.SetSkin(root, skins[i % skins.Count]);
            players.Add((root, bars.AddPc(root, () => root.GlobalPosition, 100 + i, i + 1)));
        }
        var row = NpcTable.For(packs).Rows.First(r => r.Friendly == 0 && r.Class == 1 && !string.IsNullOrEmpty(r.Name));
        for (int i = 0; i < Mobs; i++)
        {
            var root = Body(new Vector3((i - Mobs / 2) * 70, -60, 430));
            var npc = new FieldNpcs.Placed { Row = row, Root = root, Body = (Node3D)root.GetChild(0), Mob = true, ObjectId = 5000 + i };
            mobs.Add((npc, bars.AddNpc(npc, () => root.GlobalPosition, 1000, 1000)));
        }
    }

    /// <summary>All come in the same frame: what that frame and the thirty after it cost.</summary>
    async Task Arrive(int count)
    {
        var k = new Clock();
        bool first = tags == null;
        k.Begin();
        Enter(count);
        k.End();
        double main = 0, render = 0, sumMain = 0, sumRender = 0;
        int read = UiAssets.AtlasMainReads;
        for (int i = 0; i < 30; i++)
        {
            var frame = new Clock();
            frame.Begin();
            await Step("rest", false);
            frame.End();
            main = Math.Max(main, frame.MainMs); render = Math.Max(render, frame.RenderMs);
            sumMain += frame.MainMs; sumRender += frame.RenderMs;
        }
        GD.Print(FormattableString.Invariant($"overhead [{count} arrive] setting up {k.MainMs:F1} ms; the dearest of 30 frames main {main:F1} render {render:F1} ms, all together {sumMain:F1} and {sumRender:F1} ms"));
        if (!first && !Settings.OriginalInventory && UiAssets.AtlasMainReads != read) fails.Add($"{count} arrive: the main thread read {UiAssets.AtlasMainReads - read} atlases ({UiAssets.AtlasMainUnnamedLast})");
    }

    void Leave()
    {
        tags.QueueFree(); bars.QueueFree(); numbers.QueueFree(); player.QueueFree();
        foreach (var p in players) p.Root.QueueFree();
        foreach (var m in mobs) m.Npc.Root.QueueFree();
        players.Clear(); mobs.Clear();
    }

    async Task Step(string state, bool on)
    {
        tick++;
        if (state != "rest") camera.RotationDegrees = new Vector3(-8, 4 * MathF.Sin(tick / 40f), 0);
        if (state == "fight" && on)
        {
            // a player's and a mob's health change in each frame, each about once a second
            if (tick % 60 < players.Count) players[tick % 60].Bar.Stat(1000 - tick * 7 % 900, 1000);
            var (npc, bar) = mobs[tick % Mobs];
            bar.Stat(1000 - tick * 13 % 900, 1000);
            numbers.OnNpc(npc, 1000 + tick * 7919 % 90000, tick % 5 == 0 ? 1 : 0, casterMe: tick % 4 == 0);
        }
        await Frame();
        RenderingServer.ForceDraw(false, GetProcessDeltaTime());
    }

    CanvasLayer[] Layers => new CanvasLayer[] { tags, bars, numbers };

    async Task Measure(int count, string state)
    {
        if (state == "fight")
        {
            foreach (var p in players) { p.Bar.Stance(true, 700, 1000); p.Bar.Stat(650, 1000); }
            foreach (var m in mobs) { m.Bar.Shown = true; m.Bar.Activate(900, 1000); }
        }
        for (int i = 0; i < 90; i++) await Step(state, true);
        double seconds = double.Parse(Env("MS2_OVERHEAD_SECONDS", "1"), CultureInfo.InvariantCulture);
        int rounds = int.Parse(Env("MS2_OVERHEAD_ROUNDS", "5"), CultureInfo.InvariantCulture);
        var view = screen.GetViewportRid();
        var runs = new[] { new List<Clock>(), new List<Clock>() };
        var draws = new double[2, 2];
        for (int r = 0; r < rounds; r++)
            for (int p = 0; p < 2; p++)
            {
                bool on = p == 0;
                foreach (var l in Layers) { l.Visible = on; l.ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled; }
                for (int i = 0; i < 40; i++) await Step(state, on);
                var k = new Clock();
                k.Begin();
                while (k.Elapsed < seconds) { await Step(state, on); k.Frames++; }
                runs[p].Add(k.End());
                // outside the timed run: reading the counters waits for the render thread
                for (int i = 0; i < 8; i++)
                {
                    await Step(state, on);
                    k.GpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) / 8;
                    draws[p, 0] += Info(view, RenderingServer.ViewportRenderInfo.DrawCallsInFrame) / 8.0 / rounds;
                    draws[p, 1] += Info(view, RenderingServer.ViewportRenderInfo.ObjectsInFrame) / 8.0 / rounds;
                }
            }
        foreach (var l in Layers) { l.Visible = true; l.ProcessMode = ProcessModeEnum.Inherit; }
        for (int i = 0; i < 30; i++) await Step(state, true);
        int nodes = Layers.Sum(Nodes);
        var alone = new List<string>();
        foreach (var only in Layers)
        {
            foreach (var l in Layers) l.Visible = l == only;
            for (int i = 0; i < 4; i++) await Step(state, true);
            alone.Add(FormattableString.Invariant($"{only.GetType().Name} {Info(view, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)}"));
        }
        foreach (var l in Layers) l.Visible = true;
        GD.Print($"overhead [{count} {state}] draws of each alone: {string.Join(", ", alone)}; {Ui.Native.SignSheet.Count}");
        for (int p = 0; p < 2; p++)
            GD.Print(FormattableString.Invariant($"overhead [{count} {state}] {(p == 0 ? "signs" : "none ")}: {draws[p, 0]:F0} draws {draws[p, 1]:F0} items, main {Middle(runs[p], k => k.MainMs):F3} render {Middle(runs[p], k => k.RenderMs):F3} gpu {Middle(runs[p], k => k.GpuMs):F3} ms, {Middle(runs[p], k => k.Bytes):F0} B, {(p == 0 ? nodes : 0)} nodes"));
        if (Env("MS2_OVERHEAD_SHOT", "") is { Length: > 0 } shot)
        {
            using var img = screen.GetTexture().GetImage();
            img.SavePng($"{shot}-{count}-{state}.png");
        }
    }

    static double Info(Rid view, RenderingServer.ViewportRenderInfo what) => RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Canvas, what);
    static double Middle(List<Clock> runs, Func<Clock, double> of) => runs.Select(of).OrderBy(v => v).ElementAt(runs.Count / 2);
    static int Nodes(Node n) => 1 + n.GetChildren(true).Sum(Nodes);
}

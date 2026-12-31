using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Net;
using Ms2Godot.World;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/first_sign.tscn, needs the game data and a renderer) of the first gauge of a session over a head: the frame that asks
/// for it takes no picture that is still to be read. The gauge of a shield, of a pet that is tamed, over a tomb and the icon of an effect
/// come some frames later, with what they show by then, and none is lost. The health bar of an npc waits for nothing: its pictures are read
/// from when the field is built. The same in the next field, once the layers of the last one took
/// the pictures with them, on a computer and on a phone, where the pictures wait packed and the game may go to the background meanwhile.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class FirstSignCheck : Node3D
{
    const int Self = 5, Pet = 6;
    readonly List<string> fails = new();
    void Is(bool ok, string what) { if (!ok) fails.Add(what); }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "first sign: ok" : $"first sign: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        Settings.OriginalInventory = false;
        var packs = PackSet.Shared(Settings.DataDir);
        var cam = new Camera3D { Compositor = Ms2Bloom.GammaOut() };
        AddChild(cam);
        cam.Current = true;
        var at = new Vector3(0, 0, -200);
        var root = new Node3D { Position = at };
        AddChild(root);
        await Field(packs, root, at, "the first field", null);
        Untaken("shows");

        var ui = FieldContents.Ui(packs);
        await LetGo(ui);
        await Field(packs, root, at, "the next field", null);

        await LetGo(ui);
        UiAssets.AtlasReads other = null;
        await Field(packs, root, at, "a field where another part reads the same pictures", null, () => other = ui.ReadAtlases(ShieldSignArt.Of(ui).Files, "another part"));
        Is(other != null, "the other part had nothing to read: the check proves nothing");
        UiAssets.DropAtlasReads(other);

        UiAssets.PacksWaiting = true;
        int pack = UiAssets.PackAfterMs;
        UiAssets.PackAfterMs = 50;
        await LetGo(ui);
        await Field(packs, root, at, "a phone's field", ui);
        UiAssets.PacksWaiting = false;
        UiAssets.PackAfterMs = pack;

        // one that left its field before the pictures were there
        var gone = new CanvasLayer();
        AddChild(gone);
        int given = 0;
        var marks = new MarkSigns(gone, FieldContents.Ui(packs), _ => given++);
        marks.Start();
        Is(marks.Unread, "the first mark did not wait: the check proves nothing");
        gone.Free();
        await Frames(120);
        Is(!marks.Unread && given == 0, "a layer that is gone still waits, or got its signs");
        Untaken("ends");
        NotBesideTheWorker(new UiAssets(packs));
        await LaidAhead(new UiAssets(packs));      // not the fields' own, whose gauges were shown
    }

    // the worker that reads a gauge's movie works out its places too: the frame of the first gauge, a death's among them, does not
    async Task LaidAhead(UiAssets ui)
    {
        foreach (var (name, art) in new (string, HeadSignArt)[] { ("over a tomb", TombSignArt.Of(ui)), ("of a shield", ShieldSignArt.Of(ui)), ("of a tamed pet", TamingSignArt.Of(ui)), ("of an npc's health", HpBarArt.Of(ui)) })
        {
            for (int i = 0; i < 600 && !art.Read; i++) await Frames(1);
            long before = GC.GetAllocatedBytesForCurrentThread(), from = System.Diagnostics.Stopwatch.GetTimestamp();
            bool usable = art.Usable;
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            GD.Print($"first sign: the gauge {name} is there in {ms:0.000} ms, {bytes} B");
            Is(usable && art.LaidOutAhead, $"the gauge {name} is laid out in the frame of the first one");
            Is(bytes < 8 << 10, $"the first gauge {name} allocates {bytes} B before it is drawn");
        }
    }

    // the frame of the first sign leaves the pictures alone while the worker still works out their places
    void NotBesideTheWorker(UiAssets ui)
    {
        var art = new SlowSignArt(ui);
        for (int i = 0; i < 6000 && !art.Begun; i++) System.Threading.Thread.Sleep(1);
        var usable = art.Usable;
        for (int i = 0; i < 6000 && !art.Done; i++) System.Threading.Thread.Sleep(1);    // the answer is the worker's, whether or not the frame waited
        Is(art.Done && !usable, "the slow sign's art is usable, or its worker did not end (the check sees nothing)");
        Is(art.BrokenBeside == null, $"the frame of the first sign wrote to the pictures beside the worker: {art.BrokenBeside}");
    }

    // a gauge whose places take a while, and one of whose atlases the packs lack
    sealed class SlowSignArt : Ui.Native.HeadSignArt
    {
        const string Movie = "uitamingbar";
        public volatile bool Begun, Done;
        public string BrokenBeside;
        public SlowSignArt(UiAssets ui) : base(ui, Movie, "slow signs", Ui.Native.TamingSignArt.Ask, Ui.Native.NativeWindowArt.StartPart(ui, Movie, Ui.Native.TamingSignArt.Ask)) => LayOutAhead();
        protected override string LayOut(Ui.Native.NativePictures pics)
        {
            if (Begun) return null;     // asked twice
            ((List<string>)Files).Add("no_such_atlas.dds");
            Begun = true;
            System.Threading.Thread.Sleep(300);
            BrokenBeside = pics.Broken;
            Done = true;
            return null;
        }
    }

    // the gauges of a new field, asked for with none of their pictures read. A frame that waits for a reader or reads itself fails.
    async Task Field(PackSet packs, Node3D root, Vector3 at, string name, UiAssets background, Action before = null)
    {
        var shields = new LiveShieldBars(packs) { SelfObjectId = () => Self, Viewer = () => root };
        shields.Resolve = id => id == Self ? new LiveShieldBars.Target(root, () => at, 0, () => default, () => 0) : null;
        var tamings = new LiveTamingBars(packs) { SelfObjectId = () => Self, Viewer = () => root };
        tamings.Resolve = id => id == Pet ? new LiveTamingBars.Target(root, () => at, () => false, () => 0f, 50, 0) : null;
        var icons = new LiveBuffBalloons(packs) { SelfObjectId = () => Self, Viewer = () => root };
        icons.Resolve = id => id == Self ? new LiveBuffBalloons.Target(root, () => at, true, () => default) : null;
        AddChild(shields);
        AddChild(tamings);
        AddChild(icons);
        var bars = new CanvasLayer();
        var health = new HpBarSigns(bars, FieldContents.Ui(packs));
        AddChild(bars);
        if (background == null) await Settled();
        int read = UiAssets.AtlasMainReads, waited = UiAssets.AtlasWaits;

        // each is asked for the first time, and asked again while its pictures are read
        before?.Invoke();
        var shield = shields.Of(Self);
        Is(shields.Signs.Unread, $"{name}: the first shield did not wait");
        shield?.Set(100, 100);
        shield?.SetShown(true);
        shields.Of(Self)?.Change(40, 100);
        tamings.Sync(Pet, Self, 2000);
        Is(tamings.Signs.Unread, $"{name}: the first tamed pet did not wait");
        tamings.Sync(Pet, Self, 3000);
        icons.Of(Self)?.Show(1, "icon", uint.MaxValue);
        Is(icons.Signs.Unread, $"{name}: the first icon of an effect did not wait");
        Untaken("asks");
        var hpArt = HpBarArt.Of(FieldContents.Ui(packs));
        if (background != null)
        {
            // to the background and back before the signs are up
            background.LetGoReadAhead();
            await Frames(1);
            background.LetGoReadAhead();
            background.ReadAhead();
        }
        // nobody but the layer itself has asked for the bar's pictures by now
        for (int i = 0; i < 600 && (shields.Signs.Unread || tamings.Signs.Unread || icons.Signs.Unread || health.Reading); i++) await Frames(1);
        Is(hpArt.Read, $"{name}: the pictures of the health bars are not read before the first bar");
        var bar = health.Add(Vector2.One);
        bool dirty = true;
        bar?.Draw(new Vector2(100, 100), 1, false, 40, 100, ref dirty);
        Is(bar is { IsClip: false, Raised: true, Drawn: true, Width: > 0 } && health.Paints == 1, $"{name}: the first health bar is not drawn in the frame it comes in");
        await Frames(3);
        Is(shields.Signs.Drawn && shields.Controller.Entities.TryGetValue(Self, out var s) && s.Active && s.Sign is ShieldSign && !s.Reopen && s.Cur == 40,
            $"{name}: the shield that was asked for is not up");
        Is(tamings.Signs.Drawn && tamings.Controller.Entities.TryGetValue(Pet, out var t) && t.Active && t.Sign is TamingSign && !t.Reopen && t.Cur == 3000,
            $"{name}: the gauge of the tamed pet is not up");
        Is(icons.Signs.Drawn && icons.Controller.Entities.TryGetValue(Self, out var b) && b.Active && b.Sign is EffectBalloonSign && !b.Reopen,
            $"{name}: the icon of the effect is not up");
        Is(UiAssets.AtlasMainReads == read && UiAssets.AtlasWaits == waited,
            $"{name}: frames read {UiAssets.AtlasMainReads - read} atlases themselves and waited for {UiAssets.AtlasWaits - waited}");
        shields.Free();
        tamings.Free();
        icons.Free();
        bars.Free();
    }

    // the pictures went with the signs, and what is kept of closed windows is taken by others
    async Task LetGo(UiAssets ui)
    {
        await Frames(2);
        ui.LetGoRecent();
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Frames(2);
        }
    }

    void Untaken(string when)
    {
        Is(HeadSignArt.TakenUnread.Count == 0, $"the frame that {when} took pictures that were not read yet: {string.Join(", ", HeadSignArt.TakenUnread)}");
    }

    // the workers are done with the movies, as they are long before the first of these comes in the game
    async Task Settled()
    {
        ulong from = Time.GetTicksMsec();
        while (Time.GetTicksMsec() - from < 3000) await Frames(1);
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}

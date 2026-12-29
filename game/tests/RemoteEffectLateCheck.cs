using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Audio;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_effect_late.tscn, game data) of the effects on other players whose files no play has read yet
/// (RegionSkills.Late.cs): the frame that asks reads no file and has the handle; the effect starts a few frames later, before the files the
/// field's preload had listed, and none of its frames reads a package; what is asked of it meanwhile (hidden, let go, stopped) holds; one
/// that is stopped, whose player left, or that was let go long ago leaves nothing. An own or an enemy's effect plays in the frame that asks.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteEffectLateCheck : Node3D
{
    const int Other = SoundMusicEffectState.CasterOtherPc, Own = SoundMusicEffectState.CasterMyPc;
    int fails;
    void Want(bool ok, string what) { if (ok) return; fails++; GD.PrintErr("remote effect late: FAIL " + what); }

    static int Living(Node root)
    {
        int n = root is EffectInstance { Finished: false } && !root.IsQueuedForDeletion() ? 1 : 0;
        for (int i = 0; i < root.GetChildCount(); i++) n += Living(root.GetChild(i));
        return n;
    }

    public override async void _Ready()
    {
        double late = RegionSkills.LateMs;
        try { await Run(); }
        catch (Exception e) { fails++; GD.PrintErr("remote effect late: FAIL " + e); }
        RegionSkills.LateMs = late;
        GD.Print($"remote effect late: {(fails == 0 ? "ALL OK" : fails + " FAILED")}");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        NifCache.Clear();
        // single-nif effects of skills that hang on their actor's node, sorted by what a stop does to them; read by a table of the check's own
        var seen = new EffectTable(packs);
        var loops = new List<string>(); var shots = new List<string>(); var stays = new List<string>(); var rest = new List<string>();
        var nifs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/ch/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            if (loops.Count >= 9 && shots.Count >= 5 && stays.Count >= 1 && rest.Count >= 20) break;
            var xml = entry["effect/".Length..];
            if (seen.Get(xml) is not { Count: 1 } parts || parts[0] is not { Type: "nif" } p || string.IsNullOrEmpty(p.FilePath) || !string.IsNullOrEmpty(p.EffectObjectKfm)
                || p.AttachKind != 1 || p.StartDelay > 0 || p.SkippedFor(EffectOwners.Of(Other, null)) || p.SkippedFor(EffectOwners.Of(Own, null)) || p.LodSkipLevel > 0 || !packs.Exists("Resource/Model/Effect", p.FilePath.Replace('\\', '/').ToLowerInvariant()) || !nifs.Add(p.FilePath)) continue;
            var list = p.Loop ? loops : p.NotForceStop && p.Duration > 0.5f ? stays : p.Duration > 0.5f ? shots : rest;
            if (list == loops && loops.Count >= 9 || list == shots && shots.Count >= 5) list = rest;
            list.Add(xml);
        }
        Want(loops.Count >= 9 && shots.Count >= 5 && rest.Count >= 20, $"the effects: {loops.Count} loops, {shots.Count} shots, {stays.Count} staying, {rest.Count} others");
        if (fails > 0) return;

        var fx = new RegionSkills(packs, mb);
        AddChild(fx);
        using var lease = new NifCache.Lease();
        var pre = new EffectPreload(packs, mb, lease);
        AddChild(pre);
        // a plain node carries an attach type 1 part as a model's root does
        Node3D Actor() { var a = new Node3D(); a.SetMeta(EffectAttach.PlainNodeMeta, true); AddChild(a); return a; }
        async Task<int> Until(Func<bool> done, int frames = 900) { int n = 0; while (!done() && n < frames) { await Frame(); n++; } return n; }
        async Task Settle() => await Until(() => fx.LateWaiting == 0);

        // the control: without the preload the asking frame reads the effect's files (as it did for every player's first one)
        using (var reads = new MainThreadReads())
        {
            Want(fx.SpawnOn(loops[0], Actor(), Other) != 0, "an effect without the preload plays");
            Want(reads.All.Any(r => r.Entry.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)), "without the preload its frame reads the nif");
        }
        fx.Preload = pre;

        // the first ask of a file, beside twenty files listed before it
        foreach (var f in rest) pre.AddFile(f, Other);
        var actor = Actor();
        int listed = pre.Pending;
        using (var reads = new MainThreadReads())
        {
            int h = fx.SpawnOn(loops[1], actor, Other);
            Want(h != 0 && fx.IsKept(h) && fx.IsKeptLive(h) && Living(actor) == 0, "the handle is given while the files are read");
            int n = await Until(() => fx.LateWaiting == 0);
            Want(Living(actor) == 1 && fx.IsKept(h) && fx.IsLooping(h), $"it plays when they are read ({n} frames)");
            Want(pre.Files < listed / 2, $"before the files listed first ({pre.Files} of {listed} were done)");
            var bad = reads.Except();
            Want(bad.Count == 0, "the main thread read " + string.Join("; ", bad.Take(4)));
            GD.Print($"remote effect late: {loops.Count} loops, {shots.Count} shots, {stays.Count} staying; started after {n} frames, {pre.Files} of {listed + 1} listed files done");
            // the same file again: in the asking frame, no read
            var second = Actor();
            int again = fx.SpawnOn(loops[1], second, Other);
            Want(Living(second) == 1 && reads.All.Count == bad.Count, "a file read before plays at once");
            fx.FadeOut(h, 0); fx.FadeOut(again, 0);
            Want(Living(actor) == 0 && !fx.IsKept(h), "stopped as any other");
        }

        // the own player's and an enemy's
        foreach (var (file, kind, danger) in new[] { (loops[2], Own, false), (loops[3], Other, true) })
        {
            var a = Actor();
            fx.SpawnOn(file, a, kind, danger: danger);
            Want(Living(a) == 1 && fx.LateWaiting == 0, $"kind {kind}, enemy {danger}: in the frame that asks");
        }

        // stopped while it waits
        var quiet = Actor();
        int dropped = fx.LateDropped, stopped = fx.SpawnOn(loops[4], quiet, Other);
        fx.FadeOut(stopped, 0);
        Want(!fx.IsKept(stopped), "a stopped one has no handle");
        await Settle();
        Want(Living(quiet) == 0 && fx.LateDropped == dropped + 1, "a loop stopped before its start never shows");

        // let go while it waits: a one-shot plays to its end, a loop does not stay
        var shot = Actor();
        int flash = fx.SpawnOn(shots[0], shot, Other), loop = fx.SpawnOn(loops[5], shot, Other);
        fx.Release(flash); fx.Release(loop);
        Want(!fx.IsKept(flash) && !fx.IsKept(loop), "let go: no handle");
        RegionSkills.LateMs = 60000;   // a busy machine's reads
        await Settle();
        Want(Living(shot) == 1, $"the one-shot let go plays, the loop does not ({Living(shot)} living)");

        // a skill state's end while it waits
        var state = Actor();
        fx.ReleaseFromState(fx.SpawnOn(shots[1], state, Other));
        await Settle();
        Want(Living(state) + Living(fx) >= 1, "a state's one-shot plays on");

        if (stays.Count > 0)
        {
            var hit = Actor();
            fx.FadeOut(fx.SpawnOn(stays[0], hit, Other), 0);
            await Settle();
            Want(Living(hit) + Living(fx) >= 1, "a part that plays on after a stop shows after one that came first");
        }

        // hidden while it waits
        var hiddenOn = Actor();
        int hidden = fx.SpawnOn(loops[6], hiddenOn, Other);
        fx.SetVisible(hidden, false);
        await Settle();
        bool shown = hiddenOn.GetChildren().OfType<Node3D>().Any(static c => c.Visible);
        Want(Living(hiddenOn) == 1 && !shown, "a hidden one starts hidden");
        fx.SetVisible(hidden, true);
        Want(hiddenOn.GetChildren().OfType<Node3D>().Any(static c => c.Visible), "and shows when it is shown");

        // its player leaves; its layer leaves; let go too long ago
        var leaves = Actor(); var layer = Actor(); var child = Actor(); child.Reparent(layer); var old = Actor();
        int gone = fx.SpawnOn(loops[7], leaves, Other), under = fx.SpawnOn(loops[8], child, Other);
        fx.EndEffectsOn(layer);
        Want(!fx.IsKept(under), "a layer's end takes the waiting one");
        leaves.Free();
        RegionSkills.LateMs = -1;
        dropped = fx.LateDropped;
        fx.Release(fx.SpawnOn(shots[2], old, Other));
        await Settle();
        Want(!fx.IsKept(gone) && Living(child) == 0 && Living(old) == 0 && fx.LateDropped == dropped + 2, "a player gone, or an ask too old: nothing plays");

        // the field goes while one waits
        fx.SpawnOn(shots[3], Actor(), Other);
        Want(fx.LateWaiting == 1, "one waits");
        RemoveChild(fx);
        Want(fx.LateWaiting == 0, "the field's end drops it");
        fx.Free(); pre.Free();
    }
}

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
            if (loops.Count >= 9 && shots.Count >= 5 && stays.Count >= 1 && rest.Count >= 28) break;
            var xml = entry["effect/".Length..];
            if (seen.Get(xml) is not { Count: 1 } parts || parts[0] is not { Type: "nif" } p || string.IsNullOrEmpty(p.FilePath) || !string.IsNullOrEmpty(p.EffectObjectKfm)
                || p.AttachKind != 1 || p.StartDelay > 0 || p.SkippedFor(EffectOwners.Of(Other, null)) || p.SkippedFor(EffectOwners.Of(Own, null)) || p.LodSkipLevel > 0 || !packs.Exists("Resource/Model/Effect", p.FilePath.Replace('\\', '/').ToLowerInvariant()) || !nifs.Add(p.FilePath)) continue;
            var list = p.Loop ? loops : p.NotForceStop && p.Duration > 0.5f ? stays : p.Duration > 0.5f ? shots : rest;
            if (list == loops && loops.Count >= 9 || list == shots && shots.Count >= 5) list = rest;
            list.Add(xml);
        }
        Want(loops.Count >= 9 && shots.Count >= 5 && rest.Count >= 28, $"the effects: {loops.Count} loops, {shots.Count} shots, {stays.Count} staying, {rest.Count} others");
        if (fails > 0) return;
        var spare = rest.GetRange(20, 8);   // for the hits and the crowd: none of them listed
        rest.RemoveRange(20, rest.Count - 20);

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

        await Crowd(fx, pre, mb, loops.Count > 9 ? loops[9] : spare[^1], Actor());

        // the own player's and an enemy's
        foreach (var (file, kind, danger) in new[] { (loops[2], Own, false), (loops[3], Other, true) })
        {
            var a = Actor();
            fx.SpawnOn(file, a, kind, danger: danger);
            Want(Living(a) == 1 && fx.LateWaiting == 0, $"kind {kind}, enemy {danger}: in the frame that asks");
        }

        // where players fight each other: the same, and a hit's
        pre.AtOnce = true;
        var duel = Actor();
        fx.SpawnOn(spare[^2], duel, Other);
        Want(Living(duel) == 1 && fx.LateWaiting == 0, "where players fight each other: in the frame that asks");
        pre.AtOnce = false;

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

        // its player left and its body only waits for the deletion
        RegionSkills.LateMs = 60000;
        var body = new CharacterBody3D(); AddChild(body);
        var part = Actor(); part.Reparent(body);
        dropped = fx.LateDropped;
        fx.SpawnOn(shots[4], part, Other);
        body.SetMeta("ms2_left", true);
        await Settle();
        Want(Living(part) == 0 && fx.LateDropped == dropped + 1, "an effect starts on the hidden body of a player who left");
        body.Free();

        await Hits(packs, mb, pre, spare, Actor, Until);
        await Steps(packs, mb, pre, Until);
        await Strips(packs, mb, pre, lease, Until);

        // the field goes while one waits
        fx.SpawnOn(shots[3], Actor(), Other);
        Want(fx.LateWaiting == 1, "one waits");
        RemoveChild(fx);
        Want(fx.LateWaiting == 0, "the field's end drops it");
        fx.Free(); pre.Free();
    }

    /// <summary>An effect asked while a crowd waits for its bodies: every frame works on its file, and the end of a file leaves the
    /// pixels a half made body still needs.</summary>
    async Task Crowd(RegionSkills fx, EffectPreload pre, ModelBuilder mb, string file, Node3D actor)
    {
        const string Body = "a half made body's pixels";
        mb.Stage(Body, Image.CreateEmpty(4, 4, false, Image.Format.Rgba8));
        int steps0 = pre.Steps, files0 = pre.Files, frames = 0, idle = 0;
        fx.SpawnOn(file, actor, Other);
        Want(fx.LateWaiting == 1, "the crowd's effect waits for its file");
        while (fx.LateWaiting > 0 && frames++ < 20000)
        {
            int before = pre.Steps;
            ArrivalTime.PlayersWait = true;
            await Frame();
            if (before > steps0 && pre.Steps == before) idle++;
        }
        ArrivalTime.PlayersWait = false;
        int steps = pre.Steps - steps0;
        GD.Print($"remote effect late: behind a crowd {steps} steps, {idle} frames without one between them");
        Want(steps > 1 && idle <= 2 + steps / 10, $"while players wait for their bodies {idle} frames did not work on the file of an effect ({steps} steps)");
        Want(pre.Files > files0, "the file of an effect was not done");
        using var kept = mb.Unstage(Body);
        Want(kept != null, "the end of an effect file let go of a half made body's pixels");
    }

    /// <summary>The hits and projectile ends (CombatLayer.Late.cs): files no play has read, at a place and on an actor.</summary>
    async Task Hits(PackSet packs, ModelBuilder mb, EffectPreload pre, List<string> files, Func<Node3D> actor, Func<Func<bool>, int, Task<int>> until)
    {
        var place = new Node3D();
        AddChild(place);
        var combat = new CombatLayer(packs, mb, EffectTable.For(packs), place) { Preload = pre };
        double late = CombatLayer.LateMs;
        CombatLayer.LateMs = 60000;   // a busy machine's reads
        async Task Played() => await until(() => { combat.Process(0); return combat.LateWaiting == 0; }, 900);
        var target = actor(); var leaves = actor(); var old = actor();
        using (var reads = new MainThreadReads())
        {
            combat.PlayEffect(files[0], new Vector3(100, 0, 0), 0f, Other);
            combat.PlayEffectOn(files[1], target, Other);
            combat.PlayEffectOn(files[2], leaves, Other);
            Want(Living(place) + Living(target) == 0 && combat.LateWaiting == 3, "another player's first hits wait for their files");
            leaves.Free();
            await Played();
            Want(combat.LatePlayed == 2 && combat.LateDropped == 1, $"they play when they are read, not on one that left ({combat.LatePlayed} played, {combat.LateDropped} not)");
            Want(Living(place) + Living(target) >= 2, "at their place and on their actor");
            var bad = reads.Except();
            Want(bad.Count == 0, "a hit's file was read on the main thread: " + string.Join("; ", bad.Take(4)));
            int living = Living(place);
            combat.PlayEffect(files[0], Vector3.Zero, 0f, Other);
            Want(combat.LateWaiting == 0 && Living(place) == living + 1, "a hit read before plays at once");
        }
        combat.PlayEffect(files[3], Vector3.Zero, 0f, Own);
        combat.PlayEffect(files[4], Vector3.Zero, 0f, Other, danger: true);
        Want(combat.LateWaiting == 0, "the own player's and an enemy's play in the frame that asks");
        CombatLayer.LateMs = -1;
        combat.PlayEffectOn(files[5], old, Other);
        combat.Process(0);
        Want(combat.LateWaiting == 0 && Living(old) == 0 && combat.LateDropped == 2, "one too long after its hit does not play");
        CombatLayer.LateMs = late;
        place.Free();
    }

    /// <summary>Effects of swooshes and ribbons alone whose list an earlier field read: what the strips draw is not here any more.</summary>
    async Task Strips(PackSet packs, ModelBuilder mb, EffectPreload pre, NifCache.Lease lease, Func<Func<bool>, int, Task<int>> until)
    {
        var table = EffectTable.For(packs);
        string look = null, loose = null;
        foreach (var entry in packs.List("Xml").Where(static e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var xml = entry["effect/".Length..];
            if (table.Get(xml) is not { Count: > 0 } parts || !parts.TrueForAll(static p => p.Strip != null && p.StartDelay <= 0 && p.LodSkipLevel == 0 && !p.SkippedFor(EffectOwners.Of(Other, null)))) continue;
            if (parts.TrueForAll(static p => p.Strip.NifPath.Length > 0)) look ??= xml;
            else if (parts.TrueForAll(static p => p.Strip is { NifPath: "", TexturePath: not "" })) loose ??= xml;
            if (look != null && loose != null) break;
        }
        Want(look != null, "a strip with the look of a nif");
        Want(loose != null, "a strip with a texture of its own");
        // what the strips of a file draw and the caches lack
        List<string> Missing(string file)
        {
            var gone = new List<string>();
            void Texture(string archive, string entry) { if (packs.Exists(archive, entry) && !NifCache.HasTexture(packs, mb.TextureKey(archive, entry))) gone.Add(entry); }
            foreach (var strip in table.Get(file).Select(static p => p.Strip))
            {
                if (strip.NifPath.Length == 0) { if (EffectStripParam.TextureEntry(strip.TexturePath) is { } entry) Texture(CombatLayer.EffectArchive, entry); continue; }
                string nif = strip.NifPath.Replace('\\', '/').ToLowerInvariant();
                if (!NifCache.HasModel(packs, CombatLayer.SceneKey(nif))) { gone.Add(nif); continue; }
                if (CombatLayer.SharedScene(packs, mb, nif, CombatLayer.ClassOf(Other), lease, "effect scene")?.WalkedMesh is { } mesh)
                    foreach (var map in new[] { "base", "detail", "glow" })
                        if (mesh.Textures.TryGetValue(map, out var name) && !string.IsNullOrEmpty(name) && mb.FindQuiet(name) is { Entry: not null } at) Texture(at.Archive, at.Entry);
            }
            return gone;
        }
        foreach (var file in new[] { look, loose })
        {
            if (file == null) continue;
            var before = Missing(file);
            Want(before.Count > 0, $"{file}: all its strips draw is here before (the check sees nothing)");
            Want(!pre.Ready(file), $"{file} counts as ready without {string.Join(", ", before)}");
            pre.Urgent(file, Other);
            int n = await until(() => pre.Ready(file), 900);
            var after = Missing(file);
            Want(pre.Ready(file) && after.Count == 0, $"{file}: ready without {string.Join(", ", after)}");
            GD.Print($"remote effect late: strips of {file}: {before.Count} files to read, ready after {n} frames");
        }
    }

    /// <summary>The steps on a ground no one stepped on (GroundEffects).</summary>
    async Task Steps(PackSet packs, ModelBuilder mb, EffectPreload pre, Func<Func<bool>, int, Task<int>> until)
    {
        var table = new GroundEffectTable(p => { try { return System.Text.Encoding.UTF8.GetString(packs.Read("Xml", p)); } catch (Exception) { return null; } });
        var seen = new EffectTable(packs);
        string ground = null, action = null;
        foreach (var entry in packs.List("Xml").Where(static e => e.StartsWith("groundeffect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var name = entry["groundeffect/".Length..^".xml".Length];
            foreach (var (act, blocks) in new GroundEffectTable(p => System.Text.Encoding.UTF8.GetString(packs.Read("Xml", p))).Actions(name))
                if (blocks.Any(b => b.Any(f => f.Length > 0 && !pre.Ready(f) && seen.Get(f) is { } parts && parts.Any(static x => x.Type == "nif")))) { ground = name; action = act; break; }
            if (ground != null) break;
        }
        Want(ground != null, "a ground with a visible step no play has read");
        if (ground == null) return;
        var fx = new GroundEffects(packs, mb) { CasterKind = Other, Preload = pre };
        AddChild(fx);
        var picked = new List<string>();
        void Step()
        {
            if (!fx.GroundRead(table, ground)) return;
            table.PickFiles(ground, action, new Random(1), picked);
            foreach (var f in picked) { fx.Play(f, Vector3.Zero, 0f); table.SoundsOf(f); }
        }
        using (var reads = new MainThreadReads())
        {
            Step();
            Want(fx.Played == 0, "the first step on a ground shows nothing while its files are read");
            int n = await until(() => { Step(); return fx.Played > 0; }, 900);
            Want(fx.Played > 0, $"the later ones show it ({n} frames)");
            var bad = reads.Except();
            Want(bad.Count == 0, "a step's file was read on the main thread: " + string.Join("; ", bad.Take(4)));
        }
        fx.Free();
    }
}

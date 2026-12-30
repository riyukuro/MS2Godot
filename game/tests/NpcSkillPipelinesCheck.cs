using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Whether the effects of the npcs' skills draw without a pipeline made in play (res://tests/npc_skill_pipelines.tscn, on a display, game
/// data): for each npc the field's own preparation runs (PlayShaders, <see cref="EffectPreload.AddNpc"/>, the frames that draw it), then each
/// effect file it listed plays once, plain, and those the client turns along a hit's direction (<see cref="EffectPreload.Turned"/>) once more
/// mirrored, and the pipelines the renderer makes meanwhile are counted. The general ones
/// (surface, draw) hold the frame that draws them; the specialised ones are made beside it. For each file with such a pipeline the shader
/// forms on the screen that nothing had made ready are named.
/// Run with --fixed-fps 20: a file then plays for four seconds of its own time, the late parts too, whatever the drawing takes. The longest
/// frame of each such file is printed beside its counts and not judged.
/// -- --npcs a,b,.. names the npcs; -- --fields a,b,.. (or "all") takes those the fields can spawn; -- --part i/n one part of them.
/// -- --together n plays up to n files of an npc at a time, for the sweep over all npcs: a group with a pipeline names all its files, and a
/// run with --npcs then finds the one.
/// Quits with 0 when no general pipeline was made, else 1.
/// </summary>
public partial class NpcSkillPipelinesCheck : Node3D
{
    const int First = 30, Settle = 12, Shown = 80, Quiet = 4;
    static readonly RenderingServer.RenderingInfo[] Kinds = {
        RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface,
        RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization };

    static long[] Made() => Array.ConvertAll(Kinds, static k => (long)RenderingServer.GetRenderingInfo(k));
    static string Arg(string name) => OS.GetCmdlineUserArgs() is var a && Array.IndexOf(a, name) is var i and >= 0 && i + 1 < a.Length ? a[i + 1] : null;

    PackSet packs;
    readonly List<int> npcs = new();
    readonly HashSet<string> played = new(StringComparer.OrdinalIgnoreCase), turned = new(StringComparer.OrdinalIgnoreCase);
    readonly SortedDictionary<string, (int Files, string First)> causes = new(StringComparer.Ordinal);
    readonly NifCache.Lease lease = new();
    ModelBuilder builder;
    CombatLayer combat;
    Node3D field;
    EffectPreload pre;
    List<(string Xml, bool Mirrored)> files;
    int frame, npc = -1, file, together = 1, left, phase, bad, total, mirrored, general, special;
    long[] before;
    long last;
    double longest, longestAll;
    readonly HashSet<string> missing = new();

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        packs = PackSet.Shared(Settings.DataDir);
        GlowPass.Wanted = true;
        RendererSettings.SetDisplayColours(GetViewport(), true);
        var camera = new Camera3D { Position = new Vector3(0, 500, 900), Far = 100000, Current = true, Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { new Ms2Bloom() } } };
        AddChild(camera);
        camera.LookAt(Vector3.Zero);
        GlowPass.Attach(this, camera);
        AddChild(new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-60, 30, 0) });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(4000, 4000) } });
        ModelBuilder.LoadShaderFiles();
        PlayShaders.Start();
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
        AddChild(field = new Node3D());
        combat = new CombatLayer(packs, builder, EffectTable.For(packs), field) { Lease = lease };
        Choose();
    }

    void Choose()
    {
        var all = new SortedSet<int>();
        if (Arg("--fields") is { } fields)
        {
            var ids = fields == "all" ? null : fields.Split(',').Select(int.Parse).ToHashSet();
            var flats = new FlatLibrary(packs);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var fd in FieldData.Rows(packs).Select(r => FieldData.FromEntry(packs, r)).Where(static f => !string.IsNullOrEmpty(f?.XBlock)))
            {
                if (ids != null ? !ids.Contains(fd.Id) : !seen.Add(fd.XBlock)) continue;
                FieldMap map;
                try { map = FieldMap.Load(packs, flats, fd.XBlock); }
                catch (Exception) { continue; }   // a field without its block file
                foreach (var e in map.Entities)
                    if (e.HasMixin("SpawnPointNPC")) all.UnionWith(World.FieldNpcs.NpcIds(e));
                    else if (e.HasMixin("MS2RegionSpawnBase") && int.TryParse(e.Get("SpawnPointID"), out int sp) && World.FieldContents.Regions(packs)?.Find(fd.Id, sp) is { Population: > 0 } r)
                        all.UnionWith(World.FieldContents.Regions(packs).Candidates(r).Select(static c => c.Item1));
            }
        }
        else all.UnionWith((Arg("--npcs") ?? "23000101").Split(',').Select(int.Parse));
        together = int.Parse(Arg("--together") ?? "1");
        var part = (Arg("--part") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        npcs.AddRange(all.Where((_, i) => i % part[1] == part[0]));
        GD.Print($"npc skill pipelines: {npcs.Count} npcs");
    }

    public override void _Process(double delta)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = (now - last) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        last = now;
        if (phase == 2 && ms > longest) longest = ms;
        if (++frame < First) return;
        if (frame == First) { PlayShaders.Finish(); left = Settle; }
        if (left > 0) { left--; if (phase == 2 && (left % 8 == 0 || left > Shown - 4)) Look(); return; }
        switch (phase)
        {
            case 0:   // the next npc: its field's preparation
                if (++npc >= npcs.Count) { End(); return; }
                pre?.QueueFree();
                AddChild(pre = new EffectPreload(packs, builder, lease));
                pre.AddNpc(npcs[npc]);
                while (pre.Step()) { }
                files = new();
                foreach (var xml in pre.NpcFiles)
                {
                    if (played.Add(xml)) files.Add((xml, false));
                    // a file another npc's row played plain may be a hit's here
                    if (pre.Turned(xml) && turned.Add(xml)) files.Add((xml, true));
                }
                file = -1;
                if (npc % 100 == 99) GD.Print($"npc skill pipelines: {npc + 1} npcs, {total} plays so far, {bad} with a pipeline");
                phase = 1;
                left = files.Count == 0 ? 0 : Settle;
                return;
            case 1:   // nothing is being made any more: the next file plays
                if ((file += file < 0 ? 1 : together) >= files.Count) { phase = 0; return; }
                missing.Clear();
                before = Made();
                longest = 0;
                foreach (var (xml, turn) in Group())
                    combat.PlayEffect(xml, Vector3.Zero, turn ? Basis.FromScale(new Vector3(-1, 1, 1)) : Basis.Identity, Ms2.Audio.SoundMusicEffectState.CasterBoss);
                phase = 2;
                left = Shown;
                return;
            case 2:
                Count();
                foreach (var child in field.GetChildren()) child.Free();
                phase = 1;
                left = Quiet;
                return;
        }
    }

    IEnumerable<(string Xml, bool Mirrored)> Group() => files.Skip(file).Take(together);

    void Look()
    {
        void Walk(Node n)
        {
            if (n is GeometryInstance3D { } g && g.IsVisibleInTree())
            {
                var mesh = g switch { MeshInstance3D m => m.Mesh, MultiMeshInstance3D m => m.Multimesh?.Mesh, _ => null };
                for (int i = 0, c = mesh?.GetSurfaceCount() ?? 0; i < c; i++)
                {
                    var mat = g.MaterialOverride ?? (g as MeshInstance3D)?.GetActiveMaterial(i) ?? mesh.SurfaceGetMaterial(i);
                    if (mat is not ShaderMaterial { Shader: { } s }) { if (mat != null) missing.Add("no shader material: " + mat.GetClass()); continue; }
                    ulong format = mesh is ArrayMesh a ? (ulong)a.SurfaceGetFormat(i) : EffectInstance.QuadFormat;
                    if (!ShaderStore.Drawable(s, format)) missing.Add($"{(ShaderStore.IsReady(s) ? "translated" : "unknown")} {format:x} {Name(s)} by {n.GetType().Name} {n.Name}");
                }
            }
            for (int i = 0, c = n.GetChildCount(); i < c; i++) Walk(n.GetChild(i));
        }
        Walk(field);
    }

    static string Name(Shader s)
    {
        var lines = s.Code.Split('\n');
        return string.Join(' ', lines.Where(static l => l.StartsWith("render_mode", StringComparison.Ordinal) || l.StartsWith("#define", StringComparison.Ordinal)).Select(static l => l.Trim())) + $" [{s.Code.Length}]";
    }

    void Count()
    {
        var made = Made().Zip(before, static (a, b) => a - b).ToArray();
        total += Group().Count();
        mirrored += Group().Count(static f => f.Mirrored);
        special += (int)made[3];
        longestAll = Math.Max(longestAll, longest);
        if (made[0] + made[1] + made[2] == 0) return;
        bad++;
        general += (int)(made[0] + made[1] + made[2]);
        string xml = string.Join(", ", Group().Select(static f => f.Xml + (f.Mirrored ? " (mirrored)" : "")));
        GD.Print($"npc skill pipelines: BAD npc {npcs[npc]} mesh {made[0]}, surface {made[1]}, draw {made[2]}, special {made[3]}, longest frame {longest:F1} ms: {xml}");
        foreach (var m in missing)
        {
            GD.Print("    " + m);
            int at = m.LastIndexOf(" by ", StringComparison.Ordinal); string key = at >= 0 ? m[..at] : m;
            causes[key] = causes.TryGetValue(key, out var c) ? (c.Files + 1, c.First) : (1, xml);
        }
        if (missing.Count == 0) GD.Print("    every form on the screen was made ready");
    }

    void End()
    {
        SetProcess(false);
        foreach (var (key, c) in causes.OrderByDescending(static c => c.Value.Files)) GD.Print($"cause\t{c.Files}\t{key}\t{c.First}");
        bool ok = bad == 0 && total > 0;
        GD.Print($"npc skill pipelines: {npcs.Count} npcs, {total} plays ({mirrored} mirrored), {bad} with {general} general pipelines made in play, {special} specialised, {ShaderStore.DrawCount} forms compiled ahead, longest frame {longestAll:F1} ms: {(ok ? "OK" : "FAIL")}");
        lease.Dispose();
        GetTree().Quit(ok ? 0 : 1);
    }
}

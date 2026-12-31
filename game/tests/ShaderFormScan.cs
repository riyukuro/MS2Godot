using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// The scan of the data for shader forms (res://tests/shader_form_scan.tscn, headless, game data): every model of the archives
/// as a character mesh, a field mesh and an effect, each asked for the forms it can draw in by the functions the game picks
/// them with (<see cref="ShaderFormList"/>). It fails when a mesh takes a form that shaders/shader_forms.txt does not have, or
/// has without the mesh's vertex format, for such a form would be compiled in the middle of play; and when the list names a
/// form whose text the builders no longer make.
/// "-- --step N" takes every Nth file (the test's run); "-- --write FILE" adds what the data asks for to the list and
/// writes it there (run it once per data set, FILE the list itself); "-- --stats FILE" writes which archives ask for each form.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when the list holds all, else 1.
/// </summary>
public partial class ShaderFormScan : Node
{
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Npc", "Resource/Model/Character" };

    sealed class Seen { public readonly HashSet<ulong> Formats = new(); public int Uses; public string First; public readonly SortedDictionary<string, int> From = new(StringComparer.Ordinal); }

    readonly Dictionary<Shader, Seen> seen = new();
    readonly object fieldGate = new();
    readonly List<string> fails = new();
    int files, unread, meshes;

    public override void _Ready()
    {
        var clock = Stopwatch.StartNew();
        var args = OS.GetCmdlineUserArgs();
        string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        int code = 1;
        try
        {
            bool glow = GlowPass.Wanted;
            GlowPass.Wanted = true;
            Walk(Math.Max(1, (Arg("--step") ?? "1").ToInt()));
            Leaders();
            GlowPass.Wanted = glow;
            var found = Named();
            Report(found, clock, Arg("--stats"));
            if (Arg("--write") is { } file) Write(found, file);
            else Hold(found);
            if (files == 0) fails.Add("no model read");
            foreach (var f in fails.Take(12)) GD.PrintErr("shader form scan: FAIL " + f);
            GD.Print($"shader form scan: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})")}, {clock.Elapsed.TotalSeconds:F1} s");
            code = fails.Count == 0 ? 0 : 1;
        }
        catch (Exception e) { GD.PrintErr($"shader form scan: FAIL {e}"); }
        GetTree().Quit(code);
    }

    // the rarities' effects as the items on the ground draw them (SharedEffects)
    void Leaders()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var skills = new World.RegionSkills(packs, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs));
        AddChild(skills);
        var table = new Ms2.Formats.World.ItemDropTable(packs);
        foreach (var effect in table.Grades.Select(table.GradeEffect).Where(static e => !string.IsNullOrEmpty(e)).Distinct())
        {
            if (skills.OneLoop(effect) is not var (part, scene, _)) { GD.Print($"shader form scan: {effect} is played by each item"); continue; }
            foreach (bool soft in new[] { false, true })   // the depth of field option's
            {
                Net.EffectInstance.SoftParticles = soft;
                var leader = Net.EffectInstance.Leader(scene, skills.Builder, 1, part.UseLighting);
                foreach (var (s, f) in Net.SharedEffects.Forms(leader))
                {
                    if (!seen.TryGetValue(s, out var e)) seen[s] = e = new Seen { First = effect };
                    e.Formats.Add(f);
                    e.Uses++;
                    e.From["shared effect"] = e.From.GetValueOrDefault("shared effect") + 1;
                }
                leader.Free();
            }
            Net.EffectInstance.SoftParticles = false;
        }
        skills.Free();
    }

    void Walk(int step)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        _ = ModelBuilder.CharacterShaderOf("cull_back", "");   // the shader files are read here, not on the workers
        _ = ModelBuilder.GlowFormOf("");
        _ = ModelBuilder.FieldFormCode("");
        foreach (var archive in Archives)
        {
            var list = packs.List(archive).Where(static f => f.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(static f => f, StringComparer.Ordinal).Where((_, i) => i % step == 0).ToArray();
            string from = archive[(archive.LastIndexOf('/') + 1)..];
            Parallel.ForEach(Partitioner.Create(list, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount * 3 / 4) }, nif => File(packs, spec, archive, from, nif));
        }
    }

    void File(PackSet packs, NifSpec spec, string archive, string from, string nif)
    {
        var mine = new List<(Shader, ulong, string)>();
        int count = 0;
        try
        {
            var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif)));
            Ms2.Formats.World.NightGlow.Mark(archive, nif, md, true);
            count = md.Meshes.Count;
            foreach (var m in md.Meshes)
            {
                foreach (var use in Enum.GetValues<ModelBuilder.FormUse>())
                    ModelBuilder.CharacterFormsOf(m, true, true, use, (s, f) => mine.Add((s, f, $"{from} character {use}")));
                if (from is "Map" or "Item")
                    lock (fieldGate) ModelBuilder.FieldFormsOf(m, (s, f) => mine.Add((s, f, $"{from} field")));
            }
        }
        catch (Exception) { System.Threading.Interlocked.Increment(ref unread); }   // a file the reader refuses is the format tests' matter
        if (from is "Effect" or "Map")
            try
            {
                var scene = EffectScene.Load(GlowWeights.Load(spec, packs, archive, nif));
                foreach (var mirrored in new[] { false, true })
                    foreach (var soft in new[] { false, true })
                    {
                        // placed in the field, then played: a mesh drawn alike both times counts once
                        string kind = $"{from} effect{(mirrored ? " mirrored" : "")}{(soft ? " soft" : "")}";
                        var placed = new HashSet<(Shader, ulong)>();
                        Net.EffectInstance.FormsOf(scene, mirrored, soft, true, (s, f) => { placed.Add((s, f)); mine.Add((s, f, kind)); });
                        Net.EffectInstance.FormsOf(scene, mirrored, soft, true, (s, f) => { if (!placed.Contains((s, f))) mine.Add((s, f, kind)); }, played: true);
                    }
            }
            catch (Exception) { System.Threading.Interlocked.Increment(ref unread); }
        lock (seen)
        {
            files++;
            meshes += count;
            foreach (var (s, f, at) in mine)
            {
                if (!seen.TryGetValue(s, out var e)) seen[s] = e = new Seen { First = $"{nif} ({at})" };
                e.Formats.Add(f);
                e.Uses++;
                e.From[at] = e.From.GetValueOrDefault(at) + 1;
            }
        }
    }

    /// <summary>The forms found by the text the list names them with. An effect form goes by the name its class lists the text
    /// under, which the shader check draws too: a text without one is a form neither knows.</summary>
    Dictionary<string, (ShaderFormList.Form Form, Seen Seen)> Named()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, code) in Net.EffectInstance.ShaderForms()) names.TryAdd(code, name);
        var found = new Dictionary<string, (ShaderFormList.Form, Seen)>(StringComparer.Ordinal);
        foreach (var (s, e) in seen)
        {
            var formats = e.Formats.Order().ToArray();
            ShaderFormList.Form form;
            if (ModelBuilder.NameOfForm(s) is { } n) form = new(n.Family, n.Modes, n.Defines, formats, e.Uses);
            else if (names.TryGetValue(s.Code, out var name)) form = new("effect", name, "", formats, e.Uses);
            else if (Net.EffectInstance.FixedName(s, names.GetValueOrDefault) is { } set) form = new("effect", set, "", formats, e.Uses);
            else { fails.Add($"{e.First}: a shader no list of forms has"); continue; }
            if (ShaderFormList.Code(form) != s.Code) fails.Add($"{e.First}: the text of {form.Key} is not the one the mesh takes");
            if (!found.TryAdd(form.Key, (form, e))) fails.Add($"{form.Key}: two shaders of one name");
        }
        return found;
    }

    void Report(Dictionary<string, (ShaderFormList.Form Form, Seen Seen)> found, Stopwatch clock, string stats)
    {
        GD.Print($"shader form scan: {files} files ({unread} reads refused), {meshes} meshes, {found.Count} forms, {found.Values.Select(static v => ShaderFormList.Code(v.Form)).Distinct().Count()} texts, "
            + $"{found.Values.Sum(static v => v.Form.Formats.Length)} with vertex formats, {clock.Elapsed.TotalSeconds:F1} s");
        foreach (var g in found.Values.GroupBy(static v => v.Form.Family)) GD.Print($"  {g.Key}: {g.Count()} forms, {g.Sum(static v => v.Form.Formats.Length)} with formats");
        foreach (var g in found.Values.SelectMany(static v => v.Seen.From.Keys.Select(k => (k, v))).GroupBy(static x => x.k).OrderBy(static g => g.Key))
            GD.Print($"  {g.Key}: {g.Count()} forms, {g.Count(static x => x.v.Seen.From.Count == 1)} from there alone");
        if (stats != null) System.IO.File.WriteAllLines(stats, found.Values.OrderByDescending(static v => v.Form.Uses).Select(static v => $"{v.Form.Line}\t{v.Seen.First}\t{string.Join("; ", v.Seen.From.Select(static f => $"{f.Key} {f.Value}"))}"));
    }

    void Hold(Dictionary<string, (ShaderFormList.Form Form, Seen Seen)> found)
    {
        var list = ShaderFormList.Load().ToDictionary(static f => f.Key, StringComparer.Ordinal);
        if (list.Count == 0) fails.Add("the build has no list of forms");
        foreach (var (key, (form, e)) in found)
            if (!list.TryGetValue(key, out var known)) fails.Add($"{e.First}: form {key} is not in the list, it would compile in play");
            else if (form.Formats.Except(known.Formats).Any()) fails.Add($"{e.First}: form {key} is in the list without a vertex format of its meshes");
        foreach (var f in list.Values)
            if (ShaderFormList.Code(f) == null) fails.Add($"the list names {f.Key}, which no builder makes");
    }

    void Write(Dictionary<string, (ShaderFormList.Form Form, Seen Seen)> found, string file)
    {
        var all = System.IO.File.Exists(file) ? ShaderFormList.Parse(System.IO.File.ReadAllText(file)).ToDictionary(static f => f.Key, StringComparer.Ordinal) : new();
        foreach (var (key, (form, _)) in found)
            all[key] = all.TryGetValue(key, out var kept) ? form with { Formats = kept.Formats.Union(form.Formats).Order().ToArray(), Uses = Math.Max(kept.Uses, form.Uses) } : form;
        var lines = new List<string>
        {
            "# Every shader form the models and effects of the game's data can draw in: family, render modes (an effect's: its name),",
            "# defines, vertex formats, meshes that take it. Written by tests/ShaderFormScan (-- --write FILE, once per data set).",
        };
        lines.AddRange(all.Values.OrderByDescending(static f => f.Uses).ThenBy(static f => f.Key, StringComparer.Ordinal).Select(static f => f.Line));
        System.IO.File.WriteAllText(file, string.Join('\n', lines) + "\n");
        GD.Print($"shader form scan: {all.Count} forms written");
    }
}

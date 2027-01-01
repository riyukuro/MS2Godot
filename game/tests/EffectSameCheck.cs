using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// The copies of a played effect draw an ordinary mesh through one material, and each looks as one with materials of its own
/// (res://tests/effect_same.tscn; MS2_DATA, MS2_NIFXML). Every n-th effect file (MS2_SAME_EVERY, default 24; 1: all), and from the
/// files between them the first two with each kind of mesh (<see cref="Kinds"/>: a rare one, as a lit surface whose specular
/// moves, is in no n-th file), or a part of these (MS2_SAME_PART i/n, from 0), is built three
/// times with one seed: a copy that is some steps ahead, one with its own materials, and one beside it. The last makes no material
/// for a mesh the first drew already, unless it is a kind that needs its own. Then the two play side by side, faded, turned inside
/// out, moved to another opacity group and started again, while the one ahead goes its way and leaves: each mesh is drawn
/// with the same values in both, after each of these and at every third step. In every fifth file one copy is given another picture,
/// which no other copy may show. Once all are gone no shared material is left. On a renderer some of the effects (MS2_SAME_SHOTS,
/// default 40) are compared as pictures too: two copies in one world, the second further on, turned, larger and half faded, with
/// materials of their own and with shared ones. MS2_SAME_OUT: a folder for these pictures. Quits with 0.
/// </summary>
public partial class EffectSameCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    const int Size = 192;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Type state = typeof(EffectInstance).GetNestedType("MeshState", BindingFlags.NonPublic);
    static readonly FieldInfo meshes = typeof(EffectInstance).GetField("meshes", Any), def = state.GetField("Def", Any), node = state.GetField("Node", Any),
        twin = state.GetField("Twin", Any), mat = state.GetField("Mat", Any), glow = state.GetField("Glow", Any), caster = state.GetField("Caster", Any),
        shares = typeof(EffectInstance).GetField("sames", Any);

    readonly List<string> fails = new();
    int compared, moved;

    static object[] Meshes(EffectInstance fx) => ((System.Collections.IEnumerable)meshes.GetValue(fx)).Cast<object>().ToArray();
    static int Shared() => (shares?.GetValue(null) as System.Collections.ICollection)?.Count ?? 0;
    static string Text(Variant v) => v.VariantType == Variant.Type.Object ? v.AsGodotObject()?.GetInstanceId().ToString() : v.ToString();

    static void Own(bool own, Action act)
    {
        EffectInstance.OwnMaterials = own;
        try { act(); } finally { EffectInstance.OwnMaterials = false; }
    }

    static readonly Dictionary<Shader, HashSet<string>> onInstances = new();
    static readonly System.Text.RegularExpressions.Regex declared = new(@"^\s*instance uniform \w+ (\w+)", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>Whether the shader reads the value from the instance: one set there under another name is lost.</summary>
    static bool OnInstance(Shader s, StringName n)
    {
        if (!onInstances.TryGetValue(s, out var names)) onInstances[s] = names = declared.Matches(s.Code).Select(static m => m.Groups[1].Value).ToHashSet();
        return names.Contains(n);
    }

    /// <summary>What decides how a mesh's material moves and is made, one name for each: what its controllers move, and on what
    /// kind of shader.</summary>
    static IEnumerable<string> Kinds(EffectMesh em)
    {
        string of = em.Ho is { } h ? $"ho{(h.Dissolve ? " dissolve" : "")}{(h.Glow ? " glow" : "")}" : em.Mesh.Shimmer ? "shimmer" : em.Surface ? em.CharacterMaterial ? "character" : em.PixelLit ? "pixel" : "vertex" : "plain";
        yield return of;
        if (em.Alpha != null) yield return of + " alpha";
        foreach (var c in em.Colors) yield return $"{of} colour {c.Target}";
        foreach (var u in em.Uv) if (em.DrawsMap(u.Slot)) yield return $"{of} map {u.Slot}"; else if (em.Surface) yield return $"{of} other map";
        foreach (var f in em.Flips) yield return $"{of} flipbook {(em.DrawsMap(f.Slot) ? "drawn" : "not drawn")}";
        if (em.Morph != null) yield return $"{of} morph";
        if (em.SkinNodes != null) yield return $"{of} skin";
        if (em.GlowMask) yield return $"{of} glow mask, {em.Mesh.Blend}";
    }

    /// <summary>The part of an effect mesh a new kind of it would add to: with one more here, say in EffectInstance.DrawsSame
    /// whether the copies can share a mesh that has it (its value has a place on the instance, EachValues), and add it to
    /// <see cref="Kinds"/>.</summary>
    static readonly string[] known = { "AlphaBoost", "Alpha", "AlphaCtl", "BoundNodes", "BoundSpheres", "Colors", "Flips", "Lent", "Master", "Mesh", "Morph", "Node", "SkinBinds", "SkinFrame", "SkinNodes", "SkinPosed", "SkinRoot", "Uv" };

    /// <summary>What a mesh is drawn with: the value on its instance, else the material's, else the shader's default.</summary>
    static string Drawn(GeometryInstance3D g, ShaderMaterial m, StringName n, Shader defaults, out bool onInstance)
    {
        using var at = g == null ? default : RenderingServer.InstanceGeometryGetShaderParameter(g.GetInstance(), n);
        onInstance = at.VariantType != Variant.Type.Nil && OnInstance(m.Shader, n);
        if (onInstance) return Text(at);
        using var v = m.GetShaderParameter(n);
        return Text(v.VariantType != Variant.Type.Nil ? v : ShaderDefault.Of(defaults).GetValueOrDefault(n));
    }

    bool Alike(string at, EffectInstance own, EffectInstance same)
    {
        object[] a = Meshes(own), b = Meshes(same);
        if (a.Length != b.Length) { fails.Add($"{at}: {a.Length} meshes and {b.Length}"); return false; }
        for (int i = 0; i < a.Length; i++)
            foreach (var (of, f, on) in new[] { ("material", mat, node), ("glow material", glow, twin), ("shadow material", caster, null) })
            {
                ShaderMaterial x = (ShaderMaterial)f.GetValue(a[i]), y = (ShaderMaterial)f.GetValue(b[i]);
                if (x == null != (y == null)) { fails.Add($"{at}: only one mesh {i} has a {of}"); return false; }
                if (x == null) continue;
                GeometryInstance3D p = (GeometryInstance3D)on?.GetValue(a[i]), q = (GeometryInstance3D)on?.GetValue(b[i]);
                if (q != null && q.MaterialOverride != y) { fails.Add($"{at}: mesh {i} is drawn with another {of} than its state has"); return false; }
                compared++;
                if (x.Shader.Code.Replace("instance uniform", "uniform") != y.Shader.Code.Replace("instance uniform", "uniform")) { fails.Add($"{at}: mesh {i}'s {of} has another shader"); return false; }
                foreach (var n in MaterialCopy.UniformNames(x.Shader))
                {
                    string v = Drawn(p, x, n, x.Shader, out _), w = Drawn(q, y, n, x.Shader, out bool inst);
                    if (inst) moved++;
                    if (v != w) { fails.Add($"{at}: mesh {i}'s {of} is drawn with {n}={w}, want {v}"); return false; }
                }
            }
        return true;
    }

    public override async void _Ready()
    {
        int files = 0, first = 0, again = 0, gave = 0, steps = 0, shots = 0, blank = 0, told = 0, worst = 0;
        try
        {
            GlowPass.Wanted = true;   // as in a field with the glow pass: meshes with a glow mask have their twin
            var packs = PackSet.Shared(Settings.DataDir);
            var spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var builder = new ModelBuilder(spec, packs);
            int Env(string n, int d) => int.TryParse(System.Environment.GetEnvironmentVariable(n), out int e) ? e : d;
            using var dot = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            var picture = ImageTexture.CreateFromImage(dot);
            int every = Env("MS2_SAME_EVERY", 24), want = DisplayServer.GetName() == "headless" ? 0 : Env("MS2_SAME_SHOTS", 40), before = Shared();
            var list = packs.List(Archive).Where(n => n.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
            foreach (string f in typeof(EffectMesh).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(static f => f.Name).Except(known))
                fails.Add($"an effect mesh has {f}, which this check does not know: see known");
            var part = (System.Environment.GetEnvironmentVariable("MS2_SAME_PART") ?? "0/1").Split('/').Select(int.Parse).ToArray();
            // what each file has, read on workers: a scene is plain data
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var has = new string[list.Count][];
            Parallel.For(0, list.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, k =>
            {
                try
                {
                    var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k])));
                    if (sc.Meshes.Exists(static m => !m.Master)) has[k] = sc.Meshes.Where(static m => !m.Master && m.Mesh != null).SelectMany(Kinds).Distinct().ToArray();
                }
                catch (Exception) { }
            });
            var seenKinds = new Dictionary<string, int>();
            var take = new SortedSet<int>();
            void Count(int k) { take.Add(k); foreach (string s in has[k]) seenKinds[s] = seenKinds.GetValueOrDefault(s) + 1; }
            for (int k = 0; k < list.Count; k += every) if (has[k] != null) Count(k);
            int strided = take.Count;
            for (int k = 0; k < list.Count; k++) if (has[k] != null && !take.Contains(k) && has[k].Any(s => seenKinds.GetValueOrDefault(s) < 2)) Count(k);
            GD.Print($"effect same: {strided} files by their number and {take.Count - strided} more for the {seenKinds.Count} kinds of mesh, read in {clock.Elapsed.TotalSeconds:0.0} s");
            foreach (int k in take.Where((_, i) => i % part[1] == part[0]))
            {
                var scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k])));
                files++;
                bool casts = files % 2 == 0;
                EffectInstance Make(Node at)
                {
                    var fx = new EffectInstance(scene, builder, 6, 1);
                    at.AddChild(fx);
                    fx.SetProcess(false);
                    fx.FileSpace = Transform3D.Identity;
                    if (casts) fx.CastShadows();
                    return fx;
                }
                EffectInstance ahead = Make(this), own = null, same;
                for (int s = 0; s < 7 && !ahead.Finished; s++) ahead._Process(1.0 / 15);
                Own(true, () => own = Make(this));
                same = Make(this);
                object[] a = Meshes(ahead), b = Meshes(same);
                for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                {
                    var em = (EffectMesh)def.GetValue(b[i]);
                    if (em.Master || em.Flips.Count > 0 || em.Morph != null || em.Surface) continue;
                    foreach (var f in new[] { mat, glow })
                    {
                        if (f.GetValue(b[i]) is not { } m) continue;
                        first++;
                        if (ReferenceEquals(m, f.GetValue(a[i]))) continue;
                        if (again++ == 0) fails.Add($"{list[k]}: a second copy of the effect sets up a material of its own for mesh {i}");
                    }
                }
                if (files % 8 == 1)
                {
                    Fails(list[k], scene, builder);
                    FailsUnread(list[k], EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k]))), builder);
                    FailsCast(list[k], scene, builder);
                    FailsCounted(list[k], scene, builder);
                    FailsWithTwin(list[k], scene, builder);
                }
                FailsReshare(list[k], own, same, files % 8 == 1 ? 0 : 1);   // few have a glow: all of those
                void Both(Action<EffectInstance> act) { Own(true, () => act(own)); act(same); }
                // in every fifth effect a mesh is given a picture of its own in play, as a portal's is: only that copy shows it
                var pictured = files % 5 != 0 ? null : b.Select(o => (EffectMesh)def.GetValue(o)).FirstOrDefault(m => m.Mesh.Name != null && m.Mesh.Maps.ContainsKey("base") && EffectInstance.DrawsSame(m))?.Mesh.Name;
                bool ok = Alike(list[k] + " new", own, same), gone = false;
                for (int s = 0; s < 36 && ok; s++)
                {
                    if (s == 4 && pictured != null)
                    {
                        string[] Pictures() => a.Select(o => Text(((ShaderMaterial)mat.GetValue(o)).GetShaderParameter("tex"))).ToArray();
                        var was = Pictures();
                        bool given = true;
                        Both(fx => given &= fx.SetMeshBaseTexture(pictured, picture));
                        if (given) { gave++; if (!was.SequenceEqual(Pictures())) { fails.Add($"{list[k]}: a picture given to one copy shows on another"); ok = false; } }
                    }
                    if (s is 6 or 9) Both(fx => fx.ExternalAlpha = s == 6 ? 0.5f : 1);
                    if (s is 12 or 18) Both(fx => fx.FileSpace = s == 12 ? new Transform3D(Basis.FromScale(new Vector3(-1, 1, 1)), Vector3.Zero) : Transform3D.Identity);
                    if (s is 15 or 21) Both(fx => fx.SetOpacityGroup(s == 15 ? EffectOpacityGroup.Party : EffectOpacityGroup.Full));
                    if (s == 24) Both(fx => fx.StartFadeOut(1));
                    if (s == 28) Both(fx => fx.Restart(0));
                    Both(fx => fx._Process(1.0 / 15));
                    if (s == 20) { RemoveChild(ahead); ahead.Free(); gone = true; }
                    else if (!gone && !ahead.Finished) ahead._Process(1.0 / 20);
                    if (own.Finished || same.Finished) { if (own.Finished != same.Finished) fails.Add($"{list[k]} step {s}: only one has ended"); break; }
                    steps++;
                    if (s % 3 == 0 || s is 28) ok = Alike($"{list[k]} step {s}", own, same);
                }
                foreach (var fx in gone ? [own, same] : new[] { ahead, own, same }) { RemoveChild(fx); fx.Free(); }
                if (Shared() != before) { fails.Add($"{list[k]}: {Shared() - before} shared materials are left when every copy is gone"); before = Shared(); }
                if (shots >= want || files % Math.Max(1, take.Count / part[1] / want) != 0) continue;
                shots++;
                var (diff, lit, seen) = await Compare(System.IO.Path.GetFileNameWithoutExtension(list[k]), scene, builder);
                worst = Math.Max(worst, diff);
                if (!lit) blank++;
                if (seen) told++;
                if (diff > 2) fails.Add($"{list[k]}: a pixel is {diff} of 255 off the picture with materials of its own");
            }
            if (gave < files / 20) fails.Add($"only {gave} of {files} effects were given a picture");
            if (failed < 4 / part[1]) fails.Add("too few builds that fail for the check");
            if (regrouped < 4 / part[1]) fails.Add("too few moves that fail for the check");
            if (uncast == 0 || reglowed == 0) fails.Add("no shadow or no glow that fails");
            if (again > 0) fails.Add($"{again} of {first} materials set up again for a second copy");
            if (compared < 1000 / part[1] || moved < 1000 / part[1] || first < 100 / part[1]) fails.Add("too little for the check");
            if (want > 0 && (blank * 2 > shots || told * 3 < shots)) fails.Add($"of {shots} effects compared {blank} show nothing and only {told} show other values");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"effect same: {files} files; {first} materials of second copies, {again} of them set up again; {steps} steps, {compared} materials compared, {moved} values on instances; {gave} given a picture; {failed} builds and moves that fail ({regrouped} to another group, {reglowed} of them at a glow, {uncast} shadows); "
            + $"{shots} pictures compared, {blank} blank, {told} show other values, largest difference {worst}");
        // by kind, one of each: a common failure hides no other
        foreach (var kind in fails.GroupBy(static f => System.Text.RegularExpressions.Regex.Replace(f, @"^.*?\.nif|\d+", "")).Take(40)) GD.PrintErr($"effect same: FAIL {kind.Count()} x {kind.First()}");
        GD.Print(fails.Count == 0 ? "effect same: PASS" : $"effect same: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>A build that fails, at a mesh that has just joined its shared material and after the last mesh, leaves the shared
    /// materials to the copies in play and no node behind.</summary>
    void Fails(string name, EffectScene scene, ModelBuilder builder)
    {
        if (shares == null) return;
        var last = scene.Meshes.FindLast(static m => !m.Master && m.Flips.Count == 0 && m.Morph == null && !m.Surface);
        if (last == null) return;
        int node = last.Node;
        for (int part = 0; part < 2; part++)
        {
            var users = Users(); int orphans = Orphans(); bool threw = false;
            if (part == 0) last.Node = int.MaxValue; else scene.Lines.Add((null, 0));
            try { new EffectInstance(scene, builder, 6, 1).Free(); }
            catch (Exception) { threw = true; }
            finally { if (part == 0) last.Node = node; else scene.Lines.RemoveAt(scene.Lines.Count - 1); }
            string at = name + (part == 0 ? ", a mesh that fails" : ", the lines fail");
            if (!threw) { fails.Add(at + ": the build did not fail"); continue; }
            failed++;
            var now = Users();
            if (now.Count != users.Count || now.Any(u => users.GetValueOrDefault(u.Key) != u.Value))
                fails.Add($"{at}: {now.Values.Sum() - users.Values.Sum()} uses of shared materials are left");
            if (Orphans() != orphans) fails.Add($"{at}: {Orphans() - orphans} nodes are left");
        }
    }
    int failed, regrouped, reglowed, uncast;

    static Dictionary<object, int> Users() => ((System.Collections.IDictionary)shares.GetValue(null)).Values.Cast<object>().ToDictionary(static d => d, static d => (int)d.GetType().GetField("Users").GetValue(d));
    static int Orphans() => (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

    /// <summary><paramref name="act"/> throws and leaves no node and no use of a shared material behind.</summary>
    void Throws(string at, Action act)
    {
        var users = Users(); int orphans = Orphans(); bool threw = false;
        try { act(); } catch (Exception) { threw = true; }
        if (!threw) { fails.Add(at + ": nothing failed"); return; }
        failed++;
        var now = Users();
        if (now.Count != users.Count || now.Any(u => users.GetValueOrDefault(u.Key) != u.Value)) fails.Add($"{at}: {now.Values.Sum() - users.Values.Sum()} uses of shared materials are left");
        if (Orphans() != orphans) fails.Add($"{at}: {Orphans() - orphans} nodes are left");
    }

    /// <summary>A scene whose nodes cannot be read fails before the effect has a mesh.</summary>
    void FailsUnread(string name, EffectScene scene, ModelBuilder builder)
    {
        scene.Nodes.Add(null);
        Throws(name + ", a node that cannot be read", () => new EffectInstance(scene, builder, 6, 1).Free());
    }

    /// <summary>A play whose shadow twins cannot be made, after its effect was built.</summary>
    void FailsCast(string name, EffectScene scene, ModelBuilder builder)
    {
        var first = new EffectInstance(scene, builder, 6, 1);
        first.CastShadows();   // the casters' materials are there
        bool plain = false;
        var casters = (Dictionary<Shader, ShaderMaterial>)typeof(EffectInstance).GetField("plainCasters", Any).GetValue(null);
        foreach (var o in Meshes(first)) plain |= state.GetField("Shadow", Any).GetValue(o) is GeometryInstance3D { MaterialOverride: ShaderMaterial m } && casters.ContainsValue(m);
        first.Free();
        if (!plain) return;
        uncast++;
        var were = casters.ToArray();
        var gone = new ShaderMaterial(); gone.Dispose();
        foreach (var (shader, _) in were) casters[shader] = gone;
        try { Throws(name + ", the shadows fail", () => EffectInstance.For(new EffectPart { UseShadow = true }, 0, scene, builder, 6, 1, false, EffectOpacityGroup.Full).Free()); }
        finally { foreach (var (shader, m) in were) casters[shader] = m; }
    }

    /// <summary>A build that stops between a mesh's glow twin and the mesh's own place among the effect's children.</summary>
    void FailsWithTwin(string name, EffectScene scene, ModelBuilder builder)
    {
        var users = Users(); int orphans = Orphans();
        var fx = new EffectInstance(scene, builder, 6, 1);
        var made = (System.Collections.IList)typeof(EffectInstance).GetField("owned", Any).GetValue(fx);
        var mesh = new MeshInstance3D(); var over = new MeshInstance3D();
        mesh.AddChild(over);
        made.Add(mesh); made.Add(over);
        try { typeof(EffectInstance).GetMethod("Abandoned", Any).Invoke(fx, null); }
        catch (TargetInvocationException e) { fails.Add($"{name}, a mesh with its glow is left: {e.InnerException.GetType().Name}"); if (IsInstanceValid(fx)) fx.Free(); }
        failed++;
        var now = Users();
        if (Orphans() != orphans || now.Values.Sum() != users.Values.Sum()) fails.Add($"{name}, a mesh with its glow is left: {Orphans() - orphans} nodes, {now.Values.Sum() - users.Values.Sum()} uses");
    }

    /// <summary>A counted play that takes over a copy in play and cannot move it to its group: the copy goes.</summary>
    void FailsCounted(string name, EffectScene scene, ModelBuilder builder)
    {
        var part = new EffectPart { MyReferCount = 1, OtherReferCount = 1, ReferKey = "check:" + name };
        EffectInstance Play(EffectOpacityGroup group) => EffectInstance.For(part, 0, scene, builder, 6, 1, false, group);
        var old = Play(EffectOpacityGroup.Full);
        var sharedOf = state.GetField("Same", Any);
        object had = Meshes(old).Select(o => sharedOf.GetValue(o)).LastOrDefault(static d => d != null);
        if (had == null) { old.Free(); return; }
        AddChild(old);
        object share = had.GetType().GetField("Share").GetValue(had);
        var start = share.GetType().GetField("Start"); object was = start.GetValue(share);
        bool threw = false;
        start.SetValue(share, null);
        try { Play(EffectOpacityGroup.Party); } catch (Exception) { threw = true; } finally { start.SetValue(share, was); }
        if (!threw) fails.Add(name + ", a counted play: nothing failed");
        else
        {
            failed++;
            if (IsInstanceValid(old) && !old.IsQueuedForDeletion()) fails.Add(name + ", a counted play fails: the copy it took over is left");
        }
        if (IsInstanceValid(old)) old.Free();
    }

    /// <summary>A move to another opacity group that fails at the last shared mesh (with a glow), before its colour material is there and before its
    /// glow mask's is: that mesh goes on with the materials it had, each use is counted once, and the same move asked again is made whole.</summary>
    void FailsReshare(string name, EffectInstance own, EffectInstance same, int part)
    {
        var sharedOf = state.GetField("Same", Any);
        var all = Meshes(same);
        for (; part < 2; part++)
        {
            int last = Array.FindLastIndex(all, o => sharedOf.GetValue(o) != null && (part == 0 || glow.GetValue(o) != null));
            if (last < 0) return;
            object ms = all[last], had = sharedOf.GetValue(ms), share = had.GetType().GetField("Share").GetValue(had);
            var start = share.GetType().GetField("Start");
            string at = name + (part == 0 ? ", another group fails" : ", another group's glow fails");
            object m = mat.GetValue(ms), g = glow.GetValue(ms), was = start.GetValue(share);
            var users = Users();
            var gone = new ShaderMaterial(); gone.Dispose();
            if (part == 0) start.SetValue(share, null); else glow.SetValue(ms, gone);
            bool threw = false;
            try { same.SetOpacityGroup(EffectOpacityGroup.Party); }
            catch (Exception) { threw = true; }
            finally { if (part == 0) start.SetValue(share, was); else glow.SetValue(ms, g); }
            if (!threw) { fails.Add(at + ": nothing failed"); continue; }
            failed++; regrouped++; reglowed += part;
            var now = Users();
            if (sharedOf.GetValue(ms) != had || mat.GetValue(ms) != m || glow.GetValue(ms) != g || ((GeometryInstance3D)node.GetValue(ms)).MaterialOverride != m
                || twin.GetValue(ms) is GeometryInstance3D t && t.MaterialOverride != g) fails.Add(at + ": the mesh does not keep its materials");
            if (now.GetValueOrDefault(had) != users[had] || now.Values.Sum() != users.Values.Sum() || now.Values.Any(static n => n < 1)) fails.Add($"{at}: {now.Values.Sum() - users.Values.Sum()} uses too many");
            // asked again, or back to the group it came from
            foreach (var group in part == 0 ? new[] { EffectOpacityGroup.Party, EffectOpacityGroup.Full } : [EffectOpacityGroup.Full])
            {
                Own(true, () => own.SetOpacityGroup(group)); same.SetOpacityGroup(group);
                Alike($"{at}, then {group}", own, same);
            }
            now = Users();
            if (now.Count != users.Count || now.Any(u => users.GetValueOrDefault(u.Key) != u.Value)) fails.Add(at + ": the counts are not as before once it is back");
        }
    }

    /// <summary>Two copies of the effect side by side in one world, one of them ahead in time, half faded from the second picture
    /// on, larger and turned: three pictures of them with materials of their own, with shared ones, and with shared ones and both at one time and as new.
    /// The largest difference of a pixel's channel between the first two, whether anything is drawn, and whether the third is
    /// another picture (else the copies do not differ and the first two say nothing). MS2_SAME_OUT: a folder for the pictures.</summary>
    async Task<(int Diff, bool Lit, bool Seen)> Compare(string name, EffectScene scene, ModelBuilder builder)
    {
        var views = new SubViewport[3]; var fx = new EffectInstance[3]; var ahead = new EffectInstance[3]; var cams = new Camera3D[3];
        for (int i = 0; i < 3; i++)
        {
            views[i] = new SubViewport { Size = new Vector2I(Size * 2, Size), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            views[i].AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.2f, 0.2f, 0.2f) } });
            AddChild(views[i]);
            views[i].AddChild(cams[i] = new Camera3D { Current = true, Fov = 40, Near = 0.05f, Far = 4000 });
            Own(i == 0, () => views[i].AddChild(fx[i] = new EffectInstance(scene, builder, 6, 1)));
            fx[i].SetProcess(false);
            Own(i == 0, () => fx[i].FileSpace = Transform3D.Identity);
            Own(i == 0, () => views[i].AddChild(ahead[i] = new EffectInstance(scene, builder, 6, 1)));
            ahead[i].SetProcess(false);
            Own(i == 0, () => { ahead[i].FileSpace = Transform3D.Identity; if (i < 2) ahead[i]._Process(0.2); });
        }
        int diff = 0; bool lit = false, seen = false;
        for (int s = 1; s <= 12; s++)
        {
            for (int i = 0; i < 3; i++) if (!fx[i].Finished) Own(i == 0, () => { fx[i]._Process(1.0 / 15); if (!ahead[i].Finished) ahead[i]._Process(1.0 / 15); });
            if (fx[0].Finished || fx[1].Finished) break;
            if (s % 4 != 1) continue;
            if (s > 1) for (int i = 0; i < 2; i++) Own(i == 0, () => ahead[i].ExternalAlpha = 0.5f);
            Aim(fx[0], ahead, cams);
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var img = views.Select(static v => { using var t = v.GetTexture(); var g = t.GetImage(); g.Convert(Image.Format.Rgb8); return g.GetData(); }).ToArray();
            if (System.Environment.GetEnvironmentVariable("MS2_SAME_OUT") is { Length: > 0 } dir)
                for (int i = 0; i < 3; i++) using (var g = Image.CreateFromData(Size * 2, Size, false, Image.Format.Rgb8, img[i])) g.SavePng($"{dir}/{name}-{s}-{(i == 0 ? "own" : i == 1 ? "shared" : "alike")}.png");
            for (int p = 0; p < img[0].Length; p++)
            {
                diff = Math.Max(diff, Math.Abs(img[0][p] - img[1][p]));
                lit |= Math.Abs(img[0][p] - img[0][p % 3]) > 8;
                seen |= Math.Abs(img[0][p] - img[2][p]) > 2;
            }
        }
        foreach (var v in views) { RemoveChild(v); v.Free(); }   // now, as the next file's count of shared materials starts from none
        return (diff, lit, seen);
    }

    /// <summary>The second copies beside the first, and the cameras on both.</summary>
    static void Aim(EffectInstance fx, EffectInstance[] beside, Camera3D[] cams)
    {
        Aabb box = default; bool any = false;
        void Walk(Node n)
        {
            if (n is MeshInstance3D { Mesh: not null } g && g.IsVisibleInTree())
            {
                var b = g.GlobalTransform * g.GetAabb();
                if (b.Size.IsFinite() && b.Position.IsFinite()) { box = any ? box.Merge(b) : b; any = true; }
            }
            for (int i = 0; i < n.GetChildCount(); i++) Walk(n.GetChild(i));
        }
        Walk(fx);
        float r = Math.Max(box.Size.Length() * 0.5f, 0.05f);
        var mid = box.GetCenter();
        var from = new Vector3(0.5f, 0.8f, 1).Normalized();
        var right = Vector3.Up.Cross(from).Normalized();
        for (int i = 0; i < beside.Length; i++) beside[i].Transform = new Transform3D(i < 2 ? new Basis(Vector3.Up, 0.7f).Scaled(Vector3.One * 1.2f) : Basis.Identity, right * r * 2);
        foreach (var c in cams) c.LookAtFromPosition(mid + right * r + from * r * 2.8f, mid + right * r, Vector3.Up);
    }
}

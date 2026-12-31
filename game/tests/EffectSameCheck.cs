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
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// The copies of a played effect draw an ordinary mesh through one material, and each looks as one with materials of its own
/// (res://tests/effect_same.tscn; MS2_DATA, MS2_NIFXML). Every n-th effect file (MS2_SAME_EVERY, default 24; 1: all) is built three
/// times with one seed: a copy that is some steps ahead, one with its own materials, and one beside it. The last makes no material
/// for a mesh the first drew already, unless it is a kind that needs its own. Then the two play side by side, faded, turned inside
/// out, moved to another opacity group and started again, while the one ahead goes its way and leaves: each mesh is drawn
/// with the same values in both, after each of these and at every third step. Once all are gone no shared material is left. On a renderer some of the effects
/// (MS2_SAME_SHOTS, default 40) are compared as pictures too. Quits with 0.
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

    /// <summary>What a mesh is drawn with: the value on its instance, else the material's, else the shader's default.</summary>
    static string Drawn(GeometryInstance3D g, ShaderMaterial m, StringName n, Shader defaults, out bool onInstance)
    {
        using var at = g == null ? default : RenderingServer.InstanceGeometryGetShaderParameter(g.GetInstance(), n);
        onInstance = at.VariantType != Variant.Type.Nil;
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
        int files = 0, first = 0, again = 0, steps = 0, shots = 0, blank = 0, told = 0, worst = 0;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var builder = new ModelBuilder(spec, packs);
            int Env(string n, int d) => int.TryParse(System.Environment.GetEnvironmentVariable(n), out int e) ? e : d;
            int every = Env("MS2_SAME_EVERY", 24), want = DisplayServer.GetName() == "headless" ? 0 : Env("MS2_SAME_SHOTS", 40), before = Shared();
            var list = packs.List(Archive).Where(n => n.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
            for (int k = 0; k < list.Count; k += every)
            {
                EffectScene scene;
                try { scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k]))); }
                catch (Exception) { continue; }
                if (!scene.Meshes.Exists(static m => !m.Master)) continue;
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
                if (files % 8 == 1) Fails(list[k], scene, builder);
                void Both(Action<EffectInstance> act) { Own(true, () => act(own)); act(same); }
                bool ok = Alike(list[k] + " new", own, same), gone = false;
                for (int s = 0; s < 36 && ok; s++)
                {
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
                if (shots >= want || files % Math.Max(1, list.Count / every / want) != 0) continue;
                shots++;
                var (diff, lit, seen) = await Compare(scene, builder);
                worst = Math.Max(worst, diff);
                if (!lit) blank++;
                if (seen) told++;
                if (diff > 2) fails.Add($"{list[k]}: a pixel is {diff} of 255 off the picture with materials of its own");
            }
            if (failed < 4) fails.Add("too few builds that fail for the check");
            if (again > 0) fails.Add($"{again} of {first} materials set up again for a second copy");
            if (compared < 1000 || moved < 1000 || first < 100) fails.Add("too little for the check");
            if (want > 0 && (blank * 2 > shots || told * 3 < shots)) fails.Add($"of {shots} effects compared {blank} show nothing and only {told} show other values");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"effect same: {files} files; {first} materials of second copies, {again} of them set up again; {steps} steps, {compared} materials compared, {moved} values on instances; "
            + $"{failed} builds that fail; {shots} pictures compared, {blank} blank, {told} show other values, largest difference {worst}");
        foreach (var f in fails.Take(20)) GD.PrintErr("effect same: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect same: PASS" : $"effect same: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>A build that fails, at a mesh that has just joined its shared material and after the last mesh, leaves the shared
    /// materials to the copies in play and no node behind.</summary>
    void Fails(string name, EffectScene scene, ModelBuilder builder)
    {
        static Dictionary<object, int> Users() => ((System.Collections.IDictionary)shares.GetValue(null)).Values.Cast<object>().ToDictionary(static d => d, static d => (int)d.GetType().GetField("Users").GetValue(d));
        static int Orphans() => (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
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
    int failed;

    /// <summary>The effect at three times beside its copy with materials of its own, while a third copy draws other values through
    /// the shared ones: the largest difference of a pixel's channel, whether anything is drawn, and whether a copy at another time
    /// looks different.</summary>
    async Task<(int Diff, bool Lit, bool Seen)> Compare(EffectScene scene, ModelBuilder builder)
    {
        var views = new SubViewport[3]; var fx = new EffectInstance[3]; var cams = new Camera3D[3];
        for (int i = 0; i < 3; i++)
        {
            views[i] = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            views[i].AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.2f, 0.2f, 0.2f) } });
            AddChild(views[i]);
            views[i].AddChild(cams[i] = new Camera3D { Current = true, Fov = 40, Near = 0.05f, Far = 4000 });
            Own(i == 0, () => views[i].AddChild(fx[i] = new EffectInstance(scene, builder, 6, 1)));
            fx[i].SetProcess(false);
            Own(i == 0, () => fx[i].FileSpace = Transform3D.Identity);
        }
        fx[2]._Process(0.2);
        int diff = 0; bool lit = false, seen = false;
        for (int s = 1; s <= 12; s++)
        {
            for (int i = 0; i < 3; i++) if (!fx[i].Finished) Own(i == 0, () => fx[i]._Process(1.0 / 15));
            if (fx[0].Finished || fx[1].Finished) break;
            if (s % 4 != 1) continue;
            Aim(fx[0], cams);
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var img = views.Select(static v => { using var t = v.GetTexture(); var g = t.GetImage(); g.Convert(Image.Format.Rgb8); return g.GetData(); }).ToArray();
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

    static void Aim(EffectInstance fx, Camera3D[] cams)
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
        foreach (var c in cams) c.LookAtFromPosition(mid + new Vector3(0.5f, 0.8f, 1).Normalized() * r * 2.6f, mid, Vector3.Up);
    }
}

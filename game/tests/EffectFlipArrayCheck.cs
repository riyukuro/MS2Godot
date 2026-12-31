using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// A flipbook's next frame is a number to the material and no texture, and draws the same (res://tests/effect_flip_array.tscn;
/// MS2_DATA, MS2_NIFXML). Every n-th effect file with a flipbook (MS2_FLIP_EVERY, default 4; 1: all) plays forty steps: no mesh in
/// the standard technique whose frames have one size, format and kind of mip levels may be given another texture. On a renderer the first effects
/// (MS2_FLIP_SHOTS, default 40) also play beside a copy that is given each frame's own texture, and the pictures are compared; the
/// copy with a wrong frame must show a difference, or the comparison sees nothing. Before that: an array something draws stays
/// in the cache past its lifetime and over field loads, and goes when nothing draws it; a base map set from outside shows until the
/// flipbook's next frame; of two files readied at once with the same flipbook one array is left. Quits with 0.
/// </summary>
public partial class EffectFlipArrayCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    const int Size = 192, Steps = 40;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type Nested(string n) => typeof(EffectInstance).GetNestedType(n, BindingFlags.NonPublic);
    static readonly FieldInfo meshes = typeof(EffectInstance).GetField("meshes", Any), flips = Nested("MeshState").GetField("Flips", Any),
        def = Nested("MeshState").GetField("Def", Any), mat = Nested("MeshState").GetField("Mat", Any), glow = Nested("MeshState").GetField("Glow", Any),
        ownT = Nested("FlipState").GetField("T", Any), param = Nested("FlipState").GetField("Param", Any), twin = Nested("FlipState").GetField("Twin", Any),
        layers = Nested("FlipState").GetField("Layers", Any), layer = Nested("FlipState").GetField("Layer", Any), at = Nested("FlipState").GetField("AtParam", Any),
        frames = Nested("FlipState").GetField("Frames", Any), from = Nested("FlipState").GetField("From", Any), flipDef = Nested("FlipState").GetField("Def", Any);
    static readonly MethodInfo eachOwn = typeof(EffectInstance).GetMethod("EachOwn", Any);
    static readonly StringName[] maps = ["tex", "glow_tex", "detail_tex"];

    readonly List<string> fails = new();

    /// <summary>A builder that finds an effect's textures where the field's does; the model textures alone hold few of them.</summary>
    static ModelBuilder Builder(NifSpec spec, PackSet packs) => new(spec, packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };

    static IEnumerable<object> Meshes(EffectInstance fx) => ((System.Collections.IEnumerable)meshes.GetValue(fx)).Cast<object>();
    static object[] FlipsOf(object ms) => (flips.GetValue(ms) as Array)?.Cast<object>().Where(f => f != null).ToArray() ?? [];
    static IEnumerable<ShaderMaterial> Mats(object ms) => new[] { mat, glow }.Select(f => f.GetValue(ms) as ShaderMaterial).Where(m => m != null);

    static ulong Id(ShaderMaterial m, StringName n)
    {
        using var v = m.GetShaderParameter(n);
        return v.VariantType == Variant.Type.Object ? v.AsGodotObject()?.GetInstanceId() ?? 0 : 0;
    }

    /// <summary>Whether a flipbook that sets textures could be one array.</summary>
    static bool Fits(object ms, object f)
    {
        var em = (EffectMesh)def.GetValue(ms);
        if (layers?.GetValue(f) != null || em.Ho != null || em.Surface || em.Morph != null || em.Mesh.Shimmer || (bool)eachOwn.Invoke(null, [em])) return false;
        if (ownT.GetValue(f) is not Texture2D[] { Length: > 1 } t || Array.Exists(t, static x => x is not ImageTexture)) return false;
        return Array.TrueForAll(t, x => x.GetSize() == t[0].GetSize() && ((ImageTexture)x).GetFormat() == ((ImageTexture)t[0]).GetFormat() && Mips(x) == Mips(t[0]));

        static bool Mips(Texture2D x) { using var img = x.GetImage(); return img.HasMipmaps(); }
    }

    public override async void _Ready()
    {
        int files = 0, books = 0, single = 0, needless = 0, sets = 0, numbers = 0, shots = 0, blank = 0, told = 0, worst = 0;
        var arrays = new Dictionary<ulong, long>();
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var builder = Builder(spec, packs);
            int Env(string n, int d) => int.TryParse(System.Environment.GetEnvironmentVariable(n), out int e) ? e : d;
            int every = Env("MS2_FLIP_EVERY", 4), want = DisplayServer.GetName() == "headless" ? 0 : Env("MS2_FLIP_SHOTS", 40);
            var list = packs.List(Archive).Where(n => n.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
            bool stays = false, once = false; int outside = 0;
            for (int k = 0; k < list.Count && !(stays && outside == 3 && once); k++)
            {
                EffectScene sc;
                try { sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k]))); }
                catch (Exception) { continue; }
                if (sc.Meshes.Find(static m => EffectInstance.FlipForm(m)) is not { } em) continue;
                var sources = em.Flips.Find(f => EffectInstance.ArrayFlip(em, f)).Sources;
                if (Builder(spec, packs).EffectFlips(sources) == null) continue;
                if (!stays) { stays = true; Stays(Builder(spec, packs), sources); }
                if (!once) { once = true; Once(packs, Builder(spec, packs), sources); }
                if (outside != 3) outside |= Outside(sc, builder);
            }
            if (!stays || outside != 3 || !once) fails.Add($"no flipbook to look at: array kept {stays}, base map from outside {outside}, two at once {once}");
            NifCache.Clear();
            for (int k = 0; k < list.Count; k += every)
            {
                EffectScene scene;
                try { scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, list[k]))); }
                catch (Exception) { continue; }
                if (!scene.Meshes.Exists(static m => m.Flips.Count > 0)) continue;
                files++;
                var fx = new EffectInstance(scene, builder, 6, 1);
                AddChild(fx);
                fx.SetProcess(false);
                fx.FileSpace = Transform3D.Identity;
                bool any = false;
                foreach (var f in Meshes(fx).SelectMany(FlipsOf))
                    if (layers?.GetValue(f) is int[]) { books++; any = true; } else single++;
                foreach (var ms in Meshes(fx))
                    foreach (var n in new StringName[] { "tex_flip", "glow_flip", "detail_flip" })
                    {
                        using var v = ((ShaderMaterial)mat.GetValue(ms)).GetShaderParameter(n);
                        if (v.VariantType != Variant.Type.Object || v.AsGodotObject() is not Texture2DArray arr || arrays.ContainsKey(arr.GetInstanceId())) continue;
                        using var img = arr.GetLayerData(0);
                        arrays[arr.GetInstanceId()] = (img?.GetDataSize() ?? 0) * arr.GetLayers();
                    }
                for (int s = 0; s < Steps && !fx.Finished; s++)
                {
                    var before = Meshes(fx).Select(ms => Mats(ms).SelectMany(m => maps.Select(n => Id(m, n))).ToArray()).ToArray();
                    var was = layer == null ? [] : Meshes(fx).SelectMany(FlipsOf).Select(f => (int)layer.GetValue(f)).ToArray();
                    fx._Process(1.0 / 30);
                    if (fx.Finished) break;
                    int i = 0;
                    foreach (var ms in Meshes(fx))
                    {
                        int changed = Mats(ms).SelectMany(m => maps.Select(n => Id(m, n))).Zip(before[i++]).Count(static p => p.First != p.Second);
                        sets += changed;
                        if (changed == 0 || !FlipsOf(ms).Any(f => Fits(ms, f))) continue;
                        if (needless == 0) fails.Add($"{list[k]} step {s}: {changed} textures set for the next frame of a flipbook that fits an array");
                        needless += changed;
                    }
                    if (layer != null) numbers += Meshes(fx).SelectMany(FlipsOf).Select(f => (int)layer.GetValue(f)).Zip(was).Count(static p => p.First != p.Second);
                }
                RemoveChild(fx); fx.QueueFree();
                if (!any || shots >= want) continue;
                shots++;
                var (diff, lit, seen) = await Compare(scene, builder);
                worst = Math.Max(worst, diff);
                if (!lit) blank++;
                if (seen) told++;
                if (diff > 2) fails.Add($"{list[k]}: a pixel is {diff} of 255 off the picture with the frames' own textures");
            }
            if (needless > 0) fails.Add($"{needless} textures set for flipbooks that fit an array");
            if (books < 20) fails.Add($"only {books} flipbooks have an array");
            if (arrays.Count < 10) fails.Add($"only {arrays.Count} different arrays: the builder does not find the effects' textures");
            if (want > 0 && (blank * 2 > shots || told * 3 < shots)) fails.Add($"of {shots} effects compared {blank} show nothing and only {told} show a wrong frame");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"effect flip array: {files} files, {books} flipbooks with an array ({arrays.Count} arrays, {arrays.Values.Sum() / 1024} KB), {single} without; "
            + $"{numbers} frames set as a number, {sets} textures set ({needless} needless); {shots} effects compared, {blank} blank, {told} show a wrong frame, largest difference {worst}");
        foreach (var f in fails.Take(20)) GD.PrintErr("effect flip array: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect flip array: PASS" : $"effect flip array: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The array a material draws is the one the next effect gets, however long ago it was asked for.</summary>
    void Stays(ModelBuilder mb, string[] sources)
    {
        var clock = NifCache.Clock;
        double now = clock();
        NifCache.Clock = () => now;
        try
        {
            NifCache.Clear();
            using var m = new ShaderMaterial();
            void Draw() { using var v = Variant.From(mb.EffectFlips(sources).Array); m.SetShaderParameter("tex_flip", v); }
            bool Same() { ulong id = Id(m, "tex_flip"); return NifCache.Count.Models == 1 && mb.EffectFlips(sources).Array.GetInstanceId() == id; }
            Draw();
            now += NifCache.LifetimeSec * 2;
            NifCache.Sweep(now);
            if (!Same()) fails.Add("an array still drawn left the cache after its lifetime: the next effect makes a second one");
            NifCache.Clear();
            Draw();
            for (int i = 0; i < 4; i++) NifCache.FieldLoaded();
            if (!Same()) fails.Add("an array still drawn left the cache at a field load: the next effect makes a second one");
            m.SetShaderParameter("tex_flip", default);
            now += NifCache.LifetimeSec * 2;
            NifCache.Sweep(now);
            if (NifCache.Count.Models != 0) fails.Add("an array nothing draws stays in the cache");
        }
        finally { NifCache.Clear(); NifCache.Clock = clock; }
    }

    /// <summary>A base map set from outside, before the first step and in the middle of a frame: which of the two (1, 2)
    /// the effect has a mesh for, whose frame changes later.</summary>
    int Outside(EffectScene sc, ModelBuilder mb)
    {
        int seen = 0;
        using var mine = ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8));
        foreach (int first in new[] { 0, 3 })
        {
            var fx = new EffectInstance(sc, mb, 6, 1);
            AddChild(fx);
            fx.SetProcess(false);
            for (int s = 0; s < first && !fx.Finished; s++) fx.StepBy(1f / 60);
            foreach (var ms in Meshes(fx))
            {
                if (fx.Finished) break;
                var em = (EffectMesh)def.GetValue(ms);
                var f = FlipsOf(ms).FirstOrDefault(f => layers.GetValue(f) is int[] && (StringName)param.GetValue(f) == "tex");
                if (f == null || Meshes(fx).First(o => ((EffectMesh)def.GetValue(o)).Mesh.Name == em.Mesh.Name) != ms || !fx.SetMeshBaseTexture(em.Mesh.Name, mine)) continue;
                var m = (ShaderMaterial)mat.GetValue(ms);
                float At() { using var v = m.GetShaderParameter("tex_at"); return v.VariantType == Variant.Type.Nil ? -1 : v.AsSingle(); }
                // the frame of the file's own base map is the one drawn before the first step
                var book = (FlipAnim)flipDef.GetValue(f);
                string own = em.Mesh.Textures.GetValueOrDefault("base");
                if (first == 0 && (own == null || !own.Equals(book.Sources[0], StringComparison.OrdinalIgnoreCase) || book.Frame(0, false) != 0)) break;
                fx.StepBy(1e-4f);
                if (fx.Finished) break;
                bool held = At() < 0;
                int n = 0;
                while (At() < 0 && n++ < 240 && !fx.Finished) fx.StepBy(1f / 60);
                if (At() < 0) break;
                seen |= first == 0 ? 1 : 2;
                if (!held) fails.Add($"{em.Mesh.Name} after {first} steps: the base map set from outside is gone before the flipbook's next frame");
                break;
            }
            RemoveChild(fx); fx.QueueFree();
        }
        return seen;
    }

    /// <summary>Two files with the same flipbook whose workers run at once: the second array is let go.</summary>
    void Once(PackSet packs, ModelBuilder mb, string[] sources)
    {
        NifCache.Clear();
        var lease = new NifCache.Lease();
        var pre = new EffectPreload(packs, mb, lease);
        var prep = typeof(EffectPreload).GetNestedType("FilePrep", BindingFlags.NonPublic);
        string key = mb.FlipKey(sources, out var files, out var layer);
        var queue = typeof(EffectPreload).GetField("queue", Any).GetValue(pre);
        var two = new object[2];
        for (int i = 0; i < 2; i++)
        {
            two[i] = Activator.CreateInstance(prep, [new List<(string, string, string)>()]);
            prep.GetField("Books").SetValue(two[i], new List<(string, List<(string, string, string)>, int[])> { (key, files, layer) });
            queue.GetType().GetMethod("Enqueue").Invoke(queue, [two[i]]);
        }
        var prepare = typeof(EffectPreload).GetMethod("Prepare", Any);
        foreach (var p in two) prepare.Invoke(pre, [p, false]);
        foreach (var p in two) prepare.Invoke(pre, [p, true]);
        var made = two.SelectMany(p => (List<(string, ModelBuilder.FlipBook, int)>)prep.GetField("Made").GetValue(p) ?? []).Select(b => b.Item2.Array.GetInstanceId()).ToArray();
        while (pre.Step()) { }
        int left = made.Count(GodotObject.IsInstanceIdValid);
        if (made.Length != 2 || left != 1) fails.Add($"two files with one flipbook: {made.Length} arrays made, {left} left, want 2 and 1");
        pre.Free();
        lease.Dispose();
        NifCache.Clear();
    }

    /// <summary>The effect at three times beside its copy with the frames' own textures: the largest difference of a pixel's
    /// channel, whether anything is drawn, and whether the copy with the wrong frames differs.</summary>
    async Task<(int Diff, bool Lit, bool Seen)> Compare(EffectScene scene, ModelBuilder builder)
    {
        var views = new SubViewport[2]; var fx = new EffectInstance[2]; var cams = new Camera3D[2];
        for (int i = 0; i < 2; i++)
        {
            views[i] = new SubViewport { Size = new Vector2I(Size, Size), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            views[i].AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.2f, 0.2f, 0.2f) } });
            AddChild(views[i]);
            views[i].AddChild(cams[i] = new Camera3D { Current = true, Fov = 40, Near = 0.05f, Far = 4000 });
            views[i].AddChild(fx[i] = new EffectInstance(scene, builder, 6, 1));
            fx[i].SetProcess(false);
            fx[i].FileSpace = Transform3D.Identity;
        }
        int diff = 0; bool lit = false, seen = false;
        for (int s = 1; s <= 12 && !fx[0].Finished && !fx[1].Finished; s++)
        {
            foreach (var f in fx) f._Process(1.0 / 15);
            if (fx[0].Finished || fx[1].Finished) break;
            if (s % 4 != 1) continue;
            Aim(fx[0], cams);
            Swap(fx[1], 0);
            var (d, l) = await Look(views);
            diff = Math.Max(diff, d); lit |= l;
            if (!l) continue;
            Swap(fx[1], 1);
            seen |= (await Look(views)).Diff > 2;
        }
        foreach (var v in views) { RemoveChild(v); v.QueueFree(); }
        return (diff, lit, seen);
    }

    /// <summary>Each frame's own texture in place of its layer, <paramref name="off"/> frames on.</summary>
    static void Swap(EffectInstance fx, int off)
    {
        foreach (var ms in Meshes(fx))
            foreach (var f in FlipsOf(ms))
            {
                if (layers.GetValue(f) is not int[] all || (int)layer.GetValue(f) is var now && now < 0) continue;
                var book = frames.GetValue(f);
                book.GetType().GetMethod("Load", Any).Invoke(book, [from.GetValue(f), flipDef.GetValue(f)]);
                var t = (Texture2D[])book.GetType().GetField("T", Any).GetValue(book);
                var tex = t[(Array.IndexOf(all, now) + off) % t.Length];
                foreach (var m in Mats(ms))
                {
                    if (m == glow.GetValue(ms) && !(bool)twin.GetValue(f)) continue;
                    m.SetShaderParameter((StringName)param.GetValue(f), tex);
                    m.SetShaderParameter((StringName)at.GetValue(f), -1f);
                }
            }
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

    async Task<(int Diff, bool Lit)> Look(SubViewport[] views)
    {
        for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var data = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            using var tex = views[i].GetTexture(); using var img = tex.GetImage();
            img.Convert(Image.Format.Rgb8);
            data[i] = img.GetData();
        }
        int diff = 0; bool lit = false;
        for (int i = 0; i < data[0].Length; i++)
        {
            diff = Math.Max(diff, Math.Abs(data[0][i] - data[1][i]));
            lit |= Math.Abs(data[0][i] - data[0][i % 3]) > 4;
        }
        return (diff, lit);
    }
}

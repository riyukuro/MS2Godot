using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>The picture part of the crowd check: one held frame drawn from the draw tables and without them.</summary>
public partial class CrowdCostCheck
{
    // the most two pictures of one frame may differ in one channel of one pixel
    const int SameWithin = 2;
    // the most pixels that may show the other one of two pieces at the very same depth
    const int SameDepth = 8;
    // the crowd on show
    Crowd held;

    /// <summary>Of two pieces at the very same depth the one drawn last is seen, and which that is depends on numbers the engine
    /// gave materials, shaders and buffers as they came. So a few pixels are looked at again with an order of our own: what
    /// differs then is a fault.</summary>
    void Judge(string name, string state, int over, Func<int> ordered)
    {
        if (over == 0) return;
        int still = InOrder(ordered);
        GD.Print(F($"crowd SAME [{name} {state}] with a fixed draw order: {still} pixels over {SameWithin}"));
        if (still > 0 || over > SameDepth) fails.Add($"{name} {state}: {over} pixels differ from the picture without the tables, {still} with a fixed draw order");
    }

    int InOrder(Func<int> look)
    {
        var own = held.Bodies.SelectMany(MaterialsOf).Distinct().ToList();
        for (int i = 0; i < own.Count; i++) RenderingServer.MaterialSetRenderPriority(own[i].GetRid(), i % 255 - 127);
        int over = look();
        foreach (var m in own) RenderingServer.MaterialSetRenderPriority(m.GetRid(), m.RenderPriority);
        return over;
    }

    async Task SamePictures(string name, string state, Crowd c)
    {
        if (!DrawTables.On && !oneWay) { fails.Add("MS2_CROWD_SAME without the draw tables (MS2_DRAW_TABLES=1, the patched engine)"); return; }
        held = c;
        Hold(c, true);
        if (oneWay) c.Bodies.ToList().ForEach(OnePose);
        for (int i = 0; i < 4; i++) await Frame();
        GD.Print(F($"crowd SAME [{name} {state}] {c.Bodies.Count} bodies, {c.Bodies.Sum(EffectsOf)} other pieces drawn on them"));
        bool timed = Num("MS2_CROWD_GPU", 0) > 0;
        if (timed) GpuBothWays(name, state, (int)Num("MS2_CROWD_GPU", 0));
        else await Looks(name, state, c);
        Hold(c, false);
    }

    /// <summary>The time stands still, for the scripts, the clips and the shaders, or goes on.</summary>
    static void Hold(Crowd c, bool still)
    {
        c.Still = still;
        Engine.TimeScale = still ? 0 : 1;
        c.Layer.ProcessMode = still ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }

    async Task Looks(string name, string state, Crowd c)
    {
        Compare(name, state);
        if (traced)
        {
            // the bodies move on: the geometry the path tracer kept for them has to follow
            Hold(c, false);
            for (int i = 0; i < 20; i++) await Step(c);
            Hold(c, true);
            for (int i = 0; i < 4; i++) await Frame();
            Compare(name, state + "-moved");
        }
        var faded = c.Bodies.Where((_, i) => i % 3 == 0).ToList();
        var hidden = c.Bodies.Where((_, i) => i % 7 == 1).ToList();
        foreach (var b in faded) NodeFade.Set(b, 0.45f, true);
        foreach (var b in hidden) b.Visible = false;
        // materials that change while they are drawn: a value, and the picture of the piece before
        var changed = new List<(ShaderMaterial Of, Variant Emissive, Variant Picture)>();
        foreach (var m in c.Bodies.Where((_, i) => i % 5 == 2).SelectMany(MaterialsOf).Distinct())
            changed.Add((m, m.GetShaderParameter("emissive"), m.GetShaderParameter("base_tex")));
        for (int i = 0; i < changed.Count; i++)
        {
            changed[i].Of.SetShaderParameter("emissive", new Color(0.3f, 0.05f, 0.1f));
            changed[i].Of.SetShaderParameter("base_tex", changed[(i + changed.Count - 1) % changed.Count].Picture);
        }
        // a second pass of another shader over the same meshes, as an outline draws them
        var overlay = new ShaderMaterial { Shader = new Shader { Code = "shader_type spatial;\nrender_mode unshaded, blend_add;\nvoid vertex() { VERTEX += NORMAL * 2.0; }\nvoid fragment() { ALBEDO = vec3(0.1, 0.25, 0.0); }\n" } };
        var outlined = c.Bodies.Where((_, i) => i % 6 == 3).SelectMany(MeshesOf).ToList();
        foreach (var mi in outlined) mi.MaterialOverlay = overlay;
        if (changed.Count == 0) fails.Add($"{name} {state}: no material to change");
        Compare(name, state + "-looks");
        foreach (var mi in outlined) mi.MaterialOverlay = null;
        if (oneWay) Lamps(name, state, c);
        else if (!traced) { Lamps(name, state, c); ValuesOnly(name, state, c); EveryValue(name, state, c); OtherViews(name, state, c); await LivePictures(name, state, changed.ConvertAll(x => x.Of)); }
        foreach (var (m, emissive, picture) in changed) { m.SetShaderParameter("emissive", emissive); m.SetShaderParameter("base_tex", picture); }
        foreach (var b in faded) NodeFade.Set(b, 1, true);
        foreach (var b in hidden) b.Visible = true;
    }

    /// <summary>The held crowd on a floor under two lamps that cast shadows and a sun whose shadow is split in four: many
    /// shadow passes in one frame, where the case itself has one.</summary>
    void Lamps(string name, string state, Crowd c)
    {
        var at = c.Bodies.OfType<Node3D>().Select(b => b.GlobalPosition).ToList();
        var middle = at.Aggregate(Vector3.Zero, (x, y) => x + y) / at.Count;
        var sun = screen.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>().First();
        var (mode, casts) = (sun.DirectionalShadowMode, sun.ShadowEnabled);
        var stage = new Node3D();
        screen.AddChild(stage);
        stage.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(6000, 6000) }, Position = middle, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White } });
        foreach (float x in new[] { -400f, 400f })
            stage.AddChild(new OmniLight3D { Position = middle + new Vector3(x, 500, 0), OmniRange = 3000, OmniAttenuation = 0.5f, OmniShadowMode = OmniLight3D.ShadowMode.Cube, ShadowEnabled = true });
        sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        sun.ShadowEnabled = true;
        Compare(name, state + "-lamps");
        (sun.DirectionalShadowMode, sun.ShadowEnabled) = (mode, casts);
        stage.Free();
    }

    /// <summary>Materials whose picture is drawn by a viewport of their own that draws only while something shows it: every
    /// material of a merged call has to say that its picture is in use, or the picture stands still. Then the viewports go,
    /// and the crowd has to look as with pictures that never were.</summary>
    async Task LivePictures(string name, string state, List<ShaderMaterial> materials)
    {
        var live = new List<(ShaderMaterial Of, Variant Before, SubViewport View, ColorRect Colour)>();
        foreach (var m in materials)
        {
            var v = new SubViewport { Size = new Vector2I(16, 16), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible };
            var colour = new ColorRect { Size = new Vector2(16, 16), Color = Colors.Red };
            v.AddChild(colour);
            AddChild(v);
            live.Add((m, m.GetShaderParameter("base_tex"), v, colour));
            m.SetShaderParameter("base_tex", v.GetTexture());
        }
        // how many viewports went on drawing: a hidden piece's stands still with and without the tables
        async Task<int> Shown(Color c, Func<Color, bool> seen)
        {
            for (int i = 0; i < 10; i++) { await Frame(); RenderingServer.ForceDraw(false, 0); }
            foreach (var l in live) l.Colour.Color = c;
            for (int i = 0; i < 10; i++) { await Frame(); RenderingServer.ForceDraw(false, 0); }
            return live.Count(l => { using var img = l.View.GetTexture().GetImage(); return seen(img.GetPixel(8, 8)); });
        }
        int shown = await Shown(Colors.Green, c => c.G > 0.4f);
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        foreach (var s in shaders) s.Code = DrawTables.PlainCode(s.Code);
        int plain = await Shown(Colors.Blue, c => c.B > 0.4f);
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        GD.Print(F($"crowd LIVE [{name} {state}] {shown} of {live.Count} pictures show the last colour, {plain} without the tables"));
        if (shown < plain || plain == 0) fails.Add($"{name} {state}: {shown} of {live.Count} pictures of viewports go on, {plain} without the tables");
        Compare(name, state + "-live");
        foreach (var l in live) l.Of.SetShaderParameter("base_tex", l.Before);
        foreach (var l in live) l.View.Free();
        Compare(name, state + "-gone");
    }

    /// <summary>Rounds in which a third of all values of every character material are others, pictures and picture lists too:
    /// whatever a look of the game does (dyes, decals, tints, cloaks, glow, moving pictures), it does it with these.</summary>
    void EveryValue(string name, string state, Crowd c)
    {
        var materials = c.Bodies.SelectMany(MaterialsOf).Distinct().ToList();
        var pictures = materials.SelectMany(m => new[] { "base_tex", "ctrl_tex" }.Select(k => m.GetShaderParameter(k))).Where(v => v.AsGodotObject() is Texture2D).ToList();
        using var list = new Texture2DArray();
        list.CreateFromImages(new Godot.Collections.Array<Image>(new[] { Colors.Orange, Colors.SkyBlue }.Select(k => { var img = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8); img.Fill(k); return img; })));
        var pick = new Random(1);
        var floats = new[] { 0f, 0.3f, 0.7f, 1f, 2.5f };
        float Next() => (float)pick.NextDouble() * 1.2f;
        var names = new HashSet<string>();
        var unknown = new HashSet<string>();
        var rounds = new List<List<(ShaderMaterial Of, string Name, Variant Before, Variant Value)>>();
        for (int k = 0; k < 8; k++)
        {
            var round = new List<(ShaderMaterial Of, string Name, Variant Before, Variant Value)>();
            foreach (var m in materials)
                foreach (var u in RenderingServer.GetShaderParameterList(m.Shader.GetRid()))
                {
                    string id = (string)u["name"];
                    // the keys of a controller go with their count, which another draw may have given: none at all is no data of the game
                    if (id != "uv_ctl_keys" && pick.Next(3) != 0) continue;
                    var now = m.GetShaderParameter(id);
                    Variant next = (Variant.Type)(int)u["type"] switch
                    {
                        Variant.Type.Bool => !(now.VariantType == Variant.Type.Nil ? RenderingServer.ShaderGetParameterDefault(m.Shader.GetRid(), id) : now).AsBool(),
                        Variant.Type.Int => pick.Next(4),
                        Variant.Type.Float => floats[pick.Next(floats.Length)],
                        Variant.Type.Vector2 => new Vector2(Next(), Next()),
                        Variant.Type.Vector3 => new Vector3(Next(), Next(), Next()),
                        Variant.Type.Vector4 => new Vector4(Next(), Next(), Next(), Next()),
                        Variant.Type.Color => new Color(Next(), Next(), Next()),
                        Variant.Type.Object => (string)u["hint_string"] != "Texture2D" ? list : pictures[pick.Next(pictures.Count)],
                        Variant.Type.Basis => new Basis(Quaternion.FromEuler(new Vector3(Next(), Next(), Next()))),
                        Variant.Type.Transform3D => new Transform3D(new Basis(Quaternion.FromEuler(new Vector3(Next(), Next(), Next()))), Vector3.Zero),
                        Variant.Type.Projection => new Projection(new Transform3D(new Basis(Quaternion.FromEuler(new Vector3(Next(), Next(), Next()))), Vector3.Zero)),
                        // key count * 4 + type (field_uv.gdshaderinc): with no key at all the shader reads outside its list
                        Variant.Type.PackedInt32Array when id == "uv_ctl_keys" => Enumerable.Range(0, 16).Select(_ => 4 + pick.Next(16)).ToArray(),
                        Variant.Type.PackedInt32Array => Enumerable.Range(0, 16).Select(_ => pick.Next(4)).ToArray(),
                        Variant.Type.PackedFloat32Array => Enumerable.Range(0, 16).Select(_ => Next()).ToArray(),
                        Variant.Type.PackedVector2Array => Enumerable.Range(0, 16).Select(_ => new Vector2(Next(), Next())).ToArray(),
                        Variant.Type.PackedVector3Array => Enumerable.Range(0, 16).Select(_ => new Vector3(Next(), Next(), Next())).ToArray(),
                        Variant.Type.PackedVector4Array => Enumerable.Range(0, 16).Select(_ => new Vector4(Next(), Next(), Next(), Next())).ToArray(),
                        _ => default,
                    };
                    if (next.VariantType == Variant.Type.Nil) { if (unknown.Add(id)) fails.Add($"{id}: a value of a kind the check does not know ({(Variant.Type)(int)u["type"]})"); continue; }
                    names.Add(id);
                    round.Add((m, id, now, next));
                }
            rounds.Add(round);
        }
        // the values change in the same steps both ways: shader code set anew also changes which of two pieces in one place is drawn last
        List<Image> Steps(bool plainly, List<List<(ShaderMaterial Of, string Name, Variant Before, Variant Value)>> rounds)
        {
            var codes = SetForm(plainly);
            var shots = new List<Image>();
            foreach (var round in rounds)
            {
                foreach (var (m, id, _, value) in round) m.SetShaderParameter(id, value);
                shots.Add(Held());
                foreach (var (m, id, value, _) in round) m.SetShaderParameter(id, value);
                shots.Add(Held());
            }
            for (int i = 0; i < codes.Count; i++) codes[i].Of.Code = codes[i].Code;
            return shots;
        }
        int[] Looked(string mark, List<List<(ShaderMaterial Of, string Name, Variant Before, Variant Value)>> some)
        {
            var tables = Steps(false, some);
            var plain = Steps(true, some);
            var over = new int[plain.Count];
            for (int i = 0; i < plain.Count; i++)
            {
                over[i] = Differs(name, $"{state}-every{mark}{(some == rounds ? i / 2 : "")}{(i % 2 == 0 ? "" : "-back")}", tables[i], plain[i]);
                tables[i].Dispose();
                plain[i].Dispose();
            }
            return over;
        }
        var first = Looked("", rounds);
        for (int i = 0; i < rounds.Count; i++)
        {
            int k = i, apart = Math.Max(first[i * 2], first[i * 2 + 1]);
            if (apart == 0) continue;
            int left = 0;
            Judge(name, $"{state}-every{k}", apart, () => left = Looked($"{k}-ordered", [rounds[k]]).Max());
            if (left == 0) continue;
            // the values without which the difference is gone
            foreach (var v in rounds[k].Select(x => x.Name).Distinct().ToList())
                if (InOrder(() => Looked($"{k}-no-{v}", [rounds[k].Where(x => x.Name != v).ToList()]).Max()) == 0) GD.Print(F($"crowd EVERY [{name} {state}] round {k}: the difference is of {v}"));
        }
        GD.Print(F($"crowd EVERY [{name} {state}] {materials.Count} materials, {names.Count} values"));
        // a plain picture where a list of pictures belongs is this one material's mistake: all the others are drawn as before
        var wrong = c.Bodies.SelectMany(MeshesOf).Where(mi => mi.GetActiveMaterial(0) is ShaderMaterial m && RenderingServer.GetShaderParameterList(m.Shader.GetRid()).Any(u => (string)u["name"] == "flip_base_tex")).ToList();
        // npcs whose bones the engine poses are drawn with a form that has no list; players have it
        if (wrong.Count == 0) { if (name[0] == 'p') fails.Add($"{name} {state}: no material with a list of pictures"); return; }
        var bad = (ShaderMaterial)wrong[0].GetActiveMaterial(0);
        var hidden = wrong.Where(mi => mi.GetActiveMaterial(0) == bad).ToList();
        var place = hidden.ConvertAll(mi => mi.Position);
        foreach (var mi in hidden) mi.Position += new Vector3(0, -100000, 0);
        using var good = Held();
        bad.SetShaderParameter("flip_base_tex", pictures[0]);
        using var still = Held();
        var (most, over) = Differ(good, still);
        GD.Print(F($"crowd SAME [{name} {state}-wrong] one picture of the wrong kind: most {most} of 255, {over} pixels over {SameWithin}"));
        if (over > 0) fails.Add($"{name} {state}-wrong: {over} pixels of the others change with one picture of the wrong kind");
        bad.SetShaderParameter("flip_base_tex", default);
        for (int i = 0; i < hidden.Count; i++) hidden[i].Position = place[i];
    }

    /// <summary>The same bodies from behind in a second viewport, and the pieces of one in a world of its own, as the character
    /// window shows them.</summary>
    void OtherViews(string name, string state, Crowd c)
    {
        var at = screen.GetCamera3D();
        var behind = new SubViewport { Size = new Vector2I(960, 540), World3D = screen.FindWorld3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(behind);
        var middle = c.Bodies.Aggregate(Vector3.Zero, (x, b) => x + b.GlobalPosition) / c.Bodies.Count;
        var there = 2 * middle - at.GlobalPosition;
        behind.AddChild(new Camera3D { Fov = at.Fov, Near = at.Near, Far = at.Far, Current = true, Transform = new Transform3D(Basis.Identity, there with { Y = at.GlobalPosition.Y }).LookingAt(middle, Vector3.Up) });
        var window = new SubViewport { Size = new Vector2I(400, 600), OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(window);
        var worn = c.Bodies[^1];
        foreach (var mi in MeshesOf(worn))
        {
            var piece = new MeshInstance3D { Mesh = mi.Mesh, Transform = worn.GlobalTransform.AffineInverse() * mi.GlobalTransform };
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++) piece.SetSurfaceOverrideMaterial(i, mi.GetActiveMaterial(i));
            window.AddChild(piece);
        }
        window.AddChild(new Camera3D { Fov = 40, Near = 1, Far = 2000, Current = true, Transform = new Transform3D(Basis.Identity, new Vector3(0, 100, 350)).LookingAt(new Vector3(0, 70, 0), Vector3.Up) });
        foreach (var (v, what) in new[] { (behind, "behind"), (window, "window") }) { shown = v; Compare(name, $"{state}-{what}"); }
        shown = null;
        behind.Free();
        window.Free();
    }

    // the viewport whose picture is compared, when it is not the first one
    SubViewport shown;

    /// <summary>Materials with a colour and no picture: their row is as large as the buffer they have without the table, so the
    /// change from one to the other cannot be told by the size.</summary>
    void ValuesOnly(string name, string state, Crowd c)
    {
        const string code = "shader_type spatial;\nrender_mode unshaded;\nuniform vec4 tint;\nvoid fragment() { ALBEDO = tint.rgb; }\n";
        using var shader = new Shader { Code = DrawTables.Code(code) };
        var pieces = c.Bodies.Where((_, i) => i % 4 == 0).SelectMany(MeshesOf).ToList();
        var before = pieces.ConvertAll(mi => mi.MaterialOverride);
        for (int i = 0; i < pieces.Count; i++)
        {
            var m = new ShaderMaterial { Shader = shader };
            m.SetShaderParameter("tint", new Color(i % 3 / 2f, i % 5 / 4f, i % 7 / 6f));
            pieces[i].MaterialOverride = m;
        }
        using var tables = Held();
        shader.Code = code;
        using var plain = Held();
        var (most, over) = Differ(tables, plain);
        GD.Print(F($"crowd SAME [{name} {state}-values] {pieces.Count} pieces: most {most} of 255, {over} pixels over {SameWithin}"));
        if (over > 0) fails.Add($"{name} {state}-values: {over} pixels differ from the picture without the tables");
        for (int i = 0; i < pieces.Count; i++) pieces[i].MaterialOverride = before[i];
    }

    static IEnumerable<MeshInstance3D> MeshesOf(Node body) => body.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
        .Where(mi => mi.Mesh != null && mi.IsVisibleInTree());

    static IEnumerable<ShaderMaterial> MaterialsOf(Node body) => MeshesOf(body)
        .SelectMany(mi => Enumerable.Range(0, mi.Mesh.GetSurfaceCount()).Select(mi.GetActiveMaterial)).OfType<ShaderMaterial>().Where(m => ModelBuilder.IsCharacterShader(m.Shader));

    /// <summary>What a body draws that is not a character mesh: the effects of its gear.</summary>
    static int EffectsOf(Node body) => body.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>()
        .Count(g => g.IsVisibleInTree() && !(g is MeshInstance3D mi && Enumerable.Range(0, mi.Mesh?.GetSurfaceCount() ?? 0).Any(k => mi.GetActiveMaterial(k) is ShaderMaterial m && ModelBuilder.IsCharacterShader(m.Shader))));

    /// <summary>Sets the code of every character shader anew, with the table line or without it; what each had.</summary>
    static List<(Shader Of, string Code)> SetForm(bool plainly)
    {
        var shaders = ModelBuilder.CharacterAndGlowShaders().Select(x => (Of: x, x.Code)).ToList();
        foreach (var (of, code) in shaders) of.Code = plainly ? DrawTables.PlainCode(code) : code;
        return shaders;
    }

    int Differs(string name, string state, Image tables, Image plain)
    {
        var (most, over) = Differ(tables, plain);
        GD.Print(F($"crowd SAME [{name} {state}] most {most} of 255, {over} pixels over {SameWithin}"));
        Save(name, state, tables, plain);
        return over;
    }

    static void Save(string name, string state, Image tables, Image plain)
    {
        if (Env("MS2_CROWD_SHOT", "") is not { Length: > 0 } shot) return;
        tables.SavePng($"{shot}-{name}-{state}-tables.png");
        plain.SavePng($"{shot}-{name}-{state}-plain.png");
    }

    void Compare(string name, string state)
    {
        if (oneWay) { Kept(name, state); return; }
        if (traced) { CompareTraced(name, state); return; }
        Judge(name, state, BothWays(name, state), () => BothWays(name, state + "-ordered"));
    }

    int BothWays(string name, string state)
    {
        using var tables = Held();
        using var again = Held();
        double calls = Calls();
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        foreach (var s in shaders) s.Code = DrawTables.PlainCode(s.Code);
        using var plain = Held();
        double plainCalls = Calls();
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        using var back = Held();
        var (noise, _) = Differ(tables, again);
        var (most, over) = Differ(tables, plain);
        var (backMost, backOver) = Differ(tables, back);
        GD.Print(F($"crowd SAME [{name} {state}] {shaders.Count} shaders, {calls:F0} calls against {plainCalls:F0}: most {most} of 255, {over} pixels over {SameWithin} (drawn twice {noise}, put back {backMost}/{backOver})"));
        Save(name, state, tables, plain);
        return Math.Max(over, backOver);
    }

    // MS2_CROWD_SAME=2: each held frame is only saved and its draws counted, whatever the engine: two engines are compared by the files
    readonly bool oneWay = Env("MS2_CROWD_SAME", "0") == "2";

    /// <summary>The body on its skeleton, at one moment of its standing clip, with its own face: the same in every run.</summary>
    static void OnePose(Node3D body)
    {
        foreach (var n in body.FindChildren("*", nameof(Node3D), true, false)) RemotePoses.Leave(n);
        foreach (var n in body.FindChildren("*", nameof(Node3D), true, false).OfType<Node3D>().Append(body).Where(n => n is not (BoneAttachment3D or VisualInstance3D)))
            n.Position = n.Position.Snapped(0.01f);
        // hair and capes on chains swing by their own time
        foreach (var n in body.FindChildren("*", nameof(SkeletonModifier3D), true, false).OfType<SkeletonModifier3D>()) n.Active = false;
        // bones the clip does not move keep the pose they had
        foreach (var s in body.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>()) s.ResetBonePoses();
        foreach (var a in body.FindChildren("*", nameof(AnimationPlayer), true, false).OfType<AnimationPlayer>())
        {
            var clips = a.GetAnimationList();
            string clip = clips.FirstOrDefault(k => k.EndsWith("Idle_A", StringComparison.OrdinalIgnoreCase)) ?? clips.FirstOrDefault();
            if (clip == null) continue;
            a.Stop();
            a.Play(clip, 0);
            a.Seek(0.3, true, true);
        }
        // the face without the picture of the moment: eyes blink at random times
        foreach (var mi in MeshesOf(body).Where(m => m.Name.ToString().Contains("_FA") || m.Name.ToString().StartsWith("FA_"))) mi.SetSurfaceOverrideMaterial(0, null);
        // the particles of gear effects fly at random
        foreach (var n in body.FindChildren("*", nameof(MultiMeshInstance3D), true, false).OfType<MultiMeshInstance3D>()) n.Visible = false;
        // two pieces in one place: the one drawn first is seen, and the engine orders equal ones by when they were made
        var order = MeshesOf(body).OrderBy(m => m.Name.ToString(), StringComparer.Ordinal)
            .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(m.GetActiveMaterial)).Where(m => m != null).Distinct().ToList();
        for (int i = 0; i < order.Count; i++) order[i].RenderPriority = Math.Min(i, (int)Material.RenderPriorityMax);
    }

    void Kept(string name, string state)
    {
        using var img = Held();
        double Info(RenderingServer.ViewportRenderInfoType t, RenderingServer.ViewportRenderInfo i) => RenderingServer.ViewportGetRenderInfo(view, t, i);
        string Of(RenderingServer.ViewportRenderInfoType t) => F($"{Info(t, RenderingServer.ViewportRenderInfo.ObjectsInFrame)} surfaces, {Info(t, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} calls, {Info(t, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} primitives");
        GD.Print(F($"crowd KEPT [{name} {state}] visible {Of(RenderingServer.ViewportRenderInfoType.Visible)}; shadow {Of(RenderingServer.ViewportRenderInfoType.Shadow)}"));
        img.SavePng($"{Env("MS2_CROWD_SHOT", "user://crowd")}-{name}-{state}-kept.png");
    }

    /// <summary>The GPU time of the held frame both ways, in turn. The fastest frames say what the frame costs: other programs
    /// on the card only ever add to a frame.</summary>
    void GpuBothWays(string name, string state, int rounds)
    {
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        var times = new[] { new List<double>(), new List<double>() };
        int turn = (int)Num("MS2_CROWD_TURN", 150);
        for (int r = 0; r < rounds * 2; r++)
        {
            bool plain = r % 2 == 1;
            for (int i = 0; i < shaders.Count; i++) shaders[i].Code = plain ? DrawTables.PlainCode(codes[i]) : codes[i];
            Held().Dispose();
            if (turn > 150) GD.Print(F($"crowd TURN [{name} {state}] {(plain ? "plain" : "tables")}"));
            for (int i = 0; i < turn; i++) { RenderingServer.ForceDraw(false, 0); times[r % 2].Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view)); }
        }
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        Held().Dispose();
        foreach (var t in times) t.Sort();
        string Of(List<double> t) => F($"fastest {t[0]:F3}, tenth {t[t.Count / 10]:F3}, middle {t[t.Count / 2]:F3}");
        GD.Print(F($"crowd GPU [{name} {state}] ms, {times[0].Count} frames each: tables {Of(times[0])}; plain {Of(times[1])}"));
    }

    // ---- path tracing (MS2_CROWD_PT=1; the engine's switch on in an override.cfg, as tests/PtFieldCheck) ----

    readonly bool traced = Env("MS2_CROWD_PT", "0") == "1";
    // frames averaged for a picture, the edge of the squares compared, and what their mean may differ by beside the noise
    const int TracedFrames = 160, TracedSquare = 24;
    const double TracedSlack = 0.6;

    /// <summary>The traced picture of a held frame is noise around one value, another each frame: the means of many frames,
    /// taken over squares, are compared, next to what two such means of the same shaders differ by.</summary>
    void CompareTraced(string name, string state)
    {
        ulong until = Time.GetTicksMsec() + 120000;
        for (int i = 0; i < 20 || (PathTracer.NotReady() != 0 && Time.GetTicksMsec() < until); i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
        var codes = shaders.Select(s => s.Code).ToList();
        int late = PathTracer.NotReady();
        var tables = Mean(name, state, "tables"); var again = Mean(name, state, null);
        foreach (var s in shaders) s.Code = DrawTables.PlainCode(s.Code);
        var plain = Mean(name, state, "plain");
        for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        double noise = Most(tables, again), most = Most(tables, plain);
        GD.Print(F($"crowd TRACED [{name} {state}] tracing {(PathTracer.ShadersReady ? "ready" : "NOT READY")}, squares differ by at most {most:F2} of 255, two of the same by {noise:F2}; brightest {tables.Max():F0}"));
        // compiles, surfaces and geometry too: a picture taken before shows pieces in the pose of an earlier frame, or not at all
        if ((late | PathTracer.NotReady()) != 0) fails.Add($"{name} {state}: the path tracer did not get ready (reasons {late} before, {PathTracer.NotReady()} after)");
        if (most > noise + TracedSlack) fails.Add($"{name} {state}: the traced picture differs by {most:F2} of 255 (noise {noise:F2})");
    }

    static double Most(double[] a, double[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    double[] Mean(string name, string state, string save)
    {
        for (int i = 0; i < 60 || (PathTracer.NotReady() != 0 && i < 3000); i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        double[] sum = null;
        for (int f = 0; f < TracedFrames; f++)
        {
            RenderingServer.ForceDraw(false, 0);
            using var img = screen.GetTexture().GetImage();
            if (f == 0 && save != null && Env("MS2_CROWD_SHOT", "") is { Length: > 0 } shot) img.SavePng($"{shot}-{name}-{state}-traced-{save}.png");
            int w = img.GetWidth(), h = img.GetHeight(), across = (w + TracedSquare - 1) / TracedSquare, down = (h + TracedSquare - 1) / TracedSquare;
            var px = img.GetData();
            int size = px.Length / (w * h);
            var acc = sum ??= new double[across * down * 3];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    for (int k = 0; k < 3; k++) acc[(y / TracedSquare * across + x / TracedSquare) * 3 + k] += px[(y * w + x) * size + k];
        }
        return sum.Select(v => v / ((double)TracedFrames * TracedSquare * TracedSquare)).ToArray();
    }

    /// <summary>Path tracing for the crowd's own world.</summary>
    void Trace()
    {
        if (!PathTracer.Active) { fails.Add("MS2_CROWD_PT: no path tracing here (" + PathTracer.Refusal + ")"); return; }
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.3f, 0.35f, 0.4f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White };
        PathTracer.Enable(env, true, 2);
        screen.AddChild(new WorldEnvironment { Environment = env });
        PathTracer.SetViewport(screen, true);
    }

    double Calls() => RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)
        + RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);

    /// <summary>The held frame, drawn often enough for the pipelines of new shader code to be ready.</summary>
    Image Held()
    {
        for (int i = 0; i < 40; i++) { RenderingServer.ForceDraw(false, 0); OS.DelayMsec(10); }
        return (shown ?? screen).GetTexture().GetImage();
    }

    static (int Most, int Over) Differ(Image a, Image b)
    {
        var x = a.GetData(); var y = b.GetData();
        if (x.Length != y.Length) return (255, int.MaxValue);
        int most = 0, over = 0, size = x.Length / (a.GetWidth() * a.GetHeight());
        for (int p = 0; p < x.Length; p += size)
        {
            int d = 0;
            for (int k = 0; k < size; k++) d = Math.Max(d, Math.Abs(x[p + k] - y[p + k]));
            most = Math.Max(most, d);
            if (d > SameWithin) over++;
        }
        return (most, over);
    }
}

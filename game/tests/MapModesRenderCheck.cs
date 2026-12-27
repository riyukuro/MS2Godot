using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Render check (res://tests/map_modes_render.tscn, game data; needs a GPU, not headless): a model draws the same picture in the
/// form its material took and with the code its form leaves out (MAP_MODES, ENV_MAP) back in. The models of
/// <see cref="Known"/> and every <see cref="Step"/>th model of the archives stand in tiles, each mesh as a character, a field
/// mesh, its glow and its fading copy; the page is drawn as it is, with every shader made the long form and once more as it was.
/// A control page cuts the code from the forms that have it, and must change.
/// "-- --step N" takes every Nth model instead, "--shots DIR" keeps the pages.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class MapModesRenderCheck : Node
{
    const int Step = 997, Side = 16, Tile = 80;
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Npc", "Resource/Model/Character" };
    static readonly (string Archive, string Nif)[] Known =
    {
        ("Resource/Model/Effect", "item/enchant/eff_staffenchant_type1_level2.nif"), // clamped maps
        ("Resource/Model/Effect", "item/eff_dropeffect_elite.nif"),
        ("Resource/Model/Item", "0/02/10200095_f_livelytwintail_a.nif"), // bilinear without mips
        ("Resource/Model/Item", "0/02/10200042_f_wonderbanny_a.nif"),
        ("Resource/Model/Map", "common/cube/co_floor_glass_a01.nif"), // glass and environment maps
        ("Resource/Model/Map", "cave/field/ca_fi_prop_minewheel_a01.nif"),
        ("Resource/Model/Map", "effect/eff_co_galaxy_a01.nif"),
        ("Resource/Model/Effect", "npc/skill/dragonlionhornblue/eff_dragonlionhornblue_attack_02_b_watertrap_ball_locate.nif"),
    };
    static readonly string[] Cut = { ModelBuilder.MapModesDefine, ModelBuilder.EnvMapDefine };

    readonly List<string> fails = new();
    readonly List<(Mesh Mesh, Material Material)> tiles = new();
    readonly HashSet<Shader> shaders = new();
    IEnumerator<int> flow;
    readonly int[] changedByCut = new int[Cut.Length];
    int wait, pages, seen;
    string shots;

    public override void _Ready() => flow = Flow().GetEnumerator();

    public override void _Process(double delta)
    {
        if (wait-- > 0) return;
        try { if (flow.MoveNext()) { wait = flow.Current; return; } }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        for (int i = 0; i < Cut.Length; i++)
            if (changedByCut[i] == 0) fails.Add($"no pixel changed with {Cut[i].Trim()} cut: nothing here needs it");
        for (int i = 0; i < fails.Count && i < 40; i++) GD.PrintErr("map modes render: FAIL " + fails[i]);
        GD.Print($"map modes render: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})")}: {tiles.Count} draws in {pages} pages, {seen} of them seen, {shaders.Count} shaders, {string.Join(" and ", changedByCut)} pixels change with a form's code cut");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    IEnumerable<int> Flow()
    {
        var args = OS.GetCmdlineUserArgs();
        string Arg(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        shots = Arg("--shots");
        int step = Math.Max(1, (Arg("--step") ?? Step.ToString(CultureInfo.InvariantCulture)).ToInt());
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = FieldBuilder.FieldTextureArchives };
        foreach (var (archive, nif) in Known)
            if (packs.Exists(archive, nif)) Take(packs, spec, builder, archive, nif);
            else fails.Add($"{nif}: not in this data");
        foreach (var archive in Archives)
        {
            var files = packs.List(archive).Where(static f => f.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(static f => f, StringComparer.Ordinal).ToArray();
            for (int i = 0; i < files.Length; i += step) Take(packs, spec, builder, archive, files[i]);
        }
        // the draws that hold the code first, so that the first pages are the control
        tiles.Sort(static (a, b) => Long(b.Material).CompareTo(Long(a.Material)));

        var vp = new SubViewport { Size = new Vector2I(Side * Tile, Side * Tile), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.25f, 0.3f, 0.35f) } });
        AddChild(vp);
        vp.AddChild(new Camera3D { Position = new Vector3(0, 0, 50), Projection = Camera3D.ProjectionType.Orthogonal, Size = Side, Current = true, Compositor = Ms2Bloom.GammaOut() });
        vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40, 30, 0) });
        RenderingServer.GlobalShaderParameterSet("ms2_night_glow", 1f); // the glow draws as at night
        Engine.TimeScale = 0;
        for (int from = 0; from < tiles.Count; from += Side * Side, pages++)
        {
            var page = new Node3D();
            vp.AddChild(page);
            var used = new HashSet<Shader>();
            for (int i = from; i < Math.Min(tiles.Count, from + Side * Side); i++)
            {
                var (mesh, material) = tiles[i];
                var box = mesh.GetAabb();
                float scale = 0.9f / Math.Max(1e-3f, box.Size.Length());
                // looked at from above and the side: file z is up
                var turn = Basis.FromEuler(new Vector3(-1.1f, 0, 0)) * new Basis(Vector3.Back, 0.6f) * Basis.Identity.Scaled(Vector3.One * scale);
                var at = new Vector3((i - from) % Side - Side / 2f + 0.5f, Side / 2f - 0.5f - (i - from) / Side, 0);
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = 1 };
                mm.SetInstanceTransform(0, new Transform3D(turn, at - turn * box.GetCenter()));
                mm.SetInstanceColor(0, new Color(0, 0, 0, 0));
                page.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material });
                for (var pass = material; pass is ShaderMaterial sm; pass = sm.NextPass) used.Add(sm.Shader);
            }
            shaders.UnionWith(used);
            yield return 6;
            var was = Shot(vp, "as-is");
            seen += Seen(was, Math.Min(tiles.Count - from, Side * Side));
            yield return 2;
            int still = Differ(was, Shot(vp, null), out _);
            if (still != 0) { fails.Add($"page {pages}: {still} pixels change by themselves"); page.Free(); continue; }

            var kept = Change(used, static code => Cut.Aggregate(code, static (c, d) => c.Contains(d) || !Reads(c, d) ? c : c.Insert(Head(c), d)));
            int made = kept.Count;
            yield return 6;
            int px = Differ(was, Shot(vp, "long"), out int most);
            foreach (var (shader, code) in kept) shader.Code = code;
            if (px != 0) fails.Add($"page {pages}: {px} pixels differ, by {most} at most, with {made} shaders in the long form");

            // the control, one form's code at a time
            for (int i = 0; i < Cut.Length; i++)
            {
                string define = Cut[i];
                kept = Change(used, code => code.Replace(define, ""));
                if (kept.Count == 0) continue;
                yield return 6;
                changedByCut[i] += Differ(was, Shot(vp, "cut" + i), out _);
                foreach (var (shader, code) in kept) shader.Code = code;
            }
            yield return 6;
            if (Differ(was, Shot(vp, null), out _) != 0) fails.Add($"page {pages}: not the first picture again");
            GD.Print($"map modes render: page {pages}: {px} pixels differ with {made} shaders made long");
            page.Free();
        }
        Engine.TimeScale = 1;
    }

    static bool Long(Material material) => material is ShaderMaterial sm && Cut.Any(sm.Shader.Code.Contains);

    static bool Reads(string code, string define) => define == ModelBuilder.EnvMapDefine ? code.Contains("#ifdef ENV_MAP")
        : code.Contains("ms2_map_tex.gdshaderinc") || code.Contains("field_uv.gdshaderinc");

    static int Head(string code) => code.IndexOf('\n', code.IndexOf("shader_type", StringComparison.Ordinal)) + 1;

    static Dictionary<Shader, string> Change(IEnumerable<Shader> shaders, Func<string, string> to)
    {
        var kept = new Dictionary<Shader, string>();
        foreach (var shader in shaders)
        {
            string was = shader.Code, code = to(was);
            if (code == was) continue;
            kept[shader] = was;
            shader.Code = code;
        }
        return kept;
    }

    void Take(PackSet packs, NifSpec spec, ModelBuilder builder, string archive, string nif)
    {
        ModelData md;
        try { md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif))); }
        catch (Exception) { return; } // a file the reader refuses is the format tests' matter
        foreach (var m in md.Meshes)
        {
            var mesh = builder.BuildMesh(m, skin: false, instanceColor: true);
            if (mesh.GetSurfaceCount() == 0 || mesh.SurfaceGetMaterial(0) is not ShaderMaterial field) continue;
            tiles.Add((mesh, field));
            tiles.Add((mesh, builder.CharacterMaterial(m)));
            if (builder.GlowMaterial(m, m.HasUvs1) is { } glow) tiles.Add((mesh, glow));
            var fade = ModelBuilder.FadeMaterial(field, m);
            int test = 0;
            ModelBuilder.SetFade(fade, m, 0.5f, ref test);
            tiles.Add((mesh, fade));
        }
    }

    Image Shot(SubViewport vp, string name)
    {
        var image = vp.GetTexture().GetImage();
        image.Convert(Image.Format.Rgb8);
        if (name != null && shots != null) image.SavePng($"{shots}/page{pages}-{name}.png");
        return image;
    }

    // the tiles with something in them
    static int Seen(Image image, int count)
    {
        int seen = 0;
        var ground = image.GetPixel(0, 0);
        for (int i = 0; i < count; i++)
        {
            bool any = false;
            for (int y = 0; y < Tile && !any; y += 2)
                for (int x = 0; x < Tile && !any; x += 2)
                    any = image.GetPixel(i % Side * Tile + x, i / Side * Tile + y) != ground;
            if (any) seen++;
        }
        return seen;
    }

    static int Differ(Image a, Image b, out int most)
    {
        byte[] x = a.GetData(), y = b.GetData();
        int px = 0;
        most = 0;
        for (int i = 0; i + 2 < x.Length; i += 3)
        {
            int d = Math.Max(Math.Abs(x[i] - y[i]), Math.Max(Math.Abs(x[i + 1] - y[i + 1]), Math.Abs(x[i + 2] - y[i + 2])));
            if (d > 0) px++;
            most = Math.Max(most, d);
        }
        return px;
    }
}

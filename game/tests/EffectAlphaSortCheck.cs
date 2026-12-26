using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/effect_alpha_sort.tscn, headless or on a display, game data) that every draw an effect makes with alpha
/// is sorted on the client's world bound (ComputeDepth = WorldBound.Center . dir - WorldBound.Radius, CompareAlpha
/// @0x1414DEE00), as the field's blended meshes and the characters' are (AlphaSort; NativeSort makes the key of the bound).
/// Effects of every form play turned, scaled and moved, some of them moving on:
/// <list type="bullet">
/// <item>rigid meshes (the jump dust), master meshes' particle clones (the water jump), skinned meshes keyed on their bones'
/// bounds (the water splash, the smoke haze), quad systems with a bound updater in local and world space, and quads keyed
/// on the file's bound (no updater): each one drawn has its bound with the engine, the one of the frame it is drawn in;</item>
/// <item>the bounds are the client's, read back from what is drawn: a rigid mesh's model bound at its node's world, a
/// facing quad system's box of its drawn quads (each one's centre +- its size) in world axes (NiPSBoundUpdater);</item>
/// <item>SORTING_OFF quads have no bound and draw before the sorted ones (EffectInstance.NoSortPriority, the client's no-sort
/// list), the fluid's depth and colour passes (ModelBuilder.MakeFluidShell) included.</item>
/// </list>
/// Needs MS2_DATA (KMS or GMS2 data) and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class EffectAlphaSortCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly string[] Effects =
    {
        "eff_jump_default.nif", "eff_jump_water.nif", "eff_com_water_splash.nif", "eff_co_smoke_haze_01.nif",
        "eff_additional_burn_keep_01.nif", "eff_additional_poison_keep_01.nif", "eff_additional_burn_invoke_01.nif",
        "eff_blueluke_attack_d_charge.nif", "interact_lens_01.nif",
    };
    static readonly string[] Forms = { "mesh", "clone", "skin", "mesh on bones", "local quads", "world quads", "world quads stored bound" };
    /// <summary>Effects only the KMS data holds, each with the forms only it supplies: GMS2 data has no quad system keyed on
    /// its file's bound (no bound updater; EffectAlphaSortCensusTests). On GMS2 data these are skipped, not failed; any
    /// other missing effect still fails.</summary>
    static readonly Dictionary<string, string[]> KmsOnly = new() { ["eff_blueluke_attack_d_charge.nif"] = new[] { "world quads stored bound" } };

    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"effect alpha sort: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        if (!NativeSort.On) { fails.Add("this engine has no sort key of the client's"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        var camera = new Camera3D { Position = new Vector3(40f, 260f, 420f), Far = 20000f };
        AddChild(camera);
        camera.LookAt(Vector3.Zero, Vector3.Up);
        camera.MakeCurrent();

        var fxs = new List<EffectInstance>();
        var skippedForms = new HashSet<string>();
        for (int k = 0; k < Effects.Length; k++)
        {
            string entry = EntryOf(packs, Effects[k]);
            if (entry == null && KmsOnly.TryGetValue(Effects[k], out var only))
            {
                GD.Print($"effect alpha sort: {Effects[k]} not in this data set, skipped (forms {string.Join(", ", only)})");
                skippedForms.UnionWith(only);
                continue;
            }
            if (entry == null) { fails.Add($"{Effects[k]}: not in {Archive}"); continue; }
            var fx = new EffectInstance(EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry))), builder, 30, 1 + k)
            {
                Name = Effects[k].Replace(".nif", ""),
                Position = new Vector3((k % 4 - 1.5f) * 90f, 0, (k / 4 - 0.5f) * 120f),
                RotationDegrees = new Vector3(0, 35f * k, k % 3 == 1 ? 20f : 0),
                Scale = Vector3.One * (k % 2 == 0 ? 1f : 1.5f),
            };
            AddChild(fx);
            fxs.Add(fx);
        }
        if (fails.Count > 0) return;
        await Frames(10);   // the systems emit, the master meshes' clones are born

        var draws = new List<(GeometryInstance3D node, Vector3 c, float r, string kind, float[] bound)>();
        var seen = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int bounds = 0, rigid = 0, quadBoxes = 0, noSort = 0;
        float worst = 0;
        long writes0 = EffectInstance.KeyWrites;
        for (int f = 0; f < 16; f++)
        {
            foreach (var fx in fxs.Where((_, k) => k % 2 == 1)) { fx.Position += new Vector3(6f, 2f, -4f); fx.RotateY(0.1f); }
            var frame = await SortSpheres.Frame(GetTree(), () =>
            {
                draws.Clear();
                foreach (var fx in fxs) fx.KeyedDraws(draws);
                // the headless server has no skeletons to move a skin's bounds by
                if (!SortSpheres.Drawing) draws.RemoveAll(d => d.kind == "mesh on bones");
                foreach (var (node, c, r, kind, bound) in draws) Check(f, node, c, r, kind, bound);
                return draws.ConvertAll(d => new SortSpheres.Want(d.node, d.c, d.r));
            });
            for (int i = 0; i < frame.Count; i++)
            {
                var s = frame[i];
                bounds++;
                float off = s.Off / MathF.Max(1f, MathF.Max(s.Want.Center.Length(), s.Want.Radius));
                worst = MathF.Max(worst, off);
                if (!(off <= 1e-3f)) fails.Add($"frame {f} ({draws[i].kind}): {s}");
            }
            foreach (var fx in fxs)
                foreach (var (node, keyed, isNoSort, priority) in fx.QuadSystems())
                {
                    if (!isNoSort) continue;
                    noSort++;
                    if (keyed || priority != EffectInstance.NoSortPriority || SortSpheres.Read(node).Has != 0f)
                        fails.Add($"frame {f}: {fx.Name} {node.Name}: SORTING_OFF quads keyed {keyed}, priority {priority}");
                }
        }
        long writes = EffectInstance.KeyWrites - writes0;

        void Check(int f, GeometryInstance3D node, Vector3 c, float r, string kind, float[] bound)
        {
            seen[kind] = seen.GetValueOrDefault(kind) + 1;
            string at = $"frame {f}: {node.GetParent()?.Name} {node.Name} ({kind})";
            // a rigid mesh's bound: its model bound at its node's world (the client's WorldBound)
            if (kind is "mesh" or "clone" && bound != null)
            {
                var gx = node.GlobalTransform;
                var bc = gx * new Vector3(bound[0], bound[1], bound[2]);
                float br = gx.Basis.Scale.X * bound[3];      // below 0 with the node's scale (NiBound::Update)
                rigid++;
                if (!Near(bc, c, 1e-3f) || MathF.Abs(br - r) > 1e-3f * MathF.Max(1f, br))
                    fails.Add($"{at}: bound {c} r {r}, the model bound at the node gives {bc} r {br}");
            }
            // a facing quad system's bound: its drawn quads' box in world axes (NiPSBoundUpdater), read off the buffer
            if (node is MultiMeshInstance3D mmi && !kind.Contains("aligned") && !kind.Contains("stored"))
            {
                var (qc, qr, n) = QuadBox(mmi, kind.StartsWith("world", StringComparison.Ordinal) ? null : EffectOf(node).BoundAxes(node));
                if (n == 0) return;
                quadBoxes++;
                if (!Near(qc, c, 1e-2f) || MathF.Abs(qr - r) > 1e-2f * MathF.Max(1f, qr))
                    fails.Add($"{at}: bound {c} r {r}, its {n} drawn quads give {qc} r {qr}");
            }
        }
        // the client's no-sort list draws before the whole alpha list, the biased fluid composites included: a SORTING_OFF
        // draw goes ahead of a fluid's depth pass and its colour pass
        var fluid = FluidShell();
        if (fluid.shell == null) fails.Add("the fluid shell was not made");
        else if (!(EffectInstance.NoSortPriority < fluid.shell.RenderPriority && EffectInstance.NoSortPriority < fluid.colour.RenderPriority))
            fails.Add($"SORTING_OFF priority {EffectInstance.NoSortPriority} does not draw before the fluid's depth pass "
                      + $"{fluid.shell.RenderPriority} and colour pass {fluid.colour.RenderPriority}");
        GD.Print($"effect alpha sort: {bounds} bounds compared, worst {worst} of their size ({string.Join(", ", seen.Select(kv => $"{kv.Key} {kv.Value}"))}); "
                 + $"{rigid} rigid bounds, {quadBoxes} quad boxes, {noSort} SORTING_OFF systems; {writes} bounds given by 16 steps");
        foreach (var form in Forms)
            if (seen.GetValueOrDefault(form) == 0 && !skippedForms.Contains(form) && (SortSpheres.Drawing || form != "mesh on bones")) fails.Add($"no keyed {form} drawn: that form is not checked");
        if (rigid == 0 || quadBoxes == 0 || noSort == 0) fails.Add("a bound check did not run");
    }

    static EffectInstance EffectOf(Node n)
    {
        while (n is not EffectInstance) n = n.GetParent();
        return (EffectInstance)n;
    }

    /// <summary>The client's bound of a facing quad system read off its drawn buffer: the box of each quad's centre +- its size
    /// (the length of its x axis, the camera's right times the size) in the system's axes, world ones for a world-space
    /// system (<paramref name="local"/> null), its middle and half its diagonal, in world space.</summary>
    static (Vector3 c, float r, int n) QuadBox(MultiMeshInstance3D mmi, Basis? local)
    {
        var mm = mmi.Multimesh;
        int n = mm.VisibleInstanceCount >= 0 ? mm.VisibleInstanceCount : mm.InstanceCount;
        if (n == 0) return (default, 0, 0);
        var gx = mmi.GlobalTransform;
        var axes = local ?? gx.Basis.Orthonormalized();
        float scale = gx.Basis.Column0.Length();
        var buf = mm.Buffer;
        int stride = buf.Length / mm.InstanceCount;
        Vector3 k0 = default, k1 = default;
        for (int i = 0; i < n; i++)
        {
            int o = i * stride;
            var p = axes * new Vector3(buf[o + 3], buf[o + 7], buf[o + 11]);
            float size = new Vector3(buf[o], buf[o + 4], buf[o + 8]).Length();
            if (i == 0) k0 = k1 = p;
            k0 = new Vector3(MathF.Min(k0.X, p.X - size), MathF.Min(k0.Y, p.Y - size), MathF.Min(k0.Z, p.Z - size));
            k1 = new Vector3(MathF.Max(k1.X, p.X + size), MathF.Max(k1.Y, p.Y + size), MathF.Max(k1.Z, p.Z + size));
        }
        var mid = axes.Transposed() * ((k0 + k1) * 0.5f);
        return (gx * mid, (k1 - k0).Length() * 0.5f * scale, n);
    }

    /// <summary>A fluid mesh as the field makes it (ModelBuilder.MakeFluidShell): its depth pass and its colour pass.</summary>
    static (Material shell, Material colour) FluidShell()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.AddVertex(Vector3.Zero); st.AddVertex(Vector3.Right); st.AddVertex(Vector3.Forward);
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, new ShaderMaterial());
        ModelBuilder.MakeFluidShell(mesh);
        var shell = mesh.SurfaceGetMaterial(0);
        return shell is ShaderMaterial { NextPass: { } colour } ? (shell, colour) : (null, null);
    }

    static bool Near(Vector3 a, Vector3 b, float rel) => (a - b).Length() <= rel * MathF.Max(1f, MathF.Max(a.Length(), b.Length()));

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    static string EntryOf(PackSet packs, string file)
    {
        foreach (var e in packs.List(Archive))
            if (e.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase)) return e;
        return null;
    }
}

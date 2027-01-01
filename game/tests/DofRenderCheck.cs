using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Depth of field check (res://tests/dof_render.tscn, needs a display): the bloom effect's depth of field
/// (<see cref="Ms2Bloom.Dof"/>, Ms2.Formats.Options.DepthOfField) at its default range 250 / 18000, through the gamma-only
/// path, on a quad of one-pixel columns (0.2 / 0.8) facing the camera at a set view depth. A sharp quad keeps its columns
/// apart; inside the near range or past the far fade the mask takes the quarter-size blur, which evens them out.
/// Cases: a perspective camera with the field's 10 / 100000 planes at 5000 (sharp), 100 (near blur) and 30000 (far blur);
/// an orthogonal camera at 5000 (sharp) and 30000 (far blur); the depth of field off at 100 (sharp). The views with it off
/// compile only the 7 bloom and conversion passes, the views with it on all 14. Three cases have the HDR option's bloom on, alone,
/// with the depth of field and with an outline: it must lighten the picture.
/// Every case, also those with an outlined quad in the middle (depth of field off and on), is drawn a second time in a view on
/// display colours (<see cref="RendererSettings.SetDisplayColours"/>), whose passes write the 8-bit colours themselves: its
/// picture must be the float buffer's to 2 levels, and it compiles only the passes its own way needs.
/// Skipped on an engine that has no such views.
/// Quits with 0 when every case holds, else 1.
/// </summary>
public partial class DofRenderCheck : Node
{
    const int W = 64, H = 32;

    record Case(string Name, bool Orthogonal, float Depth, bool Dof, bool Sharp, bool Outline = false, bool Display = false, bool Bloom = false);

    static readonly Case[] Cases =
    {
        new("perspective 5000", false, 5000, true, true),
        new("perspective 100", false, 100, true, false),
        new("perspective 30000", false, 30000, true, false),
        new("orthogonal 5000", true, 5000, true, true),
        new("orthogonal 30000", true, 30000, true, false),
        new("off, perspective 100", false, 100, false, true),
        new("off, outline", false, 5000, false, true, true),
        new("perspective 100, outline", false, 100, true, false, true),
        new("off, perspective 100" + BloomOn, false, 100, false, true, Bloom: true),
        new("perspective 100" + BloomOn, false, 100, true, false, Bloom: true),
        new("off, outline" + BloomOn, false, 5000, false, true, true, Bloom: true),
    };

    const string OnDisplay = " on display colours", BloomOn = ", bloom on";
    static readonly StringName DisplayMethod = "viewport_set_use_display_colors";
    readonly List<(Case Case, SubViewport View, Ms2Bloom Bloom)> views = new();
    int frames;

    public override void _Ready()
    {
        var shader = new Shader
        {
            Code = @"shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
void fragment() {
	ALBEDO = vec3(mod(floor(FRAGCOORD.x), 2.0) < 0.5 ? 0.2 : 0.8);
}"
        };
        var material = new ShaderMaterial { Shader = shader };
        bool display = RenderingServer.Singleton.HasMethod(DisplayMethod);
        if (!display) GD.Print("dof render: display colours skipped (the engine has no such views)");
        var cases = new List<Case>(Cases);
        if (display)
            foreach (var c in Cases) cases.Add(c with { Name = c.Name + OnDisplay, Display = true });
        foreach (var c in cases)
        {
            var vp = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(vp);
            if (c.Display) RenderingServer.Singleton.Call(DisplayMethod, vp.GetViewportRid(), true);
            var bloom = new Ms2Bloom { ConvertOnly = !c.Bloom, Dof = c.Dof };
            var camera = new Camera3D { Current = true, Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { bloom } } };
            if (c.Orthogonal)
            {
                camera.Projection = Camera3D.ProjectionType.Orthogonal;
                camera.Size = H;
                camera.Near = 1;
                camera.Far = 120000;
            }
            else
            {
                camera.Fov = 50;
                camera.Near = 10;
                camera.Far = 100000;
            }
            vp.AddChild(camera);
            vp.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(4 * c.Depth + 4 * W, 4 * c.Depth + 4 * W) }, MaterialOverride = material,
                Position = new Vector3(0, 0, -c.Depth),
            });
            if (c.Outline)
            {
                var outline = bloom.Outline = OutlinePass.Attach(vp, camera);
                vp.AddChild(new MeshInstance3D   // drawn by the mask only
                {
                    Mesh = new QuadMesh { Size = new Vector2(0.3f * c.Depth, 0.3f * c.Depth) }, Layers = OutlinePass.Bit,
                    MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Colors.Red },
                    Position = new Vector3(0, 0, -0.9f * c.Depth),
                });
                outline.SetActive(true);
            }
            views.Add((c, vp, bloom));
        }
    }

    public override void _Process(double delta)
    {
        foreach (var v in views)
            if (!v.Bloom.Ready) return;
        if (++frames < 8) return;
        var fails = new List<string>();
        var pictures = new Dictionary<string, Image>();
        foreach (var (c, vp, bloom) in views)
        {
            var img = vp.GetTexture().GetImage();
            pictures[c.Name] = img;
            float sum = 0;
            int n = 0;
            for (int y = H / 4; y < H * 3 / 4; y++)
                for (int x = 4; x < W - 5; x++, n++)
                    sum += MathF.Abs(img.GetPixel(x, y).R - img.GetPixel(x + 1, y).R);
            float contrast = sum / n;
            // the 7 of every effect; the depth of field's 3 and the 4 or 3 that touch the picture, 1 more to put the bloom
            // before them on display colours; on display colours the bloom's own 3, or the outline's one without the bloom, in a view that has an outline
            int passes = bloom.CompiledPasses, want = 7 + (c.Dof ? c.Display ? c.Bloom ? 7 : 6 : 7 : 0) + (c.Display ? c.Bloom ? 3 : c.Outline ? 1 : 0 : 0);
            GD.Print($"dof render {c.Name}: column contrast {contrast:0.000}, passes {passes}");
            if (bloom.Failed) fails.Add($"{c.Name}: the effect failed");
            if (bloom.OnDisplayColours != c.Display) fails.Add($"{c.Name}: display colours {bloom.OnDisplayColours}");
            if (c.Outline)
            {
                int coloured = 0;   // the wall is grey, the ring is not
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (img.GetPixel(x, y) is var p && p.R - p.B > 0.1f) coloured++;
                GD.Print($"dof render {c.Name}: {coloured} pixels of the ring");
                if (coloured < 8) fails.Add($"{c.Name}: no outline ({coloured} pixels)");
            }
            else if (c.Sharp ? contrast < 0.3f : contrast > 0.15f) fails.Add($"{c.Name}: contrast {contrast:0.000}, want {(c.Sharp ? "sharp" : "blurred")}");
            if (passes != want) fails.Add($"{c.Name}: {passes} passes compiled, want {want}");
        }
        foreach (var (c, _, _) in views)
        {
            if (!c.Bloom) continue;
            var (lit, plain) = (pictures[c.Name], pictures[c.Name.Replace(BloomOn, "")]);
            float more = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    more += lit.GetPixel(x, y).G - plain.GetPixel(x, y).G;
            more *= 255f / (W * H);
            GD.Print($"dof render {c.Name}: {more:0.0} levels lighter than without the bloom");
            if (more < 2) fails.Add($"{c.Name}: no bloom ({more:0.0} levels lighter)");
        }
        foreach (var (c, _, _) in views)
        {
            if (!c.Display) continue;
            var a = pictures[c.Name];
            var b = pictures[c.Name.Replace(OnDisplay, "")];
            float most = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y));
                    most = MathF.Max(most, MathF.Max(MathF.Abs(p.R - q.R), MathF.Max(MathF.Abs(p.G - q.G), MathF.Abs(p.B - q.B))));
                }
            GD.Print($"dof render {c.Name}: at most {most * 255:0} levels from the float buffer's picture");
            if (most * 255 > 2.5f) fails.Add($"{c.Name}: {most * 255:0} levels from the float buffer's picture");
        }
        GD.Print(fails.Count == 0 ? "dof render: ok" : "dof render: FAIL " + string.Join("; ", fails));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }
}

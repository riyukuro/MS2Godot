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
/// compile only the 7 bloom and conversion passes, the views with it on all 14.
/// Quits with 0 when every case holds, else 1.
/// </summary>
public partial class DofRenderCheck : Node
{
    const int W = 64, H = 32;

    record Case(string Name, bool Orthogonal, float Depth, bool Dof, bool Sharp);

    static readonly Case[] Cases =
    {
        new("perspective 5000", false, 5000, true, true),
        new("perspective 100", false, 100, true, false),
        new("perspective 30000", false, 30000, true, false),
        new("orthogonal 5000", true, 5000, true, true),
        new("orthogonal 30000", true, 30000, true, false),
        new("off, perspective 100", false, 100, false, true),
    };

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
        foreach (var c in Cases)
        {
            var vp = new SubViewport { Size = new Vector2I(W, H), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(vp);
            var bloom = new Ms2Bloom { ConvertOnly = true, Dof = c.Dof };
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
            views.Add((c, vp, bloom));
        }
    }

    public override void _Process(double delta)
    {
        foreach (var v in views)
            if (!v.Bloom.Ready) return;
        if (++frames < 8) return;
        var fails = new List<string>();
        foreach (var (c, vp, bloom) in views)
        {
            var img = vp.GetTexture().GetImage();
            float sum = 0;
            int n = 0;
            for (int y = H / 4; y < H * 3 / 4; y++)
                for (int x = 4; x < W - 5; x++, n++)
                    sum += MathF.Abs(img.GetPixel(x, y).R - img.GetPixel(x + 1, y).R);
            float contrast = sum / n;
            int passes = bloom.CompiledPasses, want = c.Dof ? 14 : 7;
            GD.Print($"dof render {c.Name}: column contrast {contrast:0.000}, passes {passes}");
            if (bloom.Failed) fails.Add($"{c.Name}: the effect failed");
            if (c.Sharp ? contrast < 0.3f : contrast > 0.15f) fails.Add($"{c.Name}: contrast {contrast:0.000}, want {(c.Sharp ? "sharp" : "blurred")}");
            if (passes != want) fails.Add($"{c.Name}: {passes} passes compiled, want {want}");
        }
        GD.Print(fails.Count == 0 ? "dof render: ok" : "dof render: FAIL " + string.Join("; ", fails));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }
}

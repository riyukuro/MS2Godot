using System;
using System.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The raster's lamp lights (<see cref="LampGrid"/>): each ground point takes the lamps nearest to it, each lamp's
/// light is the path tracer's (<see cref="NightLamps.Emitter"/>, the engine's omni falloff), and the field's draws then take
/// none of the night lamp rows; the shader (ms2_lamps.gdshaderinc) holds the same formula.</summary>
[DataFixture]
public class LampGridTests
{
    // a lamp 300 units up at (x, y) (z-up), lit parts 30 units round
    static NightLamps.Lamp Lamp(double x, double y = 0, float emit = 0.5f) =>
        new(new Vec3(x, y, 300), 400, Size: 30, Emit: new[] { emit, emit * 0.5f, 0f });

    [Test]
    public void EachPointTakesItsNearestLamps()
    {
        // six equal lamps 200 apart on x: a point takes the four nearest, the nearest first
        var g = LampGrid.Build(Enumerable.Range(0, 6).Select(i => Lamp(i * 200)).ToList());
        Assert.That(g.Lights, Has.Count.EqualTo(6));
        Assert.That(g.Dropped, Is.Zero);
        Assert.That(g.CellAt(10, 0), Is.EqualTo(new[] { 0, 1, 2, 3 }));
        Assert.That(g.CellAt(990, 0), Is.EqualTo(new[] { 5, 4, 3, 2 }));
        Assert.That(g.CellAt(410, 0).Take(2), Is.EquivalentTo(new[] { 2, 3 }));
        Assert.That(g.CellAt(410, 0), Has.Count.EqualTo(LampGrid.Slots));
        // y-up: the field's y is Godot's -z
        var h = LampGrid.Build(new() { Lamp(0, 0), Lamp(0, 1000) });
        Assert.That(h.CellAt(10, -990), Is.EqualTo(new[] { 1, 0 }));
        Assert.That(h.CellAt(10, 10), Is.EqualTo(new[] { 0, 1 }));
        // past every lamp's reach: none
        Assert.That(g.CellAt(1e6, 0), Is.Empty);
        // a brighter lamp a little farther beats a dim one
        var b = LampGrid.Build(new() { Lamp(0, emit: 0.01f), Lamp(150, emit: 0.5f) });
        Assert.That(b.CellAt(10, 0).First(), Is.EqualTo(1));
    }

    [Test]
    public void LampsWithoutAnEmissionAreLeftOutAndCounted()
    {
        var g = LampGrid.Build(new() { Lamp(0), new NightLamps.Lamp(new Vec3(100, 0, 300), 400), Lamp(0) with { Size = 0 } });
        Assert.That(g.Lights, Has.Count.EqualTo(1));
        Assert.That(g.Dropped, Is.EqualTo(2));
        Assert.That(LampGrid.Build(new()).CellAt(0, 0), Is.Empty);
    }

    [Test]
    public void LightIsTheTracersOmniLight()
    {
        // a faint lamp, so the tracer's reach (1/1024 of white) is inside the raster's: the two agree everywhere
        const double mpu = 0.01;
        var lamp = Lamp(0, emit: 0.001f);
        var pt = NightLamps.Emitter(lamp, mpu, 1f).Value;
        Assert.That(pt.Range, Is.LessThan(LampGrid.Reach));
        var l = LampGrid.Build(new() { lamp }).Lights.Single();
        Assert.That(l.Range, Is.EqualTo(pt.Range).Within(1e-3).Percent);
        var up = new Vec3(0, 1, 0);
        foreach (double x in new[] { 0.0, 100, 300, 600, 900, 1100, 1300 })
        {
            // the ground (y 0, Godot y-up) x away from below the lamp: irradiance E / d^2 (metres) x cos x the window
            double d = Math.Sqrt(x * x + 300 * 300), dm = d * mpu, rm = pt.Range * mpu;
            double win = d >= pt.Range ? 0 : Math.Pow(1 - Math.Pow(dm / rm, 4), 2);
            double want = pt.Energy * win * (300 / d) / (dm * dm);
            var got = LampGrid.At(l, new Vec3(x, 0, 0), up);
            Assert.That(got.R, Is.EqualTo(want * pt.Colour[0]).Within(1e-3).Percent.Or.EqualTo(0).Within(1e-12), $"red at {d:0}");
            Assert.That(got.G, Is.EqualTo(want * pt.Colour[1]).Within(1e-3).Percent.Or.EqualTo(0).Within(1e-12), $"green at {d:0}");
            Assert.That(got.B, Is.Zero);
        }
        // the light falls with distance, and is flat inside the lit parts' sphere
        Assert.That(LampGrid.At(l, new Vec3(0, 200, 0), up).R, Is.GreaterThan(LampGrid.At(l, new Vec3(0, 100, 0), up).R));
        Assert.That(LampGrid.At(l, new Vec3(0, 290, 0), up).R, Is.EqualTo(LampGrid.At(l, new Vec3(0, 280, 0), up).R).Within(1).Percent);
        // facing away: none
        Assert.That(LampGrid.At(l, new Vec3(0, 0, 0), new Vec3(0, -1, 0)).R, Is.Zero);
        // a bright lamp's reach stops at the raster's
        Assert.That(LampGrid.Build(new() { Lamp(0, emit: 5f) }).Lights.Single().Range, Is.EqualTo(LampGrid.Reach));
    }

    [Test]
    public void FieldDrawsTakeNoNightRowWithTheGrid()
    {
        var mesh = new FieldEntity { Raw = new XEntity { Id = "r", ModelName = "mesh" }, Flat = new FlatModel { Name = "mesh" } };
        mesh.Flat.Mixins.Add("Mesh"); mesh.Flat.Mixins.Add("Lightable");
        mesh.Flat.Props["MaxPointLights"] = "3"; mesh.Flat.Props["MaxSpotLights"] = "2";
        var set = new FieldLightSet();
        NightLamps.Add(set, new[] { new NightLamps.Lamp(new Vec3(0, 0, 300), 400), new NightLamps.Lamp(new Vec3(300, 0, 300), 400) });
        var c = new Vec3(100, 0, 0);
        uint night = (1u << set.NightLights) - 1, at = set.Unlit(mesh, c, 50);
        Assert.That(at & night, Is.Not.EqualTo(night), "without the grid a near lamp's row lights the draw");
        set.LampsByGrid = true;
        uint grid = set.Unlit(mesh, c, 50);
        Assert.That(grid & night, Is.EqualTo(night), "with it every night row is off");
        Assert.That(grid & ~night, Is.EqualTo(at & ~night), "the effect slots as they were");
    }

    /// <summary>ms2_lamps.gdshaderinc's ms2_lamp_at is <see cref="LampGrid.At"/>, its globals are declared in project.godot,
    /// and field_lit adds the lamps' light: edit the shader and <see cref="LampGrid.At"/> together.</summary>
    [Test]
    public void ShaderHoldsTheSameFormula()
    {
        string inc = FieldLightShaderMirrorTests.Flat(FieldLightShaderMirrorTests.GameFile("shaders", "ms2_lamps.gdshaderinc"));
        foreach (var line in new[]
        {
            "float d2 = dot(to, to), r2 = a.w * a.w;",
            "if (d2 >= r2) { return vec3(0.0); }",
            "float x = d2 / r2, w = 1.0 - x * x;",
            "float ndl = max(dot(to, n), 0.0) / max(sqrt(d2), 1e-6);",
            "return b.rgb * (w * w * ndl / max(d2, b.w * b.w));",
            $"for (int k = 0; k < {LampGrid.Slots}; k++) {{",
            "return sum * ms2_lamp_dim;",
        })
            Assert.That(inc, Does.Contain(FieldLightShaderMirrorTests.Flat(line)));
        string project = FieldLightShaderMirrorTests.GameFile("project.godot");
        foreach (var (type, g) in new[] { ("sampler2D", "ms2_lamp_table"), ("sampler2D", "ms2_lamp_grid"), ("vec3", "ms2_lamp_cells"), ("float", "ms2_lamp_dim") })
        {
            Assert.That(inc, Does.Contain($"global uniform {type} {g}"), g);
            Assert.That(project, Does.Contain($"\n{g}={{"), $"{g} in project.godot");
        }
        string field = FieldLightShaderMirrorTests.Flat(FieldLightShaderMirrorTests.GameFile("shaders", "field_lit.gdshader"));
        Assert.That(field, Does.Contain("#include \"res://shaders/ms2_lamps.gdshaderinc\""));
        Assert.That(field, Does.Contain("vec3 lamp = ms2_lamps(world_pos, normalize(world_normal));"));
    }
}

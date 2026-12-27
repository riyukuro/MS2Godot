using System;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Picture check (res://tests/sun_box_filter.tscn, no game data) of the engine's sun shadow filter and fixed map (engine patches 0110
/// and 0111) against the numbers on paper. A sheet turned 20 degrees hangs over a white floor under a light that shines straight
/// down; the map is a square of 128 units on 256 texels, so a texel is half a unit and 32 pixels of the picture.
/// - filter: every pixel is the share of lit texels in a box around it, for boxes 3, 2 and 1 texels wide; a wider blur gives the
///   3 texels again, blur 0 the narrowest;
/// - border: the square's edge in the picture: full shadow up to the border zone, then a smooth step to lit, lit outside;
/// - fit: a wall at the end of the range, all in shadow, with a far corner of the view on the map's x axis (there the view
///   touches the map's border): no pixel is lit, for one map, 2 and 4 splits (the ramp of the border must not reach a fitted map);
/// - refused: with a second shadowed light the fixed map stays off and the roof's shadow goes on over its outer side; with a
///   light of a size it stays off too, and a caster over its border throws a shadow that ends where the caster does.
/// Prints each case's largest and mean error, and a hash of the pictures with the box filter off (one map, 2 and 4 splits), to
/// hold against another engine's. Quits with 0, 1 when a case fails. An engine without the filter or the fixed map takes only
/// these pictures and says "skipped", 0; so does, without a picture, the Compatibility renderer.
/// </summary>
public partial class SunBoxFilterCheck : Node
{
    const int Size = 512, Wait = 4;
    const float Half = 64f, View = 8f, Texel = 2f * Half / 256, Range = 400f, WideView = 120f;
    const string LitWall = "wall without its shadow";
    const string FilterKey = "rendering/lights_and_shadows/directional_shadow/box_filter";
    static readonly StringName Method = "light_directional_set_shadow_fixed_box";

    SubViewport view;
    Camera3D cam;
    DirectionalLight3D sun, second;
    MeshInstance3D sheet, floor;
    int at = -1, wait;
    float lit;
    bool failed, patched;

    readonly record struct Case(string Name, float Blur, float Width, float Fade = 0, bool Box = true, float CamX = 0,
        DirectionalLight3D.ShadowMode Mode = DirectionalLight3D.ShadowMode.Orthogonal, bool Roof = false, bool Second = false, float Angle = 0, bool Disk = false, Vector3 Center = default, float Near = 1);

    static readonly Case[] Cases =
    {
        new("lit floor", 0.75f, 0),
        new("filter 3 texels", 0.75f, 3), new("filter 3 texels, centre between texels", 0.75f, 3, Center: new(0.2f, 3, 0.15f)),
        new("filter 2 texels", 0.5f, 2), new("filter 1 texel", 0.25f, 1), new("blur too wide", 2f, 3), new("blur 0", 0f, -1),
        new("border, a line", 0.75f, 3, CamX: Half, Roof: true), new("border, 2 units", 0.75f, 3, Fade: 2, CamX: Half, Roof: true),
        new(LitWall, 0.75f, 0, Box: false, Roof: true),
        new("fit, one map", 0.75f, 0, Box: false, Roof: true),
        new("fit, 2 splits", 0.75f, 0, Box: false, Roof: true, Mode: DirectionalLight3D.ShadowMode.Parallel2Splits, Near: 0.1f * Range),
        new("fit, 4 splits", 0.75f, 0, Box: false, Roof: true, Mode: DirectionalLight3D.ShadowMode.Parallel4Splits, Near: 0.5f * Range),
        new("refused, two lights", 0.75f, 0, CamX: -Half, Roof: true, Second: true),
        new("refused, two lights, other side", 0.75f, 0, CamX: Half, Roof: true, Second: true),
        new("refused, a light with a size", 0.75f, 0, CamX: Half, Angle: 1),
        new("disk, one map", 1f, 0, Box: false, Disk: true),
        new("disk, 2 splits", 1f, 0, Box: false, Disk: true, Mode: DirectionalLight3D.ShadowMode.Parallel2Splits),
        new("disk, 4 splits", 1f, 0, Box: false, Disk: true, Mode: DirectionalLight3D.ShadowMode.Parallel4Splits),
    };

    public override void _Ready()
    {
        patched = RenderingServer.Singleton.HasMethod(Method) && ProjectSettings.Singleton.PropertyGetRevert(FilterKey).VariantType == Variant.Type.Bool;
        if (RenderingServer.GetRenderingDevice() == null)
        {
            GD.Print("sun box filter: skipped, this renderer has no box filter with a fixed map");
            GetTree().Quit(0);
            return;
        }
        view = new SubViewport { Size = new(Size, Size), OwnWorld3D = true, UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(view);
        view.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.Black } });
        var white = new StandardMaterial3D { AlbedoColor = Colors.White, SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled, DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Lambert };
        view.AddChild(floor = new MeshInstance3D { Mesh = new PlaneMesh { Size = new(2000, 2000) }, MaterialOverride = white, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        view.AddChild(sheet = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly });
        view.AddChild(cam = new Camera3D { Compositor = Ms2Bloom.GammaOut() });   // as every view of the game (GammaGuard)
        view.AddChild(sun = Light());
        view.AddChild(second = Light());
        second.LightColor = Colors.Black;
        view.PositionalShadowAtlasSize = 0;
        Next();
    }

    static DirectionalLight3D Light()
    {
        var l = new DirectionalLight3D { LightEnergy = 1f, ShadowBias = 0, ShadowNormalBias = 0, DirectionalShadowFadeStart = 1f, DirectionalShadowMaxDistance = Range,
            DirectionalShadowSplit1 = 0.1f, DirectionalShadowSplit2 = 0.2f, DirectionalShadowSplit3 = 0.5f };
        l.Basis = Basis.LookingAt(Vector3.Down, Vector3.Forward);
        return l;
    }

    void Next()
    {
        at++;
        while (!patched && at < Cases.Length && !Cases[at].Disk) at++;
        if (at == Cases.Length)
        {
            Use(false, 256);   // the project's own values back
            GD.Print(!patched ? "sun box filter: skipped, this engine has no box filter with a fixed map" : failed ? "sun box filter: FAIL" : "sun box filter: ok");
            GetTree().Quit(failed ? 1 : 0);
            return;
        }
        var c = Cases[at];
        Use(!c.Disk, 256);
        sun.ShadowBlur = c.Blur;
        sun.DirectionalShadowMode = c.Mode;
        sun.LightAngularDistance = c.Angle;
        sun.ShadowEnabled = at > 0 && c.Name != LitWall;
        second.Visible = second.ShadowEnabled = c.Second;
        sheet.Mesh = new PlaneMesh { Size = c.Roof ? new(1900, 1900) : new(30, 30) };
        sheet.Transform = c.Roof ? new Transform3D(Basis.Identity, new(0, 200, 0)) : c.Angle > 0 ? new Transform3D(Basis.Identity, new(Half, 10, 0))
            : new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(20)), new Vector3(-14.13f, 10, 0.37f));
        sun.Basis = Basis.LookingAt(Vector3.Down, Vector3.Forward);
        floor.Transform = Transform3D.Identity;
        if (c.Roof && !c.Box)
        {
            // the view rolled by 45 degrees, so that a far corner lies level with the middle of the (last) split's sphere; the map's
            // x axis goes through both, the light falls on the wall from behind the camera
            cam.Projection = Camera3D.ProjectionType.Perspective;
            cam.Fov = 60; cam.Near = 1; cam.Far = 600;
            cam.Transform = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 4), Vector3.Zero);
            var x = new Vector3(Range * MathF.Tan(MathF.PI / 6) * MathF.Sqrt(2), 0, -(Range - c.Near) / 2).Normalized();
            var down = (Vector3.Down + new Vector3(x.Z, 0, -x.X)).Normalized();
            sun.Basis = new Basis(x, x.Cross(down), -down);
            sheet.Transform = new Transform3D(new Basis(x, -down, down.Cross(x)), new Vector3(0, 0, -Range / 2) - down * 300);
            floor.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), new(0, 0, 1 - Range));
        }
        else
        {
            cam.Projection = Camera3D.ProjectionType.Orthogonal;
            cam.Size = c.Angle > 0 ? WideView : View; cam.Near = 1; cam.Far = 100;
            cam.LookAtFromPosition(new Vector3(c.CamX, 50, 0), new Vector3(c.CamX, 0, 0), Vector3.Forward);
        }
        if (patched) RenderingServer.Singleton.Call(Method, sun.GetBase(), c.Box, c.Center, Half, c.Fade);
        wait = Wait;
    }

    static void Use(bool box, int atlas)
    {
        ProjectSettings.SetSetting(FilterKey, box);   // the engine reads it as the quality is set
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftMedium);   // radius 2: blur 0.75 is 1.5 texels
        RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
    }

    public override void _Process(double delta)
    {
        if (view == null || --wait > 0) return;
        Measure();
        Next();
    }

    /// <summary>Whether the map's texel (x, z) holds the sheet: its middle is under it.</summary>
    bool Covered(int x, int z)
    {
        var p = sheet.Transform.AffineInverse() * new Vector3((x + 0.5f) * Texel, sheet.Position.Y, (z + 0.5f) * Texel);
        return Mathf.Abs(p.X) < 15 && Mathf.Abs(p.Z) < 15;
    }

    /// <summary>The lit share of a box of <paramref name="width"/> texels around the place (x, z).</summary>
    float Box(float x, float z, float width)
    {
        float u = x / Texel, v = z / Texel, h = width / 2, sum = 0;
        for (int i = (int)MathF.Floor(u - h); i < u + h; i++)
            for (int j = (int)MathF.Floor(v - h); j < v + h; j++)
                if (!Covered(i, j)) sum += (Math.Min(u + h, i + 1) - Math.Max(u - h, i)) * (Math.Min(v + h, j + 1) - Math.Max(v - h, j));
        return sum / (width * width);
    }

    void Measure()
    {
        var c = Cases[at];
        using var image = view.GetTexture().GetImage();
        float Red(int x, int y) => image.GetPixel(x, y).LinearToSrgb().R;   // back from the view's gamma step
        if (at == 0) { lit = Red(Size / 2, Size / 2); GD.Print($"sun box filter: lit floor {lit:F4}"); if (lit < 0.01f) failed = true; return; }
        if (c.Name == LitWall)
        {
            float least = Math.Min(Red(Size / 2, Size / 2), Math.Min(Red(0, 0), Red(Size - 1, Size - 1)));
            GD.Print($"sun box filter: {c.Name} {least:F4}"); if (least < 0.1f) failed = true;
            return;
        }
        if (c.Disk)
        {
            image.Convert(Image.Format.Rgbah);
            GD.Print($"sun box filter: {c.Name}: picture {System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.GetData()))[..16]}");
            return;
        }
        double sum = 0; float worst = 0; int bad = 0, count = 0, partial = 0;
        for (int y = 0; y < Size; y += 3)
            for (int x = 0; x < Size; x += 3)
            {
                float got = Red(x, y) / lit, want;
                float wx = c.CamX + ((x + 0.5f) / Size - 0.5f) * cam.Size, wz = ((y + 0.5f) / Size - 0.5f) * cam.Size;
                if ((c.Roof && !c.Box) || c.Second) want = 0;
                else if (c.Angle > 0) want = Mathf.Abs(wx - Half) < 15 && Mathf.Abs(wz) < 15 ? 0 : 1;
                else if (c.Roof) want = c.Fade > 0 ? Mathf.SmoothStep(Half - c.Fade, Half, wx) : wx < Half ? 0 : 1;
                else want = c.Width < 0 ? (Covered((int)MathF.Floor(wx / Texel), (int)MathF.Floor(wz / Texel)) ? 0 : 1) : Box(wx, wz, c.Width);
                if (want is > 0.02f and < 0.98f) partial++;
                float e = Mathf.Abs(got - want);
                count++; sum += e; worst = Math.Max(worst, e);
                if (e > 0.03f) bad++;
            }
        // a texel whose middle the sheet's edge all but touches may fall either way; the line of the border is one texel wide,
        // the narrowest box is not nothing; the wide view's map is coarse beside the caster's edges; a fitted map has no lit pixel
        double most = (c.Roof && !c.Box) || c.Second ? 0 : c.Angle > 0 ? 0.03 : c.Width < 0 || (c.Roof && c.Fade == 0 && c.Box && !c.Second && c.Angle == 0) ? 0.08 : 0.01;
        bool fail = count == 0 || bad > most * count || (!c.Roof && partial == 0 && c.Width > 0);
        failed |= fail;
        GD.Print($"sun box filter: {c.Name}: {count} pixels, mean error {sum / count:F4}, largest {worst:F3}, off by more than 0.03: {(double)bad / count:P2}{(fail ? " FAIL" : "")}");
    }
}

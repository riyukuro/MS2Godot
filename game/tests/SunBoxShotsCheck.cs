using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_box_shots.tscn) of the sun's map held to the client's box (Field.PlaceSunBox, engine patches 0110 and
/// 0111) against the map fitted to the view. It opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z --dir SHOTDIR), and for
/// each of <see cref="Views"/> lets the camera come to rest, pauses the tree and draws the same picture with: no sun shadow, the
/// fitted map with the finest disk filter (the reference), the fitted map with the disk of 8 samples (as before the box), the box
/// as the field placed it, and a box twice as wide on a map twice as large (the same texel, wide enough for the whole view). A
/// raised view moves the eye and its target up together: the ground lies that much lower than the target.
/// Then the camera stands still and the wide box alone moves by <see cref="Slides"/> steps of a walk with a climb: a pixel that
/// changes is an edge that swims. (The field's own box would also change where its border passes over the picture.) What lies
/// outside the field's box has no shadow: a pixel in full shadow in the reference and in the wide box but lit in the box is
/// outside, one lit in both boxes is a leak.
/// Prints per view the grain on the shadow's edge (rms from the reference, 8 bit steps), the 8 x 8 pixel blocks whose shadow is lost
/// or added against the reference, the pixels where the box differs from the wide one, and the pixels that change as the wide box
/// moves. FAIL: the box is not on, more than <see cref="MaxLost"/> of the blocks lost, more than <see cref="MaxAdded"/> added, more
/// than <see cref="MaxSwim"/> of the pixels changed, or the box still on with the free camera (at the quality low: not on).
/// --views a,b takes some of the views. --square original draws the box picture with the client's square instead of the field's, --square small with what a small card takes. --quality low|medium takes that shadow quality. --half and --fade draw the box picture with another half size and border than the field's. An engine without the box: "skipped", 0.
/// Files: VIEW_{none,finest,fit,box,wide}.png. Quits with 0, 1 when it fails, 2 when the field does not load.
/// </summary>
public partial class SunBoxShotsCheck : Node
{
    const int LoadFrames = 60 * 300, Swap = 4, Slides = 6;   // the first of them stays in place: what changes by itself
    const double SettleSeconds = 6, MaxLost = 0.03, MaxAdded = 0.002, MaxSwim = 0.0005;
    static readonly Vector3 SlideStep = new(37.3f, 11.7f, 21.9f);
    static readonly (string Name, float Distance, float Turn, float Raise)[] Views =
    {
        ("default", 0, 0, 0), ("default_90", 0, 90, 0), ("default_180", 0, 180, 0), ("default_270", 0, 270, 0),
        ("near", 300, 0, 0), ("middle", 800, 0, 0), ("far", 9999, 0, 0),
        ("low_ground_500", 0, 0, 500), ("low_ground_1000", 0, 0, 1000),
    };
    static readonly string[] Names = { "none", "finest", "fit", "box", "wide" };
    static readonly StringName Method = "light_directional_set_shadow_fixed_box";
    const string BoxFilterKey = "rendering/lights_and_shadows/directional_shadow/box_filter";

    string dir = "";
    string[] only;
    int frames, wait = -1, view = -1, shot, compared;
    double settle;
    float turned, boxBlur, startDistance;
    bool failed, freeAsked;
    Camera3D cam;
    DirectionalLight3D sun;
    Vector3 center;
    int atlas, side;   // the square by its map at high quality, and the map it has
    bool original;
    float half, halfAsked, fade = Ms2.Formats.World.SunShadowBox.Fade;
    readonly byte[][] shots = new byte[Names.Length][];
    int width, height;
    long swimPixels, stillPixels;
    float full;   // the depth of a full shadow in this view
    long outside, leaks;
    int swimMax;

    static T Get<T>(Field f, string name) => (T)typeof(Field).GetField(name, System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static).GetValue(f);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--dir") dir = args[i + 1];
            else if (args[i] == "--quality") Settings.ShadowQuality = Ms2.Formats.Options.ShadowOptions.Parse(args[i + 1], out _);
            else if (args[i] == "--half") halfAsked = args[i + 1].ToFloat();
            else if (args[i] == "--square") { original = args[i + 1] == "original"; Field.SunSmallSquare = args[i + 1] == "small"; }
            else if (args[i] == "--fade") fade = args[i + 1].ToFloat();
            else if (args[i] == "--views") only = args[i + 1].Split(',');
        if (!RenderingServer.Singleton.HasMethod(Method)) { GD.Print("sun box shots: skipped, this engine cannot hold the sun's map to a box"); GetTree().Quit(0); return; }
        GameOptions.Current.GraphicOption.ShadowLevel = 3;
        GameOptions.Current.GraphicOption.DisplayHdr = false;
        DirAccess.MakeDirRecursiveAbsolute(dir);
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    void Fail(string why, int code = 1) { GD.Print("sun box shots: FAIL " + why); failed = true; if (code != 1) GetTree().Quit(code); }

    public override void _Process(double delta)
    {
        frames++;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete)
        {
            if (frames > LoadFrames) Fail("the field did not load", 2);
            return;
        }
        if (view < 0 || settle > 0)
        {
            if (view < 0) { NextView(f); return; }
            if ((settle -= Math.Min(delta, 0.1)) > 0) return;
            if (freeAsked)
            {
                bool low = Settings.ShadowQuality == Ms2.Formats.Options.ShadowOptions.Low;      // its one square stays in every camera
                if (f.SunBoxOn != low) Fail(low ? "no box with the free camera at low" : "the box is on with the free camera");
                else GD.Print($"sun box shots: free camera: {(low ? "the box" : "fitted map")} ok");
                if (compared == 0) Fail("no view had a shadow");
                GetTree().Quit(failed ? 1 : 0);
                return;
            }
            Still(f);
            return;
        }
        if (--wait > 0) return;
        Take();
        if (++shot < Names.Length + Slides) { Use(); return; }
        Verdict();
        Restore();
        NextView(f);
    }

    void NextView(Field f)
    {
        GetTree().Paused = false;
        Engine.TimeScale = 1;
        settle = SettleSeconds;
        do view++; while (view < Views.Length && only != null && Array.IndexOf(only, Views[view].Name) < 0);
        if (view == Views.Length) { freeAsked = true; f.SetFreeCamera(true); return; }
        var v = Views[view];
        // the field's own distance is the one every default view goes back to
        if (startDistance == 0f) startDistance = f.CameraDistance;
        f.SetCameraView(v.Distance > 0 ? v.Distance : startDistance, null, v.Turn - turned);
        turned = v.Turn;
    }

    void Still(Field f)
    {
        cam = GetViewport().GetCamera3D();
        sun = Get<DirectionalLight3D>(f, "sunLight");
        if (!f.SunBoxOn || f.CameraTarget is not { } target) { Fail("the box is not on"); GetTree().Quit(1); return; }
        GetTree().Paused = true;
        Engine.TimeScale = 0;   // the shaders' TIME runs on in a paused tree
        var raise = Vector3.Up * Views[view].Raise;
        cam.GlobalPosition += raise;
        if (!sun.GetBase().IsValid) { Fail("the sun has no light to name to the engine"); GetTree().Quit(1); return; }
        // the square of the eye as it now stands, with its map at once
        f.CoverView(new(cam.GlobalTransform, target + raise, sun.GlobalBasis, cam.Fov, GetViewport().GetVisibleRect().Size.Aspect(), 0));
        center = Get<Vector3>(f, "sunBoxCenter");
        atlas = f.SunBoxAtlas; side = Field.SunMapNow;
        if (atlas == 0) { Fail("the view is too wide for the square"); GetTree().Quit(1); return; }
        if (Field.SunSmallSquare || Settings.ShadowQuality != Ms2.Formats.Options.ShadowOptions.High) fade = Get<Ms2.Formats.World.SunSquare>(f, "sunSquare").Border;
        if (original)
        {
            var at = target + raise; var d = -cam.GlobalBasis.Z;
            var c = Ms2.Formats.World.SunShadowBox.Center(new(at.X, at.Y, at.Z), new(d.X, d.Y, d.Z));
            center = new(c.X, c.Y, c.Z);
            atlas = side = Ms2.Formats.World.SunShadowBox.Atlas;
        }
        half = halfAsked > 0 ? halfAsked : Ms2.Formats.World.SunShadowBox.HalfOf(atlas);
        boxBlur = sun.ShadowBlur * (Ms2.Formats.World.SunShadowBox.HalfOf(atlas) / half);   // the same width in the world on another texel
        swimPixels = stillPixels = outside = leaks = 0; swimMax = 0; shot = 0;
        Use();
    }

    void Box(Vector3 at, bool on, float size, float border)
        => RenderingServer.Singleton.Call(Method, sun.GetBase(), on, at, size, border);

    void Filter(bool box, int quality, int atlas)
    {
        ProjectSettings.SetSetting(BoxFilterKey, box);   // the engine reads it as the quality is set
        RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)quality);
        RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
    }

    void Use()
    {
        wait = Swap;
        sun.ShadowEnabled = shot > 0;
        if (shot is 1 or 2)
        {
            var size = GetViewport().GetVisibleRect().Size;
            float texel = Field.SunShadowTexel(cam.Fov, size.X / size.Y, cam.Near, Math.Min(cam.Far, sun.DirectionalShadowMaxDistance), 4096);
            Box(Vector3.Zero, false, half, 0f);
            Filter(false, shot == 1 ? 5 : 3, 4096);
            sun.ShadowBlur = 3.41f / ((shot == 1 ? 4f : 2f) * texel);
        }
        else if (shot >= 3)
        {
            bool wide = shot >= 4;
            Filter(true, 3, wide ? 2 * side : side);
            sun.ShadowBlur = boxBlur;
            Box(center + SlideStep * Math.Max(shot - Names.Length, 0), true, wide ? 2 * half : half, wide ? 0f : fade);
        }
    }

    void Restore()
    {
        sun.ShadowEnabled = true;
        Filter(true, 3, side);
        sun.ShadowBlur = boxBlur * (half / Ms2.Formats.World.SunShadowBox.HalfOf(atlas));
        Box(center, true, Ms2.Formats.World.SunShadowBox.HalfOf(atlas), Ms2.Formats.World.SunShadowBox.Fade);
    }

    void Take()
    {
        var image = GetViewport().GetTexture().GetImage();
        if (shot < Names.Length) image.SavePng(System.IO.Path.Combine(dir, $"{Views[view].Name}_{Names[shot]}.png"));
        image.Convert(Image.Format.Rgb8);
        width = image.GetWidth(); height = image.GetHeight();
        var data = image.GetData();
        if (shot < Names.Length) { shots[shot] = data; return; }
        if (shot == Names.Length) MeasureFull();
        for (int i = 0; i < width * height; i++)
        {
            int d = (int)Math.Abs(Lum(data, i) - Lum(shots[4], i));
            if (d > 2) { if (shot == Names.Length) stillPixels++; else swimPixels++; }
            if (shot > Names.Length) swimMax = Math.Max(swimMax, d);
        }
    }

    void MeasureFull()
    {
        var depths = new List<float>();
        for (int i = 0; i < width * height; i += 3) if (Depth(shots[1], i) is > 0.05f and var d) depths.Add(d);
        depths.Sort();
        full = depths.Count == 0 ? 0f : depths[(int)(depths.Count * 0.9f)];
        for (int i = 0; i < width * height; i++)
            if (Dark(shots[1], i) && Lit(shots[3], i)) { if (Dark(shots[4], i)) outside++; else if (Lit(shots[4], i)) leaks++; }
    }

    bool Dark(byte[] d, int i) => Depth(d, i) > 0.7f * full;
    bool Lit(byte[] d, int i) => Depth(d, i) < 0.4f * full;

    static float Lum(byte[] d, int i) => 0.2126f * d[i * 3] + 0.7152f * d[i * 3 + 1] + 0.0722f * d[i * 3 + 2];

    float Depth(byte[] d, int i) => Lum(shots[0], i) is > 30f and var l ? 1f - Lum(d, i) / l : 0f;

    void Verdict()
    {
        int count = width * height;
        if (full == 0f) { GD.Print($"sun box shots: {Views[view].Name}: no shadow in the picture, nothing to compare"); return; }
        compared++;
        var line = $"sun box shots: {Views[view].Name} eye {cam.GlobalPosition.DistanceTo(center):F0} from the box centre, map {side};";
        bool bad = false;
        for (int k = 2; k < 4; k++)
        {
            double sum = 0; long edge = 0;
            for (int i = 0; i < count; i++)
                if (Depth(shots[1], i) / full is > 0.15f and < 0.85f) { double e = Lum(shots[k], i) - Lum(shots[1], i); sum += e * e; edge++; }
            int lost = 0, added = 0, blocks = 0;
            for (int y = 0; y + 8 <= height; y += 8)
                for (int x = 0; x + 8 <= width; x += 8, blocks++)
                {
                    float a = 0, b = 0;
                    for (int j = 0; j < 64; j++) { int i = (y + j / 8) * width + x + j % 8; a += Depth(shots[1], i); b += Depth(shots[k], i); }
                    float diff = (b - a) / (64f * full);
                    if (diff < -0.4f) lost++; else if (diff > 0.4f) added++;
                }
            line += $" {Names[k]}: edge pixels {edge} rms {Math.Sqrt(sum / Math.Max(edge, 1)):F2}, blocks lost {lost} added {added} of {blocks};";
            if (k == 3) bad = lost > MaxLost * blocks || added > MaxAdded * blocks;
        }
        double swim = (double)swimPixels / (Slides - 1) / count;
        long cut = 0;
        for (int i = 0; i < count; i++) if (Math.Abs(Lum(shots[3], i) - Lum(shots[4], i)) > 2) cut++;
        line += $" box against wide: {(double)cut / count:P3} differ; wide box moves: {swim:P3} of the pixels change, by {swimMax} at most (it stays: {(double)stillPixels / count:P3}), outside the box {(double)outside / count:P2}, leaks {(double)leaks / count:P3}";
        bad |= swim > MaxSwim;
        if (bad) failed = true;
        GD.Print(line + (bad ? " FAIL" : ""));
    }
}

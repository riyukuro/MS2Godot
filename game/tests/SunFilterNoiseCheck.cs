using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_filter_noise.tscn) of the grain in the sun shadow's soft edge, still and with a moving camera. The
/// engine's soft filter reads a turned disk of a few samples per pixel, so its edge holds noise that stands on the screen while the
/// ground moves under it. It opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z --dir SHOTDIR [--view DIST [--pitch DEG]]),
/// pauses the tree and moves the camera sideways in <see cref="Steps"/> steps; at each it draws every filter of <see cref="Filters"/>
/// at the same width in the world, the finest one as the reference, and once no sun shadow. Counted are the pixels of the edge (15 %
/// to 85 % of the reference's shadow): how far each filter is from the reference there, in steps of 8 bit colour.
/// Prints a line per filter; FAIL when the filter the project uses is off by more than <see cref="MaxRms"/> on average.
/// Files: noise_NAME_STEP.png for the first two steps. Quits with 0, 1 when it fails, 2 when the field does not load.
/// </summary>
public partial class SunFilterNoiseCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 120, Swap = 4, Steps = 8;
    const float StepUnits = 1.37f, MaxRms = 6f;
    // the engine's quality and its radius factor (RendererSceneRenderRD::directional_soft_shadow_filter_set_quality)
    static readonly (string Name, int Quality, float Radius)[] Filters =
        { ("finest", 5, 4f), ("16_samples", 4, 3f), ("8_samples", 3, 2f), ("4_samples", 2, 2f), ("no_shadow", -1, 0f) };

    string dir = "";
    float view = -1, blur, radius;
    float? pitch;
    int frames, wait = -1, step, filter, quality;
    Camera3D cam;
    DirectionalLight3D sun;
    Vector3 eye;
    readonly Image[] shots = new Image[Filters.Length];
    readonly double[] sum = new double[Filters.Length];
    readonly List<float>[] errors = Filters.Select(_ => new List<float>()).ToArray();
    long pixels;
    float full;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--view") view = float.Parse(args[i + 1], CultureInfo.InvariantCulture);
            if (args[i] == "--pitch") pitch = float.Parse(args[i + 1], CultureInfo.InvariantCulture);
        }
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

    public override void _Process(double delta)
    {
        frames++;
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field f)
            {
                if (view > 0) f.SetCameraView(view, pitch, null);
                wait = Settle;
            }
            else if (frames > LoadFrames) { GD.Print("sun filter noise: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        if (sun == null)
        {
            cam = GetViewport().GetCamera3D();
            sun = GetTree().CurrentScene.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>().FirstOrDefault(l => l.ShadowEnabled);
            if (cam == null || sun == null) { GD.Print("sun filter noise: FAIL no camera or shadowed sun"); GetTree().Quit(1); return; }
            quality = (int)ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/soft_shadow_filter_quality", 2);
            radius = Filters.First(x => x.Quality == quality).Radius;
            blur = sun.ShadowBlur; eye = cam.GlobalPosition;
            GetTree().Paused = true;
            Use();
            return;
        }
        shots[filter] = GetViewport().GetTexture().GetImage();
        if (step < 2) shots[filter].SavePng(System.IO.Path.Combine(dir, $"noise_{Filters[filter].Name}_{step}.png"));
        if (++filter == Filters.Length) { filter = 0; Count(); if (++step == Steps) { Verdict(); return; } }
        Use();
    }

    void Use()
    {
        var (_, q, r) = Filters[filter];
        cam.GlobalPosition = eye + cam.GlobalTransform.Basis.X * (step * StepUnits);
        sun.ShadowEnabled = q >= 0;
        if (q >= 0)
        {
            RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)q);
            sun.ShadowBlur = blur * radius / r;
        }
        wait = Swap;
    }

    static float Lum(Color c) => 255f * (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B);

    void Count()
    {
        int w = shots[0].GetWidth(), h = shots[0].GetHeight(), lit = Filters.Length - 1;
        if (full == 0)
        {
            // how dark the full shadow is: the deepest percent of the shadowed pixels
            var depths = new List<float>();
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                    if (Lum(shots[lit].GetPixel(x, y)) is > 30f and var l && 1f - Lum(shots[0].GetPixel(x, y)) / l is > 0.05f and var d) depths.Add(d);
            if (depths.Count == 0) return;
            depths.Sort();
            full = depths[(int)(depths.Count * 0.9f)];
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float l = Lum(shots[lit].GetPixel(x, y)), r = Lum(shots[0].GetPixel(x, y));
                float depth = l > 30f ? (1f - r / l) / full : 0f;
                if (depth < 0.15f || depth > 0.85f) continue;
                pixels++;
                for (int i = 1; i < lit; i++)
                {
                    float e = Lum(shots[i].GetPixel(x, y)) - r;
                    sum[i] += e * e;
                    errors[i].Add(Math.Abs(e));
                }
            }
    }

    void Verdict()
    {
        bool ok = pixels > 2000;
        if (!ok) GD.Print($"sun filter noise: FAIL only {pixels} pixels of shadow edge in the picture");
        else for (int i = 1; i < Filters.Length - 1; i++)
        {
            errors[i].Sort();
            float At(double p) => errors[i][(int)(p * (errors[i].Count - 1))];
            double rms = Math.Sqrt(sum[i] / pixels);
            bool own = Filters[i].Quality == quality, bad = own && rms > MaxRms;
            GD.Print($"sun filter noise: {Filters[i].Name} edge pixels {pixels / Steps} rms {rms:F2} p95 {At(.95):F1} p99 {At(.99):F1} max {At(1):F1}{(own ? " (the project's)" : "")}{(bad ? " FAIL" : "")}");
            ok &= !bad;
        }
        GetTree().Quit(ok ? 0 : 1);
    }
}

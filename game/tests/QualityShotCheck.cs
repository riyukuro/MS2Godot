using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Drawn check (res://tests/quality_shot.tscn, needs a display) for the render quality settings: it opens field.tscn,
/// waits for the load, applies the game's startup render settings (RendererSettings.ApplyAtStartup: the options file's
/// multisampling, the settings file's anisotropic filtering and screen-space antialiasing), holds the scene still (the tree paused) and then, for each step, sets the root viewport's
/// antialiasing, anisotropic filtering, mipmap bias and soft shadow filter, measures the root viewport's GPU render time
/// over <see cref="Timed"/> frames (vsync off) and saves the frame as &lt;dir&gt;/&lt;step&gt;.png. Every step starts from the
/// field's own settings, so a step names only what it changes.
/// Args after `--`: the field's own (--field XBLOCK --spawn x,y,z --no-npcs), --view DIST --pitch DEG --turn DEG for the
/// camera, --dir SHOTDIR (user://quality_shot by default), --want-ssaa NAME and --want-af N (what the run set through
/// the settings: the startup must have put exactly these on the root viewport, named as the aa and af step keys), --timed N, and --steps "name:key=value,key=value;name2:..." with keys aa (off, fxaa, smaa,
/// msaa2, msaa4, msaa8, taa), af (0 off, 2, 4, 8, 16), bias (the mipmap bias), shadowq (0 hard .. 5 soft ultra)
/// refuse (the shaders with this in their name, as if the graphics driver had refused them: they draw with their stand-in)
/// and kept (1: also saves the picture kept for the loading screen, KeptFrame.OfField, as &lt;step&gt;-kept.png, and the one a second
/// view draws, CharacterListScene.CaptureField, as &lt;step&gt;-view.png, with the video memory each took on top while it was made).
/// Quits with 0 after the last step; 1 when the startup did not set the settings file's screen-space antialiasing and
/// anisotropic filtering on the root viewport, or not the --want-ssaa / --want-af values; 2 when the field does not load in time.
/// </summary>
public partial class QualityShotCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 40;
    int timedFrames = 300;
    int frames, loadedAt = -1, step, wait;
    readonly List<double> gpu = new();
    string dir = "user://quality_shot";
    string wantSsaa, wantAf;
    float view, pitch = float.NaN, turn = float.NaN;
    readonly List<(string Name, Dictionary<string, string> Set)> steps = new();
    (Viewport.Msaa Msaa, Viewport.ScreenSpaceAAEnum Ssaa, bool Taa, Viewport.AnisotropicFiltering Af, float Bias) start;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("quality shot: FAIL needs a display");
            GetTree().Quit(2);
            return;
        }
        var args = OS.GetCmdlineUserArgs();
        var c = CultureInfo.InvariantCulture;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--timed") timedFrames = int.Parse(args[i + 1], c);
            if (args[i] == "--view") view = float.Parse(args[i + 1], c);
            if (args[i] == "--pitch") pitch = float.Parse(args[i + 1], c);
            if (args[i] == "--turn") turn = float.Parse(args[i + 1], c);
            if (args[i] == "--want-ssaa") wantSsaa = args[i + 1];
            if (args[i] == "--want-af") wantAf = args[i + 1];
            if (args[i] == "--steps")
                foreach (var s in args[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = s.Split(':', 2);
                    var set = new Dictionary<string, string>();
                    if (parts.Length > 1)
                        foreach (var kv in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
                        {
                            var p = kv.Split('=', 2);
                            set[p[0].Trim()] = p.Length > 1 ? p[1].Trim() : "";
                        }
                    steps.Add((parts[0].Trim(), set));
                }
        }
        if (steps.Count == 0) steps.Add(("base", new Dictionary<string, string>()));
        dir = ProjectSettings.GlobalizePath(dir);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    void Apply(Window root, Dictionary<string, string> set)
    {
        var c = CultureInfo.InvariantCulture;
        root.Msaa3D = start.Msaa;
        root.ScreenSpaceAA = start.Ssaa;
        root.UseTaa = start.Taa;
        root.AnisotropicFilteringLevel = start.Af;
        root.TextureMipmapBias = start.Bias;
        RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)(int)ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/soft_shadow_filter_quality"));
        RenderingServer.PositionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)(int)ProjectSettings.GetSetting("rendering/lights_and_shadows/positional_shadow/soft_shadow_filter_quality"));
        foreach (var (k, v) in set)
            switch (k)
            {
                case "aa":
                    root.Msaa3D = v switch { "msaa2" => Viewport.Msaa.Msaa2X, "msaa4" => Viewport.Msaa.Msaa4X, "msaa8" => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled };
                    root.ScreenSpaceAA = ScreenAaOf(v);
                    root.UseTaa = v == "taa";
                    break;
                case "af":
                    root.AnisotropicFilteringLevel = AnisotropicOf(v);
                    break;
                case "bias": root.TextureMipmapBias = float.Parse(v, c); break;
                case "kept": keep = v == "1"; break;
                case "refuse": GD.Print($"quality shot: refused {ShaderStandIn.Refuse(v)} shaders"); wait = 3 * Settle; break;
                case "shadowq":
                    RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)int.Parse(v, c));
                    RenderingServer.PositionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)int.Parse(v, c));
                    break;
            }
    }

    static Viewport.ScreenSpaceAAEnum ScreenAaOf(string v) =>
        v switch { "fxaa" => Viewport.ScreenSpaceAAEnum.Fxaa, "smaa" => Viewport.ScreenSpaceAAEnum.Smaa, _ => Viewport.ScreenSpaceAAEnum.Disabled };

    static Viewport.AnisotropicFiltering AnisotropicOf(string v) => v switch
    {
        "2" => Viewport.AnisotropicFiltering.Anisotropy2X, "4" => Viewport.AnisotropicFiltering.Anisotropy4X,
        "8" => Viewport.AnisotropicFiltering.Anisotropy8X, "16" => Viewport.AnisotropicFiltering.Anisotropy16X,
        _ => Viewport.AnisotropicFiltering.Disabled,
    };

    bool keep;

    /// <summary>The step's kept picture and the second view's; the steps go on after them.</summary>
    async System.Threading.Tasks.Task SaveKept(string name)
    {
        static double Mb() => RenderingServer.GetRenderingDevice().GetMemoryUsage(RenderingDevice.MemoryType.Total) / 1048576.0;   // now, not the last frame's count
        double before = Mb(), most = before;
        void Watch() => most = Math.Max(most, Mb());
        GetTree().ProcessFrame += Watch;
        using (var view = await CharacterListScene.CaptureField(this)) view?.SavePng(System.IO.Path.Combine(dir, $"{name}-view.png"));
        double viewMb = most - before;
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        before = most = Mb();
        var kept = await KeptFrame.OfField(this);
        Watch();
        double keptMb = most - before;
        GetTree().ProcessFrame -= Watch;
        using (var image = kept?.GetImage()) image?.SavePng(System.IO.Path.Combine(dir, $"{name}-kept.png"));
        KeptFrame.Drop(kept);
        GD.Print($"quality shot {name}: video memory on top: second view {viewMb:F1} MB, kept picture {keptMb:F1} MB");
    }

    /// <summary>True while <see cref="SaveKept"/> runs.</summary>
    bool saving;

    public override async void _Process(double delta)
    {
        if (saving) return;
        frames++;
        var root = GetTree().Root;
        if (loadedAt < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field f)
            {
                loadedAt = frames;
                if (view > 0 || !float.IsNaN(turn)) f.SetCameraView(view, float.IsNaN(pitch) ? null : pitch, float.IsNaN(turn) ? null : turn);
                RendererSettings.ApplyAtStartup();   // the game's startup render settings: the options file's, then the settings file's
                start = (root.Msaa3D, root.ScreenSpaceAA, root.UseTaa, root.AnisotropicFilteringLevel, root.TextureMipmapBias);
                GD.Print($"quality shot: {RenderProbe.Device()}, window {root.Size}, field settings msaa {start.Msaa} ssaa {start.Ssaa} taa {start.Taa} af {start.Af} bias {start.Bias}");
                if (start.Ssaa != Settings.ScreenAa || start.Af != Settings.Anisotropic)
                {
                    GD.Print($"quality shot: FAIL the startup left ssaa {start.Ssaa} af {start.Af}, the settings ask {Settings.ScreenAa} {Settings.Anisotropic}");
                    GetTree().Quit(1);
                    return;
                }
                if ((wantSsaa != null && start.Ssaa != ScreenAaOf(wantSsaa)) || (wantAf != null && start.Af != AnisotropicOf(wantAf)))
                {
                    GD.Print($"quality shot: FAIL the run asked ssaa {wantSsaa ?? "(any)"} af {wantAf ?? "(any)"} but the root has ssaa {start.Ssaa} af {start.Af}");
                    GetTree().Quit(1);
                    return;
                }
                RenderingServer.ViewportSetMeasureRenderTime(root.GetViewportRid(), true);
                wait = 240;   // the camera settles on its view before the tree stops
            }
            else if (frames > LoadFrames) { GD.Print("quality shot: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        if (!GetTree().Paused)
        {
            GetTree().Paused = true;
            Apply(root, steps[0].Set);
            wait = Settle;
            return;
        }
        if (gpu.Count < timedFrames)
        {
            gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(root.GetViewportRid()));
            return;
        }
        var (name, set) = steps[step];
        using (var image = root.GetTexture().GetImage())
            image.SavePng(System.IO.Path.Combine(dir, $"{name}.png"));
        var sorted = gpu.OrderBy(x => x).ToArray();
        GD.Print($"quality shot {name} [{string.Join(",", set.Select(kv => kv.Key + "=" + kv.Value))}]: gpu ms min {sorted[0]:F3} p10 {sorted[sorted.Length / 10]:F3} median {sorted[sorted.Length / 2]:F3} " +
                 $"mean {gpu.Average():F3} p90 {sorted[sorted.Length * 9 / 10]:F3} over {gpu.Count} frames; " +
                 $"msaa {root.Msaa3D} ssaa {root.ScreenSpaceAA} taa {root.UseTaa} af {root.AnisotropicFilteringLevel} bias {root.TextureMipmapBias}");
        gpu.Clear();
        if (keep)
        {
            saving = true;
            await SaveKept(name);
            keep = saving = false;
        }
        if (++step == steps.Count)
        {
            GD.Print("quality shot: ok");
            GetTree().Quit(0);
            return;
        }
        Apply(root, steps[step].Set);
        wait = Settle;
    }
}

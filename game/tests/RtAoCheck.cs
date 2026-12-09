using System;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/rt_ao.tscn) for the ray traced ambient occlusion option. It opens field.tscn (args after `--`:
/// --field XBLOCK --dir SHOTDIR --label NAME --ao on|off [--sun on|off] [--still] [--settle FRAMES] [--min-capsules N] [--ref PNG] [--dark x,y,w,h --open x,y,w,h];
/// --ao sets the option for the field and --sun the ray traced sun shadow's, over the user's settings), waits for the
/// load and the same fixed settle as res://tests/rt_shadow.tscn (or --settle frames), and saves NAME.png. Run with --fixed-fps so two runs draw
/// the same frames; with --still the settle counts only frames the camera has not moved in (its zoom-in after the load
/// done), so two runs without --fixed-fps shoot the same view.
/// Off (the option off): no occlusion object may exist (RtAmbientOcclusion.Current null, no RtAoPass on the camera), and with the ray traced sun shadow off too no top-level structure lives; with --ref (a shot of the
/// same field and frame taken before the option existed) the shot must equal it byte for byte.
/// On: the pass runs and has drawn; its occlusion texture is saved as NAME_ao.png. With --ref (the off run's
/// shot) and two screen boxes: the --dark box (a corner, the ground under a prop) must be darker than in the off shot, the
/// --open box (open ground) unchanged, and the occlusion there 1. It then waits for the pass's timed frames and prints the
/// per-frame GPU times. With --min-capsules (a run with npcs) at least N characters must have a capsule. A device without ray queries skips the on run. Quits with 0, 1 when a check fails, or 2 when the
/// field does not load in time.
/// </summary>
public partial class RtAoCheck : Node
{
    // the default settle matches RtShadowCheck so an off shot here equals one of rt_shadow.tscn at the base commit
    const int LoadFrames = 60 * 300, TimedWait = 300;
    int settle = 30;   // frames after the load (--settle)
    int minCapsules;   // --min-capsules
    // the dark box: mean luminance at most this share of the off shot's; the open box: within this of it
    const float DarkAtMost = 0.97f, OpenWithin = 0.005f, OpenAo = 0.99f;
    int frames, wait = -1, timedWait = -1;
    bool aoOn, still, ok = true;
    Transform3D lastView;
    string dir = "", label = "ao", refPath = "";
    Rect2I? dark, open;
    Image shot;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        foreach (var a in args)
            if (a == "--still") still = true;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
            if (args[i] == "--ao") aoOn = args[i + 1] == "on";
            if (args[i] == "--ref") refPath = args[i + 1];
            if (args[i] == "--dark") dark = Box(args[i + 1]);
            if (args[i] == "--open") open = Box(args[i + 1]);
            if (args[i] == "--settle") settle = int.Parse(args[i + 1]);
            if (args[i] == "--min-capsules") minCapsules = int.Parse(args[i + 1]);
            if (args[i] == "--sun") Settings.RtShadows = args[i + 1] == "on";
        }
        // the option for the field about to load, whatever the user's settings say
        Settings.RtAo = aoOn;
        DirAccess.MakeDirRecursiveAbsolute(dir);
        CallDeferred(MethodName.Move);
    }

    static Rect2I? Box(string s)
    {
        var p = s.Split(',');
        if (p.Length != 4) return null;
        return new Rect2I(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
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
        if (timedWait >= 0)
        {
            if (--timedWait > 0) return;
            Times();
            return;
        }
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field) wait = settle;
            else if (frames > LoadFrames) { GD.Print("rt ao check: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (wait == 0) return;   // waiting for the occlusion readback
        if (still && GetViewport().GetCamera3D() is { } cam)
        {
            var view = cam.GlobalTransform;
            bool moved = !view.IsEqualApprox(lastView);
            lastView = view;
            if (moved && frames <= LoadFrames) { wait = settle; return; }
        }
        if (--wait > 0) return;
        string path = System.IO.Path.Combine(dir, label + ".png");
        shot = GetViewport().GetTexture().GetImage();
        shot.SavePng(path);
        GD.Print($"rt ao check: shot {path}");
        int passes = 0;
        if (GetViewport().GetCamera3D()?.Compositor is { } comp)
            foreach (var e in comp.CompositorEffects)
                if (e is RtAoPass) passes++;
        if (!aoOn)
        {
            GD.Print($"rt ao check: off: occlusion {(RtAmbientOcclusion.Current != null ? "present" : "absent")}, {passes} occlusion passes on the camera, structures live {RtStructure.Live}, ray traced sun shadow {(RtSunShadow.Current != null ? "on" : "off")}");
            if (RtAmbientOcclusion.Current != null || passes != 0) Fail("the option is off but an occlusion object runs");
            if (RtSunShadow.Current == null && RtStructure.Live != 0) Fail("no ray traced option runs but a structure lives");
            if (refPath != "") Same(refPath);
            Done();
            return;
        }
        if (RtAmbientOcclusion.Current == null && !RtSunShadow.DeviceHasRayQuery()) { GD.Print("rt ao check: SKIP the device has no ray queries"); Done(); return; }
        if (RtAmbientOcclusion.Current is not { } ao) { Fail("the option is on but no occlusion runs"); Done(); return; }
        GD.Print($"rt ao check: on: {passes} occlusion passes on the camera, {ao.Pass.Frames} frames drawn, shaders {(ao.Shown ? "take it" : "do not take it")}, {RtAmbientOcclusion.BodyCount} characters, {ao.Capsules} capsules");
        if (passes != 1 || ao.Pass.Frames == 0 || !ao.Shown) Fail("the pass is not on the camera or has not drawn");
        if (ao.Capsules < minCapsules) Fail($"{ao.Capsules} character capsules, at least {minCapsules} wanted");
        ao.Pass.ReadOcclusion(Judge);
    }

    void Fail(string why)
    {
        GD.Print("rt ao check: FAIL " + why);
        ok = false;
    }

    void Done()
    {
        GD.Print(ok ? "rt ao check: OK" : "rt ao check: FAIL");
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>The shot against <paramref name="path"/>, byte for byte; the differing pixels are counted when not.</summary>
    void Same(string path)
    {
        var other = Image.LoadFromFile(path);
        if (other == null || other.GetSize() != shot.GetSize()) { Fail($"the reference {path} is missing or another size"); return; }
        other.Convert(shot.GetFormat());
        byte[] a = shot.GetData(), b = other.GetData();
        int differ = 0;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) differ++;
        GD.Print($"rt ao check: against {path}: {differ} differing bytes of {a.Length}");
        if (differ != 0) Fail("the off shot differs from the reference");
    }

    static float Lum(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    static double Mean(Image img, Rect2I box)
    {
        double s = 0;
        for (int y = box.Position.Y; y < box.End.Y; y++)
            for (int x = box.Position.X; x < box.End.X; x++)
                s += Lum(img.GetPixel(x, y));
        return s / Math.Max(1, box.Area);
    }

    static double MeanAo(byte[] ao, Vector2I size, Rect2I box)
    {
        double s = 0;
        for (int y = box.Position.Y; y < box.End.Y; y++)
            for (int x = box.Position.X; x < box.End.X; x++)
                s += ao[y * size.X + x] / 255.0;
        return s / Math.Max(1, box.Area);
    }

    void Judge(byte[] ao, Vector2I size)
    {
        if (ao == null) { Fail("no occlusion readback"); Done(); return; }
        // the texture is screen sized (RtStructure.ScreenSize): only the view's corner is written and read by field_lit
        var view = shot.GetSize();
        if (size.X < view.X || size.Y < view.Y) { Fail($"the occlusion {size} is smaller than the view {view}"); Done(); return; }
        var aoPath = System.IO.Path.Combine(dir, label + "_ao.png");
        Image.CreateFromData(size.X, size.Y, false, Image.Format.R8, ao).GetRegion(new Rect2I(Vector2I.Zero, view)).SavePng(aoPath);
        int below = 0, hard = 0, all = view.X * view.Y;
        for (int y = 0; y < view.Y; y++)
            for (int x = 0; x < view.X; x++)
            {
                byte v = ao[y * size.X + x];
                if (v < 243) below++;   // under 0.95
                if (v < 128) hard++;
            }
        GD.Print($"rt ao check: occlusion {view} of {size} saved {aoPath}: {100.0 * below / all:F1}% of the pixels under 0.95, {100.0 * hard / all:F2}% under 0.5");
        if (below == 0) Fail("nothing is occluded");
        if (below > all / 2) Fail("over half the screen is occluded");
        if (refPath != "" && dark is { } d && open is { } o)
        {
            var off = Image.LoadFromFile(refPath);
            var whole = new Rect2I(Vector2I.Zero, shot.GetSize());
            if (off == null || off.GetSize() != shot.GetSize() || !whole.Encloses(d) || !whole.Encloses(o))
                Fail($"the off shot {refPath} is missing or another size, or a box is off screen");
            else
            {
                double dOn = Mean(shot, d), dOff = Mean(off, d), oOn = Mean(shot, o), oOff = Mean(off, o);
                double dAo = MeanAo(ao, size, d), oAo = MeanAo(ao, size, o);
                GD.Print($"rt ao check: dark box {d}: luminance {dOn:F4} on, {dOff:F4} off ({dOn / dOff:F3}), occlusion {dAo:F3}");
                GD.Print($"rt ao check: open box {o}: luminance {oOn:F4} on, {oOff:F4} off ({oOn / oOff:F4}), occlusion {oAo:F3}");
                if (!(dOn <= DarkAtMost * dOff)) Fail("the dark box is not darker");
                if (!(Math.Abs(oOn - oOff) <= OpenWithin * oOff)) Fail("the open box changed");
                if (!(oAo >= OpenAo)) Fail("the open box is occluded");
            }
        }
        else GD.Print("rt ao check: no --ref and boxes, the boxes are not judged");
        timedWait = TimedWait;
    }

    void Times()
    {
        var pass = RtAmbientOcclusion.Current?.Pass;
        if (pass != null)
        {
            int n = Math.Max(1, pass.PassFrames);
            GD.Print($"rt ao check: per frame gpu: trace + temporal {pass.TraceGpuMs / n:F3} ms, resolve {pass.ResolveGpuMs / n:F3} ms over {pass.PassFrames} frames");
        }
        if (RtSunShadow.Current?.Pass is { } sun)
            GD.Print($"rt ao check: per frame gpu: sun visibility pass {(sun.PassFrames > 0 ? sun.PassGpuMs / sun.PassFrames : 0):F3} ms over {sun.PassFrames} frames");
        Done();
    }
}

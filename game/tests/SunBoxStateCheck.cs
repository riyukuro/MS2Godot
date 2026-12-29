using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Options;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_box_state.tscn) of when the sun's map is held to the client's square (Field.PlaceSunBox, engine
/// patches 0110 and 0111). It opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z) and goes through the cameras, each for
/// some frames: the follow camera (square, 2048 map or larger where the view shows more), a later time of day (the square still lies 45 degrees round from the
/// light entity's own axes), a lock camera (the fit, 4096 map) and back, the home camera (square), the free camera (fit), the widest zoom range at its
/// farthest zoom (fit) and back, a larger view distance (either) and back, a view turned round on a card that keeps the small square and on one that does not, the shadows off and on, the follow camera again, then the shadow quality Medium (the same on maps of half the side), set while the shadows are off in the
/// free camera, and Low, whose one square stays in every camera, and last a lobby scene, which has no
/// target: its fit gets the 4096 map back. The filter's width is a number in every step. Prints each step with how long its longest frame was; quits with 0, 1 when a step
/// fails, 2 when the field does not load. An engine without the box: "skipped", 0.
/// </summary>
public partial class SunBoxStateCheck : Node
{
    /// <summary>A lobby scene with nothing in it but a sun and a camera.</summary>
    partial class Lobby : LobbyFieldScene { public override void _Ready() { } }

    const int LoadFrames = 60 * 300;
    const double StepSeconds = 2.5;   // longer than a larger map is kept (SunShadowBox.SmallerAfterMs)
    int frames, step = -1;
    double left = 3, longest;
    bool failed;
    readonly List<(string Name, Action Do, bool? Square, bool Turned)> steps = new();
    Lobby lobby;

    static System.Reflection.FieldInfo Member(string name) => typeof(Field).GetField(name, System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (!RenderingServer.Singleton.HasMethod("light_directional_set_shadow_fixed_box"))
        {
            GD.Print("sun box state: skipped, this engine cannot hold the sun's map to a box");
            GetTree().Quit(0);
            return;
        }
        Settings.DayNight = true;   // the field reads it as it loads
        GameOptions.Current.GraphicOption.ShadowLevel = 3;
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    void Steps(Field f)
    {
        float zoom = f.CameraDistance;
        int range = Settings.CameraZoomMax, distance = Settings.ViewDistance, lens = Settings.CameraFovOffset;
        void Add(string name, bool? square, Action act, bool turned = true) => steps.Add((name, act, square, turned));
        Add("follow", true, () => { });
        Add("evening", true, () => f.ForceDayNightTime(0.7));
        Add("lock", false, () => { f.TriggerCamera.SetSetting(f.TriggerCamera.Current); f.TriggerCamera.SetMode(World.TriggerCamera.Lock, false); });
        Add("follow again", true, () => f.TriggerCamera.SetMode(World.TriggerCamera.Target, false));
        Add("free", false, () => f.SetFreeCamera(true));
        Add("after free", true, () => f.SetFreeCamera(false));
        Add("wide zoom and lens", false, () => { Settings.CameraZoomMax = 250; Settings.CameraFovOffset = 100; f.ApplyExperimentalCamera(); f.SetCameraView(9999, null, 0); });
        Add("own zoom", true, () => { Settings.CameraZoomMax = range; Settings.CameraFovOffset = lens; f.ApplyExperimentalCamera(); f.SetCameraView(zoom, null, 0); });
        Add("view distance", null, () => { Settings.ViewDistance = 200; f.ApplyViewDistance(); });
        Add("own view distance", true, () => { Settings.ViewDistance = distance; f.ApplyViewDistance(); });
        Add("small card turned", true, () => { Field.SunSmallSquare = true; f.SetCameraView(9999, null, 180); });
        Add("larger card turned", true, () => { Field.SunSmallSquare = false; f.SetCameraView(9999, null, 0.5f); });
        Add("shadows off and on", true, () => { f.ApplyShadowLevel(0); f.ApplyShadowLevel(3); });
        Add("home", true, () => f.ApplyHomeCamera(new(0, -1, 1), new(0, 0, 1)));
        Add("follow after home", true, () => f.ResetTriggerCamera(0));
        void Quality(int quality) { Settings.ShadowQuality = quality; f.ApplyShadowQuality(); }
        void Lock() { f.TriggerCamera.SetSetting(f.TriggerCamera.Current); f.TriggerCamera.SetMode(World.TriggerCamera.Lock, false); }
        Add("medium", true, () => Quality(ShadowOptions.Medium));
        Add("medium lock", false, Lock);
        Add("medium follow", true, () => f.TriggerCamera.SetMode(World.TriggerCamera.Target, false));
        Add("high again", true, () => Quality(ShadowOptions.High));
        // medium's fitted map is as large as high's square: the square must go all the same
        Add("no shadows", null, () => f.ApplyShadowLevel(0));
        Add("no shadows, free", null, () => f.SetFreeCamera(true));
        Add("shadows on at medium, free", false, () => { Quality(ShadowOptions.Medium); f.ApplyShadowLevel(3); });
        Add("low, free", true, () => Quality(ShadowOptions.Low));
        Add("low follow", true, () => f.SetFreeCamera(false));
        Add("low lock", true, Lock);
        Add("low follow again", true, () => f.TriggerCamera.SetMode(World.TriggerCamera.Target, false));
        Add("low wide zoom and lens", true, () => { Settings.CameraZoomMax = 250; Settings.CameraFovOffset = 100; f.ApplyExperimentalCamera(); f.SetCameraView(9999, null, 0); });
        Add("low own zoom", true, () => { Settings.CameraZoomMax = range; Settings.CameraFovOffset = lens; f.ApplyExperimentalCamera(); f.SetCameraView(zoom, null, 0); });
        Add("high at last", true, () => Quality(ShadowOptions.High));
        Add("lobby", false, () => { f.ProcessMode = ProcessModeEnum.Disabled; AddLobby(); });
    }

    void AddLobby()
    {
        lobby = new Lobby();
        var sun = new DirectionalLight3D { ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal };
        var cam = new Camera3D();
        lobby.AddChild(sun); lobby.AddChild(cam);
        Member("sunLight").SetValue(lobby, sun);
        Member("camera").SetValue(lobby, cam);
        AddChild(lobby);
    }

    public override void _Process(double delta)
    {
        frames++;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete)
        {
            if (frames > LoadFrames) { GD.Print("sun box state: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        longest = Math.Max(longest, delta);
        if ((left -= Math.Min(delta, 0.05)) > 0) return;
        if (step >= 0) Look(steps[step].Name, lobby ?? f, steps[step].Square, steps[step].Turned);
        else Steps(f);
        if (++step == steps.Count)
        {
            GD.Print(failed ? "sun box state: FAIL" : "sun box state: ok");
            GetTree().Quit(failed ? 1 : 0);
            return;
        }
        longest = 0;
        left = StepSeconds;
        steps[step].Do();
    }

    /// <summary>The map is the one of the square, or of the fit, at the quality set.</summary>
    static bool MapFits(string name, Field f, int map)
    {
        int full = f.SunBoxOn ? f.SunBoxAtlas : 4096;
        return Settings.ShadowQuality switch
        {
            ShadowOptions.Low => map == (f.SunBoxOn ? 512 : 1024),
            ShadowOptions.Medium => map == full / 2,
            _ => map == full && (!f.SunBoxOn || (name == "small card turned" ? map == 2048 : map is 2048 or 4096)),
        };
    }

    void Look(string name, Field f, bool? square, bool turned)
    {
        var sun = (DirectionalLight3D)Member("sunLight").GetValue(f);
        int atlas = (int)Member("sunAtlasSet").GetValue(null);
        // how far the map's side is turned from the light entity's own side axis
        var b = sun.GlobalBasis;
        var across = b.Z.Cross(Member("sunUp")?.GetValue(f) is Vector3 up ? up : Vector3.Up);
        float turn = across.LengthSquared() < 1e-4f ? 45 : Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(Mathf.Abs(across.Normalized().Dot(b.X)), 0, 1)));
        bool ok = (square ?? f.SunBoxOn) == f.SunBoxOn && MapFits(name, f, atlas) && float.IsFinite(sun.ShadowBlur) && sun.ShadowBlur > 0 && (!turned || f == lobby || Mathf.Abs(turn - 45) < 1);
        if (!ok) failed = true;
        GD.Print($"sun box state: {name}: square {f.SunBoxOn} (wanted {square}), map {atlas}, turned {turn:F1}, blur {sun.ShadowBlur:F2}, longest frame {longest * 1000:F1} ms{(ok ? "" : " FAIL")}");
    }
}

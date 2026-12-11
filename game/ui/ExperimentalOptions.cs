using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Ui;

/// <summary>
/// The Experimental options page's store (<see cref="ExperimentalOptionPage"/>): the [render] keys of the game's own
/// settings (<see cref="Settings"/>), never the client's option file. A value the environment or res://local.cfg sets
/// wins over user://settings.cfg (Settings reads them in that order), so its row is greyed with the reason; so is a
/// ray tracing row on a GPU that cannot run it. OK writes only the changed keys to user://settings.cfg and puts them in
/// force through Settings' setters: the fields read them as they load. Path tracing is for the next start only: the
/// value goes into the startup file when the options save (StartupDisplay) and the running game keeps the state it
/// started with (Settings.PathTracingNextStart).
/// </summary>
public sealed class ExperimentalOptions : IExperimentalStore
{
    /// <summary>The GPU can run the path tracer: ray tracing pipelines and ray queries on an NVIDIA GPU (the test
    /// PathTracer makes, with the engine switch taken as on).</summary>
    public Func<bool> PathTracingDevice = PathTracingDeviceOk;
    /// <summary>The GPU has ray queries (the RT shadow and AO passes' test).</summary>
    public Func<bool> RayQueryDevice = RtSunShadow.DeviceHasRayQuery;

    // a method, not a lambda in the field's initializer: the lambda's compiler-made class was compiled when the
    // dialog first opened and made this store, before the probe is ever asked
    static bool PathTracingDeviceOk() =>
        PtGate.Refusal(true, () => PathTracer.DeviceOk, RenderingServer.GetVideoAdapterVendor) == null;

    static string Env(string key) => key switch
    {
        "day_night" => "MS2_DAY_NIGHT",
        "path_tracing" => "MS2_PATH_TRACING",
        "rt_shadows" => "MS2_RT_SHADOWS",
        "rt_ao" => "MS2_RT_AO",
        _ => throw new ArgumentException("no experimental option " + key),
    };

    public bool Get(string key) => key switch
    {
        "day_night" => Settings.DayNight,
        "path_tracing" => Settings.PathTracingNextStart,   // the stored value; the run keeps the one it started with
        "rt_shadows" => Settings.RtShadows,
        "rt_ao" => Settings.RtAo,
        _ => throw new ArgumentException("no experimental option " + key),
    };

    void Set(string key, bool on)
    {
        switch (key)
        {
            case "day_night": Settings.DayNight = on; break;
            case "path_tracing": Settings.PathTracingNextStart = on; break;   // next start only (Settings.PathTracingNextStart)
            case "rt_shadows": Settings.RtShadows = on; break;
            case "rt_ao": Settings.RtAo = on; break;
        }
    }

    public string Lock(string key)
    {
        string env = Env(key);
        switch (Settings.SourceOf(env, "render", key))
        {
            case Settings.Source.Environment: return $"Set by the environment ({env}).";
            case Settings.Source.LocalCfg: return "Set in local.cfg.";
        }
        return key switch
        {
            "path_tracing" when !PathTracingDevice() => "Needs an NVIDIA GPU with ray tracing.",
            "rt_shadows" or "rt_ao" when !RayQueryDevice() => "Needs a GPU with ray queries.",
            _ => null,
        };
    }

    public void Save(IReadOnlyList<KeyValuePair<string, bool>> values)
    {
        var cfg = new ConfigFile();
        cfg.Load(Settings.UserConfig);   // a missing file starts empty
        foreach (var (key, on) in values)
        {
            cfg.SetValue("render", key, on);
            Set(key, on);
            GD.Print($"options: experimental {key} {(on ? "on" : "off")}");
        }
        var err = cfg.Save(Settings.UserConfig);
        if (err != Error.Ok) GD.PushWarning($"options: {Settings.UserConfig} not saved ({err})");
    }
}

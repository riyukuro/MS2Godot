using Godot;
using FileAccess = Godot.FileAccess;

namespace Ms2Godot;

/// <summary>
/// Setup's pipeline warm-up. Once per install, and again when the GPU, its driver, the engine build or the settings that
/// change the pipelines (multisampling, path tracing) differ from the last run, setup loads the offline start field in the
/// play scene (hud.tscn: the HUD over field.tscn, the start town with its npcs, the player and the field's effects; field.tscn
/// alone leaves about 2 MB of the pipelines the play scene draws uncompiled) in the root viewport, with the saved
/// renderer settings, under an opaque cover and with the sound muted. The engine compiles the pipelines that field's
/// materials and effects draw with and keeps them in its pipeline cache, so the first field of play takes them from there
/// instead of compiling them in its first frames. It waits for the field's load, then for the compiles to settle
/// (<see cref="PipelineWait"/>, the loading screen's bounded wait), and goes on to the game. Skipped headless and without a
/// rendering device; user://pipeline-warmup.txt holds what the last run was for. The engine writes its pipeline cache to
/// disk only after rendering/rendering_device/pipeline_cache/save_chunk_size_mb of new pipelines (3 MB) and at a clean
/// exit, and reads that setting at every pipeline it creates: the warm-up sets it to its least while it runs, so each new
/// pipeline schedules a save (on a worker thread, behind the cover) and a game that is then killed, not quit, keeps them.
/// A pipeline made while a save still runs schedules none (the engine retries at the next pipeline), so the field's last
/// compiles would wait for a later pipeline or the exit: after the settle the warm-up makes <see cref="FlushPipelines"/>
/// tiny compute pipelines, <see cref="FlushGapMs"/> apart, each new to the cache, so one comes after the last save ends.
/// </summary>
public sealed partial class PipelineWarmup : Node
{
    const string StampPath = "user://pipeline-warmup.txt";
    const string PlayScene = "res://ui/hud.tscn";
    /// <summary>The field's load is given this long; a load that does not end in it ends the warm-up.</summary>
    const double LoadCapMs = 60000;
    /// <summary>The settle wait's caps: path tracing's first frames compile for over 5 s on a 3060 (the loading screen's
    /// cap), and the warm-up runs once, behind a cover.</summary>
    const int SettleCapFrames = 1800;
    const double SettleCapMs = 30000;
    const string SaveChunk = "rendering/rendering_device/pipeline_cache/save_chunk_size_mb";
    const double LeastSaveChunk = 0.000001;   // the setting's range starts here
    const int FlushPipelines = 6;
    const double FlushGapMs = 100;
    const string FlushCode = "#version 450\nlayout(local_size_x = 1) in;\nlayout(constant_id = 0) const uint K = 0u;\n" +
        "layout(set = 0, binding = 0, std430) buffer B { uint v; } b;\nvoid main() { b.v = K; }\n";

    readonly string next, key;
    readonly bool tracing;
    long since, settleSince;
    double loadMs;
    PipelineWait wait = new(SettleCapFrames, SettleCapMs);
    bool loaded, settled, finished, masterMuted;
    int flushed;
    long flushAt;
    readonly uint flushSeed = (uint)System.Environment.TickCount64;
    readonly FlushState flush = new();
    Variant saveChunk;
    CanvasLayer cover;

    PipelineWarmup(string next, string key, bool tracing)
    {
        this.next = next;
        this.key = key;
        this.tracing = tracing;
        Name = nameof(PipelineWarmup);
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Starts the warm-up when it is due and returns true: it changes to <paramref name="next"/> when it ends.
    /// False when it is not due; the caller goes on itself.</summary>
    public static bool Start(SceneTree tree, string next)
    {
#if MS2_TESTHOOKS
        // automated runs keep their timings: the warm-up runs in a test build only when asked
        if (TestHooks.Env(Hook.PIPELINE_WARMUP) != "1") return false;
#endif
        if (DisplayServer.GetName() == "headless" || RenderingServer.GetRenderingDevice() == null) return false;
        GameOptions.Load();
        bool tracing = PathTracer.Active;
        string key = Key(tracing);
        if (FileAccess.FileExists(StampPath) && FileAccess.GetFileAsString(StampPath).Trim() == key) return false;
        tree.Root.AddChild(new PipelineWarmup(next, key, tracing));
        return true;
    }

    static string Key(bool tracing) => string.Join(" | ",
        RenderingServer.GetVideoAdapterName(), RenderingServer.GetVideoAdapterVendor(), RenderingServer.GetVideoAdapterApiVersion(),
        string.Join(" ", OS.GetVideoAdapterDriverInfo()), Engine.GetVersionInfo()["hash"].AsString(),
        "msaa " + GameOptions.Current.GraphicOption.MultisamplingIndex, "pt " + (tracing ? 1 : 0));

    public override void _Ready()
    {
        // the renderer as the game sets it at start (GameFlow), so the pipelines compiled here are the ones play draws with
        Ms2.Formats.World.EffectLod.Set(GameOptions.Current.GraphicOption.EffectStep);
        RendererSettings.ApplyAtStartup();
        saveChunk = ProjectSettings.GetSetting(SaveChunk);
        ProjectSettings.SetSetting(SaveChunk, LeastSaveChunk);
        masterMuted = AudioServer.IsBusMute(0);
        AudioServer.SetBusMute(0, true);
        cover = new CanvasLayer { Layer = 128 };
        var back = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        cover.AddChild(back);
        var label = new Label
        {
            Text = "Preparing the graphics for this computer (once)...",
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        label.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(label);
        AddChild(cover);
        since = System.Diagnostics.Stopwatch.GetTimestamp();
        GD.Print("pipeline warm-up: loading the start field" + (tracing ? " (path tracing)" : ""));
        GetTree().ChangeSceneToFile(PlayScene);
    }

    public override void _Process(double delta)
    {
        if (finished)
        {
            // the frame after the scene change: the field's audio left at it and carried its music to the next field's
            // audio (FieldAudio.CarryMusic); no field of play follows the warm-up's, so that music stops here, still muted
            FieldAudio.DropCarriedMusic();
            AudioServer.SetBusMute(0, masterMuted);
            QueueFree();   // the cover with it, now over the next scene
            return;
        }
        if (!loaded)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Ui.HudScene)
            {
                loaded = true;
                loadMs = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
                settleSince = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            else if (System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds >= LoadCapMs) Finish($"the field's load did not end in {LoadCapMs / 1000:0} s");
            return;
        }
        // the field shown at its load's end is drawn from the next frame on, and its compiles start there: the wait reads
        // at least PipelineWait.IdleFrames frames before a frame without a compile can end it
        if (!settled)
        {
            bool busy = PathTracer.PipelinesCompiling || tracing && !PathTracer.ShadersReady;
            if (wait.Step(busy, System.Diagnostics.Stopwatch.GetElapsedTime(settleSince).TotalMilliseconds) || wait.Frames < PipelineWait.IdleFrames) return;
            settled = true;
        }
        if (flushed < FlushPipelines)
        {
            if (flushed > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(flushAt).TotalMilliseconds < FlushGapMs) return;
            flushAt = System.Diagnostics.Stopwatch.GetTimestamp();
            uint k = flushSeed + (uint)flushed++;
            var f = flush;
            RenderingServer.CallOnRenderThread(Callable.From(() => f.Pipeline(k)));
            return;
        }
        Finish(wait.Capped ? $"cap of {SettleCapFrames} frames / {SettleCapMs:0} ms reached with compiles still coming" : null);
    }

    /// <summary>The flush pipelines' shader, used on the render thread only.</summary>
    sealed class FlushState
    {
        RenderingDevice rd;
        Rid shader;

        /// <summary>One compute pipeline the cache has not seen (its constant <paramref name="k"/>), made and freed: its
        /// creation schedules a pipeline cache save when none runs.</summary>
        public void Pipeline(uint k)
        {
            rd ??= RenderingServer.GetRenderingDevice();
            if (rd == null) return;
            if (!shader.IsValid)
            {
                var spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = FlushCode });
                if (!string.IsNullOrEmpty(spirv.CompileErrorCompute)) { GD.PushError("pipeline warm-up: " + spirv.CompileErrorCompute); return; }
                shader = rd.ShaderCreateFromSpirV(spirv);
            }
            var pipe = rd.ComputePipelineCreate(shader, new Godot.Collections.Array<RDPipelineSpecializationConstant>
            {
                new() { ConstantId = 0, Value = k },
            });
            if (pipe.IsValid) rd.FreeRid(pipe);
        }

        public void Free()
        {
            if (shader.IsValid) rd.FreeRid(shader);
            shader = default;
        }
    }

    void Finish(string note)
    {
        finished = true;
        GD.Print($"pipeline warm-up: field load {loadMs:0} ms, then {wait.Compiling} of {wait.Frames} frames compiling, " +
                 $"{System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms in all" + (note == null ? "" : "; " + note));
        using (var f = FileAccess.Open(StampPath, FileAccess.ModeFlags.Write)) f?.StoreString(key + "\n");
        // after the last flush pipeline (calls on the render thread run in order)
        var state = flush;
        var chunk = saveChunk;
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            state.Free();
            ProjectSettings.SetSetting(SaveChunk, chunk);
        }));
        GetTree().ChangeSceneToFile(next);
    }
}

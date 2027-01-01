using Godot;
using FileAccess = Godot.FileAccess;

namespace Ms2Godot;

/// <summary>
/// Setup's pipeline warm-up. Once per install, and again when the GPU, its driver, the engine build or the settings that
/// change the pipelines (multisampling, path tracing) differ from the runs before, setup loads the offline start field in the
/// play scene (hud.tscn: the HUD over field.tscn, the start town with its npcs, the player and the field's effects; field.tscn
/// alone leaves about 2 MB of the pipelines the play scene draws uncompiled) in the root viewport, with the saved
/// renderer settings, under an opaque cover and with the sound muted. The engine compiles the pipelines that field's
/// materials and effects draw with and keeps them in its pipeline cache, so the first field of play takes them from there
/// instead of compiling them in its first frames. It waits for the field's load, then for the compiles to settle
/// (<see cref="PipelineWait"/>, the loading screen's bounded wait), and goes on to the game. Nothing is drawn, so nothing
/// compiles, while the window cannot draw (minimized): the wait starts over when it draws again. The cover takes the
/// input (the game's own nodes see none) and shows the time so far. Skipped headless and without a rendering device;
/// user://pipeline-warmup.txt holds what the runs were for (<see cref="PipelineWarmupStamp"/>). The engine writes its pipeline cache to
/// disk only after rendering/rendering_device/pipeline_cache/save_chunk_size_mb of new pipelines (3 MB) and at a clean
/// exit, the whole file each time, so a game that is killed in the warm-up keeps all but the last few. The compiles after the
/// last of those saves would wait for a later pipeline or the exit: after the settle the warm-up sets that size to its least (the
/// engine reads it at every pipeline it creates) and makes <see cref="FlushPipelines"/> tiny compute pipelines,
/// <see cref="FlushGapMs"/> apart, each new to the cache. One made while a save still runs schedules none, so there are several.
/// A device on which the warm-up ends the game skips it from the next start on (<see cref="PipelineWarmupGuard"/>).
/// </summary>
public sealed partial class PipelineWarmup : Node
{
    const string StampPath = "user://pipeline-warmup.txt";
    const string PlayScene = "res://ui/hud.tscn";
    /// <summary>A field load, or a build of the windows before it, that gets no further for this long ends the warm-up.</summary>
    const double LoadCapMs = 60000;
    /// <summary>The longest wait for the flush pipelines (<see cref="FlushState"/>).</summary>
    const double FlushCapMs = 30000;
    /// <summary>A window that does not draw for this long after the load (minimized and left) ends the warm-up without a
    /// stamp: the next start warms up again.</summary>
    const double UndrawnCapMs = 60000;
    const double LabelEveryMs = 500;
    internal const string LabelText = "Preparing the graphics (at the first start and after some updates)...", OpeningText = "Opening the game's windows",
        FieldText = "Loading the field", FormsText = "Compiling the graphics: {0} of {1}", FramesText = "Compiling the field's graphics: {0} frames so far";
    // the texts of the client's files, for the cover's lines
    System.Collections.Generic.Dictionary<string, string> words;
    /// <summary>The settle wait's caps: path tracing's first frames compile for over 5 s on a 3060 (the loading screen's
    /// cap), and the warm-up runs once, behind a cover.</summary>
    const int SettleCapFrames = 1800;
    const double SettleCapMs = 30000;
    /// <summary>Longer than the mixer's blocks (512 frames, 12 ms; a driver may ask for a few at once).</summary>
    const double MixerMs = 60;
    const string SaveChunk = "rendering/rendering_device/pipeline_cache/save_chunk_size_mb";
    const double LeastSaveChunk = 0.000001;   // the setting's range starts here
    const int FlushPipelines = 6;
    const int FlushGapMs = 100;
    // frames the cover is drawn before the play scene opens: its windows are made in one frame, and the frames still queued
    // for the screen at its start (the setup's) would stay up all that time. The field then loads in frames of its own
    // (Field.SetupCover), and the bar shows how much of it is built
    const int CoverFrames = 3;
    const string FlushCode = "#version 450\nlayout(local_size_x = 1) in;\nlayout(constant_id = 0) const uint K = 0u;\n" +
        "layout(set = 0, binding = 0, std430) buffer B { uint v; } b;\nvoid main() { b.v = K; }\n";

    readonly string next, key;
    readonly bool tracing;
    long since, movedAt, settleSince, undrawnSince, labelAt, flushSince, finishedAt;
    double loadMs, built = -1;
    PipelineWait wait = new(SettleCapFrames, SettleCapMs);
    bool loaded, settled, finished, quiet, masterMuted, inputDisabled, lampPass;
    int restarts, coverFrames, firstCompiling = -1, hudPieces = -1;
    ShaderFormWarm forms;
    System.Func<bool> checkReady;
    System.Threading.Tasks.Task flushing;
    readonly uint flushSeed = (uint)System.Environment.TickCount64;
    readonly FlushState flush = new();
    Variant saveChunk;
    CanvasLayer cover;
    StartupBackdrop backdrop;

    PipelineWarmup(string next, string key, bool tracing)
    {
        this.next = next;
        this.key = key;
        this.tracing = tracing;
        Name = nameof(PipelineWarmup);
        ProcessMode = ProcessModeEnum.Always;
    }

    static bool Runs
    {
        get
        {
#if MS2_TESTHOOKS
            // automated runs keep their timings: the warm-up runs in a test build only when asked
            if (TestHooks.Env(Hook.PIPELINE_WARMUP) != "1") return false;
#endif
            return DisplayServer.GetName() != "headless" && RenderingServer.GetRenderingDevice() != null;
        }
    }

    /// <summary>What <see cref="Start"/> asks that takes time, read ahead on a worker: started before the setup's work, waited for with it.</summary>
    internal static System.Threading.Tasks.Task ReadAhead() => Runs ? GpuDriver.Read() : System.Threading.Tasks.Task.CompletedTask;

    /// <summary>Starts the warm-up when it is due and returns true: it changes to <paramref name="next"/> when it ends.
    /// False when it is not due; the caller goes on itself.</summary>
    public static bool Start(SceneTree tree, string next)
    {
        if (!Runs) return false;
        GameOptions.Load();
        bool tracing = PathTracer.Active;
        string key = Key(tracing);
        ShaderCacheCleanup.Observe(key);
        if (!PipelineWarmupStamp.Due(FileAccess.FileExists(StampPath) ? FileAccess.GetFileAsString(StampPath) : null, key))
        {
            ShaderCacheCleanup.AfterStep(); // a clean the last run did not finish
            return false;
        }
        if (PipelineWarmupGuard.Skipped(UserDir, key) is { } when)
        {
            GD.Print($"pipeline warm-up: skipped, an earlier one ended the game (found {when}); the pipelines compile as they are met");
            ShaderCacheCleanup.AfterStep(); // no warm-up will run: the clean must not wait for one
            return false;
        }
        tree.Root.AddChild(new PipelineWarmup(next, key, tracing));
        return true;
    }

    /// <summary>What <see cref="PipelineWarmupStamp.Device"/> takes from a key, for this run.</summary>
    internal static string Device => string.Join(" | ",
        RenderingServer.GetVideoAdapterName(), RenderingServer.GetVideoAdapterVendor(), RenderingServer.GetVideoAdapterApiVersion(),
        GpuDriver.Text, Engine.GetVersionInfo()["hash"].AsString());

    /// <summary>An earlier warm-up ended the game (<see cref="PipelineWarmupGuard.Settle"/>). When it ran with Forward+, and none ever
    /// ended normally with it on this GPU, the renderer choice takes the other one here from now on.</summary>
    internal static void Ended(string dir)
    {
        if (PipelineWarmupGuard.SkippedKey(dir) is not { } key || PipelineWarmupStamp.IsMobile(key)) return;
        if (PipelineWarmupStamp.ForwardPlusRan(FileAccess.FileExists(StampPath) ? FileAccess.GetFileAsString(StampPath) : null, key)) return;
        Ms2.Formats.Options.RendererChoice.Failed(dir, PipelineWarmupStamp.Device(key), DateTime.UtcNow);
    }

    static string UserDir => ProjectSettings.GlobalizePath("user://");

    /// <summary>For a bug report: when a warm-up on this device ended the game, so that it is skipped; null when none did.</summary>
    internal static string SkippedSince => DisplayServer.GetName() != "headless" && RenderingServer.GetRenderingDevice() != null
        ? PipelineWarmupGuard.Skipped(UserDir, Key(PathTracer.Active)) : null;

    /// <summary>The warm-up for a check without a renderer: the field's load and the way on, no compiles waited for and no stamp.
    /// It ends once <paramref name="ready"/> says so.</summary>
    internal static void StartForCheck(SceneTree tree, string next, System.Func<bool> ready) =>
        tree.Root.AddChild(new PipelineWarmup(next, null, false) { settled = true, checkReady = ready });

    /// <summary>What a warm-up is for: the GPU, its driver, the engine build and the game's shader sources
    /// with the list of their forms (msbuild/ShaderSources.cs, hashed at build), then the settings (<see cref="PipelineWarmupStamp.SettingsMark"/>):
    /// with multisampling the character views, which have none, draw forms of their own ("views 8": into a buffer of 8 bits).
    /// A game update warms up again when it changes a shader source or a form (its pipelines are new to the cache) and not
    /// otherwise; a new engine build always does.</summary>
    static string Key(bool tracing)
    {
        int samples = GameOptions.Current.GraphicOption.MultisamplingIndex;
        string views = samples > 0 && !Ms2Bloom.NoPasses ? " views 8" : "";
        return string.Join(" | ", Device, "shaders " + ShaderHash + (Ms2Bloom.NoPasses ? PipelineWarmupStamp.MobileMark : ""),
            "msaa " + samples + views, "pt " + (tracing ? 1 : 0));
    }

    /// <summary>The build's shader source hash (the game project's Ms2ShaderSourceHash target); "unknown" without it.</summary>
    static string ShaderHash
    {
        get
        {
            foreach (var a in System.Reflection.CustomAttributeExtensions.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(PipelineWarmup).Assembly))
                if (a.Key == "Ms2ShaderSourceHash" && !string.IsNullOrEmpty(a.Value)) return a.Value;
            return "unknown";
        }
    }

    public override void _Ready()
    {
        if (key != null) PipelineWarmupGuard.Begin(UserDir, OS.GetProcessId(), Ms2.Ui.CrashMarker.OwnStartTicks(), key);
        // the renderer as the game sets it at start (GameFlow), so the pipelines compiled here are the ones play draws with
        Ms2.Formats.World.EffectLod.Set(GameOptions.Current.GraphicOption.EffectStep);
        RendererSettings.ApplyAtStartup();
        FieldAudio.NoMusic = true;
        masterMuted = AudioServer.IsBusMute(0);
        AudioServer.SetBusMute(0, true);
        quiet = true;
        // the field's own windows and controls take no input under the cover (its GUI none, its nodes' input callbacks
        // none: _Input below, this node kept the root's last child, which reads input first)
        inputDisabled = GetTree().Root.GuiDisableInput;
        GetTree().Root.GuiDisableInput = true;
        cover = new CanvasLayer { Layer = 128 };
        backdrop = new StartupBackdrop(showProgress: true, continueCubeMotion: true);
        if (Settings.Ready)
        {
            Ms2.Formats.Pack.PackSet packs = null;
            try
            {
                packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
                words = Ui.UiAssets.StringTable(packs, GameOptions.StringLanguage);   // the setup screen has read it
            }
            catch (System.Exception e) { GD.PushWarning("pipeline warm-up texts: " + e.Message); }
            backdrop.SetTipPacks(packs);
        }
        backdrop.ShowProgress(Shown(LabelText) + "\n" + Shown(OpeningText), indeterminate: true);
        if (Settings.ReadableFont || Settings.TextSize > Ms2.Ui.Accessibility.TextSizePolicy.DefaultPercent)
        {
            var theme = new Theme { DefaultFontSize = Ui.UiAssets.ScaledControlSize(16) };
            if (Ui.UiAssets.ControlReadableFont() is { } rf) theme.DefaultFont = rf;
            backdrop.Theme = theme;
        }
        cover.AddChild(backdrop);
        AddChild(cover);
        backdrop.FollowViewport();   // the play scene lays out in window pixels
        since = movedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        Field.SetupCover = FieldProgress;
        GD.Print("pipeline warm-up: loading the start field" + (tracing ? " (path tracing)" : ""));
    }

    /// <summary>The part of the field that is built (<see cref="Field.SetupCover"/>).</summary>
    void FieldProgress(double part)
    {
        movedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        if (built < 0) LoadStep.Set("warm-up: loading the field");
        built = part;
        backdrop.SetProgress(part);
    }

    public override void _ExitTree()
    {
        if (Field.SetupCover == FieldProgress) Field.SetupCover = null;
        GiveBack();
        if (key != null) PipelineWarmupGuard.End(UserDir);   // the window closed while it ran: no crash
        if (finished) return;
        FieldAudio.NoMusic = false;
        forms?.Stop();
    }

    /// <summary>The sound and the input as they were before, once: at the end, or as this leaves the tree before it.</summary>
    void GiveBack()
    {
        if (!quiet) return;
        quiet = false;
        AudioServer.SetBusMute(0, masterMuted);
        GetTree().Root.GuiDisableInput = inputDisabled;
    }

    public override void _Input(InputEvent e) => GetViewport().SetInputAsHandled();

    public override void _Notification(int what)
    {
        // the time a phone's screen was off, or another app was in front, is none in which the load got no further
        if (what != NotificationApplicationResumed) return;
        movedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!loaded) return;
        undrawnSince = 0;
        wait.Restart();
        settleSince = movedAt;
    }

    public override void _Process(double delta)
    {
        // the scene change adds the play scene after this node: moved back to the root's end, it reads input first
        if (GetIndex() != GetParent().GetChildCount() - 1) GetParent().MoveChild(this, -1);
        if (finished)
        {
            // the field's voices left with it and hand nothing on (FieldAudio.NoMusic); the mixer fades each out in the block it
            // mixes next, so the sound comes back only when that one is over
            if (System.Diagnostics.Stopwatch.GetElapsedTime(finishedAt).TotalMilliseconds < MixerMs) return;
            GiveBack();
            QueueFree();   // the cover with it, now over the next scene
            return;
        }
        if (coverFrames < CoverFrames)
        {
            // the scene change loads the field's scene on the spot (ChangeSceneToFile), after the cover is on screen
            if (++coverFrames == CoverFrames)
            {
                LoadStep.Set("warm-up: opening the windows");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                GetTree().ChangeSceneToFile(PlayScene);
                if (StallRecorder.Enabled) StallRecorder.Note($"ChangeSceneToFile {clock.Elapsed.TotalMilliseconds:0} ms");
            }
            return;
        }
        if (!loaded)
        {
            if (Ui.HudScene.Building && Ui.HudScene.PiecesBuilt != hudPieces)     // the windows come first; one that hangs meets the cap
            {
                hudPieces = Ui.HudScene.PiecesBuilt;
                movedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            if (Field.LoadComplete && GetTree().CurrentScene is Ui.HudScene)
            {
                loaded = true;
                LoadStep.Set("warm-up: the field's graphics");
                loadMs = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
                settleSince = System.Diagnostics.Stopwatch.GetTimestamp();
                Field.SetupCover = null;
                backdrop.SetProgress(-1);   // how many pipelines the field needs is known only at the end
                labelAt = 0;
            }
            else if (System.Diagnostics.Stopwatch.GetElapsedTime(movedAt).TotalMilliseconds >= LoadCapMs)
            {
                GD.PushWarning($"pipeline warm-up: the field's load got no further for {LoadCapMs / 1000:0} s");
                Finish($"the field's load got no further for {LoadCapMs / 1000:0} s");
            }
            ShowTime(loaded);
            return;
        }
        if (!settled)
        {
            // the engine skips its draw while no window can draw (minimized), so no pipeline compiles and the wait would
            // read idle frames: it starts over when the window draws again
            if (!DisplayServer.WindowCanDraw())
            {
                if (undrawnSince == 0) { undrawnSince = System.Diagnostics.Stopwatch.GetTimestamp(); restarts++; }
                else if (System.Diagnostics.Stopwatch.GetElapsedTime(undrawnSince).TotalMilliseconds >= UndrawnCapMs)
                {
                    Finish($"the window did not draw for {UndrawnCapMs / 1000:0} s; no stamp, the next start warms up again", stamp: false);
                    return;
                }
                wait.Restart();
                settleSince = System.Diagnostics.Stopwatch.GetTimestamp();
                ShowTime(true);
                return;
            }
            undrawnSince = 0;
            // the field shown at its load's end is drawn from the next frame on, and its compiles start there: the wait
            // reads at least PipelineWait.QuietFrames frames before a frame without a compile can end it
            bool busy = PathTracer.PipelinesCompiling || GetTree().CurrentScene is Ui.HudScene { PortraitComes: true } || tracing && !PathTracer.ShadersReady;
            ShowTime(true);
            if (wait.StepFromFirstDraw(busy, System.Diagnostics.Stopwatch.GetElapsedTime(settleSince).TotalMilliseconds)) return;
            if (!lampPass && LampShadows.InTree)
            {
                // a second settle with the field materials in their lamp-shadow form (LampShadows.Warm holds it by day):
                // the night's pipelines compile under the cover, not as the first dusk moves the materials over
                lampPass = true;
                firstCompiling = wait.Compiling;
                LampShadows.Warm = true;
                ModelBuilder.LampShadowForm = true;
                ModelBuilder.StepLampShadowForm(int.MaxValue);
                wait.Restart();
                settleSince = System.Diagnostics.Stopwatch.GetTimestamp();
                return;
            }
            settled = true;
        }
        if (checkReady != null)
        {
            if (checkReady()) Finish("a check", stamp: false);
            return;
        }
        // then every form the data can ask for, whatever this field drew: none is left to compile in play. Not on a phone yet:
        // what the whole list costs there in time and memory is not measured
        if (forms == null && !OS.HasFeature("mobile"))
        {
            LoadStep.Set("warm-up: shader forms");
            forms = new ShaderFormWarm();
            forms.Start();
            labelAt = 0;
        }
        if (forms is { Finished: false } && System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds < forms.SetupMs)
        {
            ShowForms();
            return;
        }
        if (flushing == null)
        {
            // not before: each new pipeline of the warm-up would write the whole file, 1.5 GB in all for one of 28 MB
            saveChunk = ProjectSettings.GetSetting(SaveChunk);
            ProjectSettings.SetSetting(SaveChunk, LeastSaveChunk);
            var (f, rd, seed) = (flush, RenderingServer.GetRenderingDevice(), flushSeed);
            flushing = rd == null ? System.Threading.Tasks.Task.CompletedTask : System.Threading.Tasks.Task.Run(() => f.Make(rd, seed));
        }
        if (flushSince == 0) flushSince = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!flushing.IsCompleted && System.Diagnostics.Stopwatch.GetElapsedTime(flushSince).TotalMilliseconds < FlushCapMs) return;      // a driver that hangs does not keep the player here
        Finish(wait.Capped ? $"cap of {SettleCapFrames} frames / {SettleCapMs:0} ms reached with compiles still coming" : null);
    }

    string Shown(string text) => Ms2.Formats.World.SetupTexts.Shown(text, words);

    /// <summary>The cover's text with the time so far, every <see cref="LabelEveryMs"/>.</summary>
    void ShowTime(bool field)
    {
        if (labelAt != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(labelAt).TotalMilliseconds < LabelEveryMs) return;
        labelAt = System.Diagnostics.Stopwatch.GetTimestamp();
        double s = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalSeconds;
        backdrop.SetPhase($"{Shown(LabelText)} {s:0} s\n" + (field ? string.Format(System.Globalization.CultureInfo.InvariantCulture, Shown(FramesText), wait.Compiling) : Shown(built >= 0 ? FieldText : OpeningText)));
    }

    /// <summary>The cover's text and bar while the forms compile.</summary>
    void ShowForms()
    {
        backdrop.SetProgress((double)forms.Done / System.Math.Max(1, forms.Total));
        if (labelAt != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(labelAt).TotalMilliseconds < LabelEveryMs) return;
        labelAt = System.Diagnostics.Stopwatch.GetTimestamp();
        backdrop.SetPhase($"{Shown(LabelText)} {System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalSeconds:0} s\n" +
            string.Format(System.Globalization.CultureInfo.InvariantCulture, Shown(FormsText), forms.Done, forms.Total));
    }

    /// <summary>The flush pipelines and their shader. A worker makes them: on the render thread each waited for the compiles under way,
    /// and the window with it, for up to 0.9 s.</summary>
    sealed class FlushState
    {
        RenderingDevice rd;
        Rid shader;

        /// <summary>Compute pipelines the cache has not seen (their constant, from <paramref name="seed"/> on), made and freed: the
        /// creation of each schedules a pipeline cache save when none runs. On a worker.</summary>
        public void Make(RenderingDevice device, uint seed)
        {
            for (uint i = 0; i < FlushPipelines; i++)
            {
                if (i > 0) System.Threading.Thread.Sleep(FlushGapMs);
                if (!EngineCalls.Enter()) return;
                try
                {
                    if (i == 0 && !Translate(device)) return;
                    using var constant = new RDPipelineSpecializationConstant { ConstantId = 0, Value = seed + i };
                    var constants = new Godot.Collections.Array<RDPipelineSpecializationConstant> { constant };   // perf-ok: on a worker, six in an install's life, disposed below
                    var pipe = device.ComputePipelineCreate(shader, constants);
                    ((Godot.Collections.Array)constants).Dispose();
                    if (pipe.IsValid) RenderingServer.CallOnRenderThread(Callable.From(() => device.FreeRid(pipe)));
                }
                finally { EngineCalls.Leave(); }
            }
        }

        bool Translate(RenderingDevice device)
        {
            using var source = new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = FlushCode };
            using var spirv = device.ShaderCompileSpirVFromSource(source);
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute)) { EngineCalls.Warn("pipeline warm-up: " + spirv.CompileErrorCompute); return false; }
            shader = device.ShaderCreateFromSpirV(spirv);
            rd = device;
            return shader.IsValid;
        }

        /// <summary>On the render thread, after <see cref="Make"/>.</summary>
        public void Free()
        {
            if (shader.IsValid) rd.FreeRid(shader);
            shader = default;
        }
    }

    /// <summary>Setup is done for this device and these settings.</summary>
    void Stamp()
    {
        string old = FileAccess.FileExists(StampPath) ? FileAccess.GetFileAsString(StampPath) : null;
        using var f = FileAccess.Open(StampPath, FileAccess.ModeFlags.Write);
        f?.StoreString(PipelineWarmupStamp.Next(old, key));
        f?.Close();
        ShaderCacheCleanup.AfterStep();
    }

    void Finish(string note, bool stamp = true)
    {
        finished = true;
        if (key != null) PipelineWarmupGuard.Done(UserDir);
        LoadStep.Set("after the warm-up");
        Field.SetupCover = null;
        // the lamp-shadow form back to the lamps' own (LampShadows sets it again from the lamps' strength next frame)
        LampShadows.Warm = false;
        ModelBuilder.LampShadowForm = false;
        ModelBuilder.StepLampShadowForm(int.MaxValue);
        GD.Print($"pipeline warm-up: field load {loadMs:0} ms, then {wait.Compiling} of {wait.Frames} frames compiling, " +
                 $"{System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms in all" +
                 (forms != null ? $", {forms.Done} of {forms.Total} shader forms" + (forms.Finished ? $" in {forms.Milliseconds:0} ms" : ", the rest beside the login") : "") +
                 (firstCompiling >= 0 ? $" (the lamp-shadow form's pass after {firstCompiling} in the field's own form)" : "") +
                 (restarts > 0 ? $", the wait started over {restarts} times (window not drawing)" : "") + (note == null ? "" : "; " + note));
        if (forms is { Finished: false } && stamp) ShaderFormRest.Start(GetTree().Root, forms, Stamp);
        else if (stamp && forms is null or { Complete: true }) Stamp();
        else forms?.Stop();
        NativeHeap.TrimLater();
        // after the last flush pipeline is freed (calls on the render thread run in order)
        var state = flush;
        bool made = flushing is null or { IsCompleted: true };
        var chunk = saveChunk;
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            if (made) state.Free();      // else a worker still uses it
            if (chunk.VariantType != Variant.Type.Nil) ProjectSettings.SetSetting(SaveChunk, chunk);     // nil: it ended before the flush
        }));
        GetTree().ChangeSceneToFile(next);      // the field leaves the tree in this call
        FieldAudio.NoMusic = false;             // and the next scene, made at the frame's end, has its own
        UiAudio.End();                          // the setup's pages may have made it: the field's UI sounds would go on over the next screen
        finishedAt = System.Diagnostics.Stopwatch.GetTimestamp();
    }
}

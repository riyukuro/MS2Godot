using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot;

/// <summary>
/// Main scene. When the data folder and nif.xml are configured it hands over to the field scene; otherwise, and once
/// for a Data folder found beside the executable, which it then names and offers to change, it asks for the
/// client's Data folder (and for nif.xml only when neither the submodule nor the shipped copy next to the executable is
/// found, or an explicit override is invalid) and saves the choice to user://settings.cfg. Then, when the UI code for this
/// client's Gfx.m2d is not built yet, it builds it with a progress bar (<see cref="UiCode"/>), loads it and goes on.
/// </summary>
public partial class SetupScreen : Control
{
    const string NifXmlTag = "970a623";   // a master commit of niftools/nifxml; the v0.9.x releases lack types the MS2 files need
    const string NifXmlRef = "970a6238218a106daaeb89a61bcda0eeaf9d08c4";
    const string NifXmlUrl = "https://raw.githubusercontent.com/niftools/nifxml/" + NifXmlRef + "/nif.xml";
    const string NifLicenseUrl = "https://raw.githubusercontent.com/niftools/nifxml/" + NifXmlRef + "/LICENSE";
    const string NifNotice =
        "nif.xml is the niftools project's description of the NIF file format (https://github.com/niftools/nifxml). " +
        "Downloading fetches commit " + NifXmlTag + " together with the repository's LICENSE file into the game's user " +
        "folder, and their terms apply to that copy.";

    string dataDir, nifPath;
    bool showNifRow;
    Label dataLabel, nifLabel, status;
    Button start, download;
    FileDialog dirDialog, fileDialog;
    HttpRequest http;
    string pending;
    StartupBackdrop backdrop;
    CenterContainer formCenter;
    System.Threading.Tasks.Task<Ms2.UiGen.UiGenerator.Result> uiBuild;
    volatile string uiPhase = "Checking the UI code";
    string shownPhase;
    const string BuildingText = "Building the UI from your client's movies (first launch with this client)...";
    // the texts of the client's files, read by the build's thread: the status lines are English until they are there
    volatile System.Collections.Generic.Dictionary<string, string> uiWords;
    System.Collections.Generic.Dictionary<string, string> shownWords;
    double uiFrac = -1;   // below 0: the step cannot tell how much of it is done
    // the client's packs once the worker has opened them, and again once it has read their loading tips
    volatile Ms2.Formats.Pack.PackSet openedPacks, tipPacks;
    System.Threading.Tasks.Task gpuDriver;   // read beside the build (PipelineWarmup.ReadAhead)

    public override void _Ready()
    {
#if MS2_TESTHOOKS
        // Check scenes on an exported build: a release template takes no scene path on the command line (production
        // builds compile path overrides out), so MS2_CHECK_SCENE=res://tests/<scene>.tscn opens that check scene in
        // place of this screen. A path with ".." is ignored: the loader simplifies res://tests/../x to res://x, which
        // would open any scene in the pack. The player export has neither this nor the scenes.
        string check = TestHooks.Env(Hook.CHECK_SCENE);
        if (!string.IsNullOrEmpty(check) && check.StartsWith("res://tests/", System.StringComparison.Ordinal)
            && !check.Contains("..", System.StringComparison.Ordinal))
        {
            // Deferred: in _Ready the root is still adding this scene, and an immediate change logs "Parent node is
            // busy adding/removing children" when it removes it.
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, check);
            StartGuard.PageShown(GetTree());
            return;
        }
#endif
        if (RendererStart.StartsAgain()) return;     // the game comes back with the other renderer
        StartupDisplay.ApplyInEditorRun();   // the saved window from the start, under the editor binary too (no startup file there)
        SetAnchorsPreset(LayoutPreset.FullRect);
        if (Settings.ReadableFont || Settings.TextSize > Ms2.Ui.Accessibility.TextSizePolicy.DefaultPercent)
        {
            var theme = new Theme { DefaultFontSize = Ui.UiAssets.ScaledControlSize(16) };
            if (Ui.UiAssets.ControlReadableFont() is { } rf) theme.DefaultFont = rf;
            Theme = theme;
        }
        RunFiles.Check();       // a server's own files that cannot be used: those of all servers, and the list says why
        if (PhoneStores() is { } stores && !PhoneReady(stores)) { ShowPhoneFiles(stores); return; }
        if (Settings.Ready && !AskFoundData) { StartReady(); return; }
        dataDir = Settings.CommonDataDir;       // what is chosen here is for every start
        nifPath = Settings.NifXml;
        showNifRow = Settings.BundledNifXml == null || Settings.NifProblem(nifPath) != null;

        backdrop = new StartupBackdrop(showProgress: false);
        AddChild(backdrop);

        formCenter = new CenterContainer();
        formCenter.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(formCenter);
        StartGuard.PageShown(GetTree());
        var panel = StartupBackdrop.MakeFormPanel();
        formCenter.AddChild(panel);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
        box.AddThemeConstantOverride("separation", 10);
        panel.AddChild(box);

        box.AddChild(new Label { Text = "MS2Godot setup" });
        box.AddChild(new Label { Text = "MS2Godot contains no game data. Point it at your own MapleStory 2 client.", AutowrapMode = TextServer.AutowrapMode.WordSmart });

        box.AddChild(new Label { Text = showNifRow
            ? "1. The client's Data folder (the one holding Xml.m2d and Resource/Model):"
            : "The client's Data folder (the one holding Xml.m2d and Resource/Model):" });
        var row1 = new HBoxContainer();
        dataLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        var b1 = new Button { Text = "Choose folder..." }.Clicks();
        b1.Pressed += () => dirDialog.PopupCenteredRatio(0.7f);
        row1.AddChild(dataLabel); row1.AddChild(b1);
        box.AddChild(row1);

        if (showNifRow)
        {
            box.AddChild(new Label { Text = "2. nif.xml (the NIF format description the model reader uses):" });
            box.AddChild(new Label { Text = NifNotice, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.75f) });
            var row2 = new HBoxContainer();
            nifLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
            download = new Button { Text = "Download " + NifXmlTag }.Clicks();
            download.Pressed += StartDownload;
            var b2 = new Button { Text = "Choose local file..." }.Clicks();
            b2.Pressed += () => fileDialog.PopupCenteredRatio(0.7f);
            row2.AddChild(nifLabel); row2.AddChild(download); row2.AddChild(b2);
            box.AddChild(row2);
        }

        status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(status);
        start = new Button { Text = "Start", Disabled = true }.Clicks();
        start.Pressed += OnStart;
        box.AddChild(start);

        // the platform's own file dialog where it has one, Godot's otherwise
        dirDialog = Settings.DataFolderDialog();
        dirDialog.DirSelected += d => { dataDir = d; Refresh(); };
        AddChild(dirDialog);
        if (showNifRow)
        {
            fileDialog = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = "nif.xml", Filters = new[] { "*.xml ; XML" } };
            fileDialog.FileSelected += f => { nifPath = f; Refresh(); };
            AddChild(fileDialog);
            http = new HttpRequest();
            AddChild(http);
            http.RequestCompleted += OnHttp;
        }
        GameUpdate.PageShown(this, quiet: false);
        Refresh();
    }

    /// <summary>The start with everything there: the first questions when they are due, then the game's preparation.</summary>
    void StartReady()
    {
        RunFiles.Moved();
        StartupBackdrop.ResetCubeClock();
        // a data folder the player has not chosen a language on asks first (LanguagePick); a normal restart goes straight on
        bool ask = GameOptions.LanguagePickNeeded;
        bool quick = QuickSetupDue();
        if (ask || quick) UiAudio.ReadAhead(GetTree(), Settings.DataDir);       // their buttons click
        backdrop = new StartupBackdrop(showProgress: !ask && !quick);
        AddChild(backdrop);
        if (ask) ShowLanguagePick(() => ThenQuickSetup(() => PrepareUiCode(false)));
        else if (quick) CallDeferred(nameof(QuickSetupThenUiCode));      // the root takes no new child while this node is entering
        else CallDeferred(nameof(PrepareUiCode), false);
    }

    // ---- a phone's game files

#if MS2_TESTHOOKS
    internal static System.Collections.Generic.IReadOnlyList<Ms2.Ui.Launch.PhoneFiles.Store> TestPhoneStores;
#endif

    /// <summary>The app's own folders on a phone, null on a desktop: its player says where the files are instead (this screen's form).</summary>
    internal static System.Collections.Generic.IReadOnlyList<Ms2.Ui.Launch.PhoneFiles.Store> PhoneStores()
    {
#if MS2_TESTHOOKS
        if (TestPhoneStores != null) return TestPhoneStores;
#endif
        if (!System.OperatingSystem.IsAndroid()) return null;
        System.Collections.Generic.List<Ms2.Ui.Launch.PhoneFiles.Store> stores = null;
        try { stores = AndroidFiles.Stores(); }
        catch (System.IO.IOException e) { GD.PushWarning("game files: " + e.Message); }
        if (stores is { Count: > 0 }) return stores;
        // the phone's own folder is known without Java; a card shows at the next start
        return Settings.AndroidFilesDir() is { } own ? new[] { new Ms2.Ui.Launch.PhoneFiles.Store(own, false) } : null;
    }

    /// <summary>Whether a phone's start goes straight on: the game files are the ones the page let pass before.</summary>
    static bool PhoneReady(System.Collections.Generic.IReadOnlyList<Ms2.Ui.Launch.PhoneFiles.Store> stores)
    {
        KeepNifXml();
        if (RunFiles.Folder != null) return true;       // a server's own files, looked at already
        string dir = Settings.CommonDataDir;
        if (Ms2.Ui.Launch.PhoneCopy.Of(Settings.PhoneCopy) is { Second: false } || Settings.DataProblem(dir) != null) return false;
        if (!stores.Any(s => Ms2.Ui.Launch.PhoneFiles.Under(s.Folder, dir))) return true;     // set by hand, and not for the page to judge
        return Ms2.Ui.Launch.GameFiles.Print(dir) is { } print && print == Settings.PhoneFilesSeen;
    }

    /// <summary>The page that brings the game files here (<see cref="Ui.Launch.PhoneFilesPage"/>), then the start as ever.</summary>
    void ShowPhoneFiles(System.Collections.Generic.IReadOnlyList<Ms2.Ui.Launch.PhoneFiles.Store> stores)
    {
        // nothing here is new to a new install. The quick setup is not for a phone: it asks for a window's mode and size
        if (!Godot.FileAccess.FileExists(Settings.UserConfig)) Settings.SaveNewsSeen(Ms2.Ui.Launch.WhatsNew.Newest);
        Ui.Launch.PhoneFilesPage page = null;
        page = new Ui.Launch.PhoneFilesPage(stores, second: false, text: null, done: files =>
        {
            if (!Ms2.Ui.Launch.GameFolder.Same(files.Folder, Settings.CommonDataDir)) Settings.Save(files.Folder, null);
            Settings.PhoneFilesSeen = Ms2.Ui.Launch.GameFiles.Print(Settings.CommonDataDir);
            page.QueueFree();
            GameOptions.Load();
            StartReady();
        });
        AddChild(page);
        StartGuard.PageShown(GetTree());
    }

    /// <summary>An app has no folder beside it: the file it carries (nifxml, with its licence) goes to where a downloaded one would be.</summary>
    static void KeepNifXml()
    {
        string at = ProjectSettings.GlobalizePath(Settings.DownloadedNifXml);
        // one the player or a run named is theirs
        if (Settings.NifXml != at && Settings.NifProblem(Settings.NifXml) == null) return;
        foreach (var name in new[] { "LICENSE", "nif.xml" })
        {
            using var from = typeof(SetupScreen).Assembly.GetManifestResourceStream("nifxml/" + name);
            if (from == null) return;
            try { Ms2.Formats.Options.NifXmlLookup.Carry(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(at), name), from); }
            catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { GD.PushWarning("nif.xml: " + e.Message); return; }
        }
        Settings.InvalidateNifXml();
    }

    /// <summary>The page shows for the game files found beside the executable, with that folder filled in, until the player has started
    /// with them. Without it they would neither see which files the game took nor have a place to take others.</summary>
    static bool AskFoundData => RunFiles.Folder == null && Settings.AskFoundData;

    bool IsFoundData => Settings.CommonDataSource == Ms2.Ui.Launch.DataFolderSource.Beside && Ms2.Ui.Launch.GameFolder.Same(dataDir, Settings.CommonDataDir);

    /// <summary>The folder whose sounds the buttons have.</summary>
    string heard;

    void Refresh()
    {
        var dp = Settings.DataProblem(dataDir);
        var np = Settings.NifProblem(nifPath);
        dataLabel.Text = string.IsNullOrEmpty(dataDir) ? "(not set)" : dataDir;
        if (nifLabel != null) nifLabel.Text = string.IsNullOrEmpty(nifPath) ? "(not set)" : nifPath;
        if (pending == null) status.Text = dp != null ? "Data folder: " + dp : np != null ? "nif.xml: " + np
            : IsFoundData ? FoundText() : "Ready.";
        start.Disabled = dp != null || np != null;
        if (dp == null && heard != dataDir) UiAudio.ReadAhead(GetTree(), heard = dataDir);      // from here on the buttons click
        if (download != null) download.Disabled = pending != null;
    }

    static string FoundText() => Settings.SavedDataDir is { Length: > 0 } gone
        ? string.Format(Ms2.Ui.Launch.LaunchText.Of(Ms2.Ui.Launch.LaunchText.FilesInstead), gone)
        : Ms2.Ui.Launch.LaunchText.Of(Ms2.Ui.Launch.LaunchText.FilesBeside);

    void StartDownload()
    {
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://nifxml"));
        pending = "nif";
        status.Text = "Downloading nif.xml...";
        Refresh();
        var err = http.Request(NifXmlUrl);
        if (err != Error.Ok) { pending = null; status.Text = "Download failed to start: " + err; Refresh(); }
    }

    void OnHttp(long result, long code, string[] headers, byte[] body)
    {
        if (result != (long)HttpRequest.Result.Success || code != 200)
        {
            status.Text = $"Download failed (result {result}, HTTP {code}). Use \"Choose local file\" instead.";
            pending = null; Refresh(); return;
        }
        if (pending == "nif")
        {
            using (var f = Godot.FileAccess.Open(Settings.DownloadedNifXml, Godot.FileAccess.ModeFlags.Write)) f.StoreBuffer(body);
            pending = "license";
            if (http.Request(NifLicenseUrl) != Error.Ok) OnHttp((long)HttpRequest.Result.Success, 200, headers, System.Array.Empty<byte>());
            return;
        }
        if (body.Length > 0)
            using (var f = Godot.FileAccess.Open("user://nifxml/LICENSE", Godot.FileAccess.ModeFlags.Write)) f.StoreBuffer(body);
        pending = null;
        nifPath = ProjectSettings.GlobalizePath(Settings.DownloadedNifXml);
        Refresh();
    }

    void OnStart()
    {
        bool hadSettings = Godot.FileAccess.FileExists(Settings.UserConfig);
        bool hadGameOption = System.IO.File.Exists(GameOptions.FilePath);
        var err = Settings.Save(Ms2.Ui.Launch.DataFolderLookup.ToSave(dataDir, Settings.CommonDataDir, Settings.CommonDataSource), showNifRow ? nifPath : null,
            IsFoundData ? Ms2.Ui.Launch.DataFolderLookup.Accepted(Settings.SavedDataDir) : null);
        if (err != Error.Ok) { status.Text = "Could not save the settings: " + err; return; }
        if (!hadSettings)
        {
            Settings.SaveQuickSetupState(Ms2.Ui.QuickSetupPlan.StateAfterStart(hadSettings, Settings.QuickSetupState));
            Settings.SaveNewsSeen(Ms2.Ui.Launch.WhatsNew.Newest);   // a new install has nothing that is new to it
        }
        if (DisplayServer.GetName() != "headless" && !Engine.IsEmbeddedInEditor())
        {
            int scr = GetWindow()?.CurrentScreen ?? -1;
            if (scr < 0 || scr >= DisplayServer.GetScreenCount()) scr = ScreenMode.Screen;
            var desk = DisplayServer.ScreenGetSize(scr);
            Settings.ApplyFirstRunUiScale(desk.X, desk.Y, DisplayServer.ScreenGetScale(scr),
                hasGameOptionFile: hadGameOption, hasSettingsFile: hadSettings);
        }
        GameOptions.Load();
        // the environment overrides the file; nothing to do for it here
        if (formCenter != null) { formCenter.QueueFree(); formCenter = null; }
        if (dirDialog != null) { dirDialog.QueueFree(); dirDialog = null; }
        if (fileDialog != null) { fileDialog.QueueFree(); fileDialog = null; }
        if (http != null) { http.QueueFree(); http = null; }
        if (GameOptions.LanguagePickNeeded) ShowLanguagePick(() => ThenQuickSetup(() => PrepareUiCode(true)));
        else ThenQuickSetup(() => PrepareUiCode(true));
    }

    /// <summary>Whether the first-run quick setup opens before login (pending, and a display to show it on).</summary>
    static bool QuickSetupDue() =>
        DisplayServer.GetName() != "headless" && Ms2.Ui.QuickSetupPlan.ShouldShow(Settings.QuickSetupState);

    /// <summary>The first-run quick setup when it is due, then <paramref name="next"/>; else <paramref name="next"/> at once.</summary>
    static void ThenQuickSetup(System.Action next)
    {
        if (!QuickSetupDue()) { next(); return; }
        Ui.QuickSetup.Open(next);
    }

    /// <summary>A start whose quick setup was left open in the last run.</summary>
    void QuickSetupThenUiCode() => ThenQuickSetup(() => PrepareUiCode(false));

    /// <summary>The language pick over the backdrop; the choice is saved with the data set (GameOptions.ConfirmLanguage), then <paramref name="next"/>.</summary>
    void ShowLanguagePick(System.Action next)
    {
        Control pick = null;
        pick = LanguagePick.Build(GameOptions.OfferedLanguages, GameOptions.PreselectedLanguage, lang =>
        {
            GameOptions.ConfirmLanguage(lang);
            pick.QueueFree();
            next();
        });
        AddChild(pick);
        StartGuard.PageShown(GetTree());
    }

    /// <summary>
    /// The UI code of this client: loaded when built, else built now on a worker thread (translating every UI movie's
    /// ActionScript and compiling it takes about 20 seconds). A failed build is logged and the game goes on: the movies
    /// then run in the interpreter. <paramref name="setup"/> (the player's start here, or a client whose UI code is not
    /// built: the first launch after an install) checks every cache file's body; a launch reads only their headers.
    /// </summary>
    void PrepareUiCode(bool setup)
    {
        var data = Settings.DataDir;
        var nif = Settings.NifXml;
        var servers = new UiCode.ServerFolders(ProjectSettings.GlobalizePath("user://" + Ms2.Ui.Launch.ServerList.DefaultFileName), Settings.CommonDataDir);
        if (backdrop == null)
        {
            backdrop = new StartupBackdrop(showProgress: true);
            AddChild(backdrop);
        }
        backdrop.ShowProgress(BuildingText, indeterminate: false);
        shownPhase = null;
        uiWords = shownWords = null;
        openedPacks = tipPacks = null;
        gpuDriver = PipelineWarmup.ReadAhead();
        RenderThreadFirst(true);
        // nothing of the client is read here: the picture is not drawn yet, and a slow disk or a virus scanner takes seconds over
        // the first files (4.5 s on a Windows machine of 4 processors). The worker makes no engine call: the per-install folder and
        // the build folders are read here, its log lines go through EngineCalls
        _ = UiCode.RootPath;
        _ = Precompiled.AssemblyDirs();
        string language = GameOptions.StringLanguage;
        uiBuild = System.Threading.Tasks.Task.Run(() =>
        {
            void progress(string phase, double f) { uiPhase = phase; uiFrac = f; }
            Ms2.Formats.Pack.PackSet packs = null;
            try { openedPacks = packs = Ms2.Formats.Pack.PackSet.Shared(data); }
            catch (System.Exception e) { EngineCalls.Warn("client files: " + e.Message); }
            if (packs != null)
            {
                uiWords = Ui.UiAssets.StringTable(packs, language);   // read here once for the whole UI, the status lines first
                World.FieldContents.ReadTips(packs, language);
                tipPacks = packs;
            }
            Ms2.Formats.Cache.CacheStore.CheckBodies = setup || !UiCode.Built(data);
            try
            {
            Ms2.UiGen.UiGenerator.Result r = null;
            // a build that fails (a full disk, a file another running game holds) leaves the rest of the setup to run
            try { r = UiCode.Built(data) ? null : UiCode.Build(data, servers, progress); }
            catch (System.Exception e) { EngineCalls.Warn("UI code build failed: " + e.GetBaseException().Message); }
            // its machine code, compiled ahead of time for this machine, so no dialog's first open waits for the JIT
            if (UiCode.Built(data))
            {
                progress("Compiling the UI code for this device", -1);
                double? s = Precompiled.Compile(UiCode.DllPath(data));
                if (s >= 0) EngineCalls.Print($"UI code precompiled in {s:F1} s");
            }
            // the UI's layouts, fonts and images, once per install (UiCode.Prune keeps them with their client)
            if (packs != null)
                try
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var built = DataCache.Build(packs, progress);
                    if (built.Count > 0) { EngineCalls.Print($"table cache built: {string.Join(", ", built)} in {sw.Elapsed.TotalSeconds:F1} s"); if (r == null) UiCode.Prune(data, servers); }
                    else if (Ui.PerfLog.On) EngineCalls.Print($"table cache: all current, checked in {sw.Elapsed.TotalMilliseconds:F0} ms");
                }
                catch (System.Exception e) { EngineCalls.Warn("table cache build failed: " + e.GetBaseException().Message); }
            // what earlier versions baked of the npcs' and players' animation, and their list of the lamps
            try { if (Ms2.Formats.Cache.OldBakes.Remove(UiCode.RootPath) is > 0 and var n) EngineCalls.Print($"old animation and lamp files removed: {n}"); }
            catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { EngineCalls.Warn("old animation and lamp files: " + e.Message); }
            try { UiCode.NoteUse(data, servers); }
            catch (System.Exception e) { EngineCalls.Warn("per-install files: the folder's use is not noted: " + e.GetType().Name); }
            uiFrac = -1;       // a full bar would stand still while the code is loaded and the driver asked
            UiCode.Bring(data);
            return r;
            }
            finally { Ms2.Formats.Cache.CacheStore.CheckBodies = false; }
        });
        SetProcess(true);
    }

    /// <summary>On Windows the engine's main thread goes before every other, but it waits for the render thread, which shares the
    /// processors with the build's workers as one of them: while they are all busy it goes first too.</summary>
    static void RenderThreadFirst(bool on)
    {
        if (!System.OperatingSystem.IsWindows() || RenderingServer.IsOnRenderThread()) return;
        RenderingServer.CallOnRenderThread(Callable.From(() => System.Threading.Thread.CurrentThread.Priority =
            on ? System.Threading.ThreadPriority.Highest : System.Threading.ThreadPriority.Normal));
    }

    public override void _Process(double delta)
    {
        if (uiBuild == null) return;
        bool ended = uiBuild.IsCompleted && gpuDriver.IsCompleted;      // before what the worker hands over: none of it is missed
        if (openedPacks is { } opened) { openedPacks = null; DataCache.ReadTables(opened, GameOptions.StringLanguage); }
        if (tipPacks is { } packs) { tipPacks = null; backdrop.SetTipPacks(packs); }
        if (!ended)
        {
            backdrop.SetProgress(uiFrac);
            string phase = uiPhase;
            var words = uiWords;
            if (!ReferenceEquals(phase, shownPhase) || !ReferenceEquals(words, shownWords))
            {
                shownPhase = phase;
                LoadStep.Set("setup: " + phase);
                shownWords = words;
                backdrop.SetPhase(phase == null ? Ms2.Formats.World.SetupTexts.Shown(BuildingText, words) : Ms2.Formats.World.SetupTexts.Shown(phase, words) + "...");
            }
            return;
        }
        var task = uiBuild;
        uiBuild = null;
        RenderThreadFirst(false);
        if (task.IsFaulted) GD.PushWarning("UI code build failed: " + task.Exception?.GetBaseException().Message);
        else if (task.Result is { } r)
        {
            GD.Print($"UI code built: {r.Bodies} bodies, {r.Distinct} distinct, {r.MoviesAllCompiled}/{r.MoviesWithCode} movies, " +
                     $"{r.DllBytes / 1048576.0:F1} MB, read {r.ReadSeconds:F1} s, translate {r.TranslateSeconds:F1} s, compile {r.CompileSeconds:F1} s" +
                     FallbackText(r));
            foreach (var e in r.Errors) GD.PushWarning("UI code: " + e);
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        LoadStep.Set("setup: hand-over");
        UiCode.Load(Settings.DataDir);
        if (StallRecorder.Enabled) StallRecorder.Note($"UiCode.Load {clock.Elapsed.TotalMilliseconds:0} ms");
        FileCacheStart.Begin(Settings.DataDir);
        bool warms = PipelineWarmup.Start(GetTree(), NextScene);   // the pipelines of the first field, once per install
        if (StallRecorder.Enabled) StallRecorder.Note($"PipelineWarmup.Start to {clock.Elapsed.TotalMilliseconds:0} ms");
        if (!warms) Continue();
    }

    /// <summary>The bodies built as version 3, by reason, for the build line (once, when the UI build finishes).</summary>
    static string FallbackText(Ms2.UiGen.UiGenerator.Result r)
    {
        if (r.Fallbacks.Count == 0) return "";
        var sb = new System.Text.StringBuilder("; as version 3: ");
        foreach (var f in r.Fallbacks) sb.Append(sb.Length > 16 ? ", " : "").Append(f.Key).Append(' ').Append(f.Value);
        return sb.ToString();
    }

    /// <summary>To the game flow (the launcher); a census run (tools/perfgate/census.sh) goes to the offline field instead,
    /// with no login and no connection.</summary>
#if MS2_TESTHOOKS
    static string NextScene => Tests.GpuCensus.Active ? "res://ui/hud.tscn" : "res://flow/flow.tscn";
#else
    const string NextScene = "res://flow/flow.tscn";
#endif
    void Continue() => GetTree().ChangeSceneToFile(NextScene);
}

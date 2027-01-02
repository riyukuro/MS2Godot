using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Contracts;

namespace Ms2Godot.Ui;

/// <summary>
/// The first UI scene (UISceneLogin, 0x6200009): the login backdrop (the month's background movie), the scene's own
/// movie (uiscenelogin: logo, rating marks, loading bar, the bottom left buttons) with UISceneLogin's C++ side
/// (<see cref="SceneLoginController"/>), and the login dialog, run from its own movie (uilogindialog) with UILoginDialog's
/// C++ side (<see cref="LoginDialogController"/>), which the scene opens once its load progress is full. Enter and Tab go to the movie as the client's
/// vfunc_13 sends them; the Login button fades the scene's movie and pops the dialog down (UISceneLogin::FUN_141acfad0), and
/// the dialog's popdown end raises the contract callback for the flow.
/// Args after `--`: --shots DIR saves login_default.png and, with --type ID, login_id_typed.png (the id typed into the
/// focused id field) and login_password_typed.png (Tab, then a password), then quits; with --resize WxH the window is then resized and a third shot taken.
/// </summary>
public partial class LoginScene : Control, ILanguageScene
{
    UiAssets assets;
    LoginBackdrop background;
    MovieDialog sceneMovie, dialog, serverListDialog;
    UiModel model;
    Vector2 window;
    public readonly LoginDialogController Controller = new();
    public readonly SceneLoginController Scene = new();
    /// <summary>UIServerListDialog (0x4ef0, uiserverlistdialog.cpp) when open over the login backdrop.</summary>
    public ServerListDialogController ServerList { get; private set; }
    /// <summary>True while the server list dialog is shown on screen.</summary>
    public bool ServerListOpen => MovieDialog.IsViewShown(serverListDialog) && ServerList != null;
    string shotDir, typeId;
    Vector2I? resizeTo;
    int frames;

    /// <summary>Begins to read the picture for a start that goes straight to this screen, while the other layers load.</summary>
    internal static void Prepare()
    {
        if (string.IsNullOrEmpty(Settings.DataDir) || string.IsNullOrEmpty(Flow.GameFlow.SelectedLoginBgDay)) return;
        try
        {
            var ahead = new UiAssets(PackSet.Shared(Settings.DataDir).Plain);
            AtlasCache.ReadsAhead(ahead.Packs);         // opens the cache here, before the workers read in it
            LoginPicture.Of(ahead, LoginBackground.MovieName(Flow.GameFlow.SelectedLoginBgDay));
            LauncherScene.LeaveAssets(ahead);
        }
        catch (Exception e) { GD.PushWarning("login: the client's data cannot be opened: " + e.Message); }
    }

    /// <summary>The scene runs at interface size 1, whatever the player's option (UISceneLogin::vfunc_48 @0x141acece0,
    /// uiscenelogin.cpp:157: FUN_141adbe00(1.0f)); the game scene sets the player's again (HudScene.ApplyPlayerScale).</summary>
    public override void _EnterTree()
    {
        LobbyLayout.UseWindowPixels(this);
        UiScale.SetOptionScale(1f);
        UiScale.SetLobby(false);
    }

    public override void _Ready()
    {
        (kept, typed) = (typed, null);
        (Scene.PassportTried, ticketTried) = (ticketTried, false);
        var args = TestHooks.Args();
        Color clear = new Color(0.1f, 0.1f, 0.12f);
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == Flag.SHOTS) shotDir = args[i + 1];
            if (args[i] == Flag.CLEAR) clear = Color.FromHtml(args[i + 1]);
            if (args[i] == Flag.TYPE) typeId = args[i + 1];
            if (args[i] == Flag.RESIZE && args[i + 1].Split('x') is [var w, var h] && int.TryParse(w, out int rw) && int.TryParse(h, out int rh)) resizeTo = new Vector2I(rw, rh);
        }
        var data = Settings.DataDir;
        if (string.IsNullOrEmpty(data)) { GD.PushError("Set MS2_DATA (the client's Data folder), or fill in local.cfg."); GetTree().Quit(2); return; }

        var packs = PackSet.Shared(data);
        // this page takes the account's password: its texts and pictures are the player's own files', never a server's data pack's
        assets = LauncherScene.TakeAssets(packs.Plain) ?? new UiAssets(packs.Plain);
        window = GetViewportRect().Size;        // window pixels (LobbyLayout.UseWindowPixels)
        RenderingServer.SetDefaultClearColor(clear);

        MouseFilter = MouseFilterEnum.Ignore;   // the movie view takes the mouse as unhandled input
        StartArts();
        AddBackground(window, args.Contains(Flag.FLOW_SHOTS) || shotDir != null);
        Controller.RegionCode = Ms2.Formats.Options.GameOptionLocale.RegionCode(LobbyFeatures.RegionOf(packs));
        Controller.Connect += () => GD.Print("login: OnConnect");
        // UILoginDialog::OnConnect: the scene's movie and the dialog fade and pop down; the dialog's popdown end connects
        Scene.BindLoginDialog(Controller, DialogConnect);
        Controller.SaveIdChanged += saved => GameOptions.Current.ConnectOption.SaveUserName = saved;   // CGameOption's flag byte (+0x30 of the connect block)
        // SendLoginRequest stores the locale name box into the options first (SetLoginByLocaleName, uilogindialog.cpp:208-216), while the dialog is up
        Controller.Connect += () => GameOptions.RememberLoginByLocaleName(Controller.LocaleName);
        // the box unchecked (uilogindialog.cpp:355-387): one button, and its answer (FUN_1419e2690) checks it again. The client's
        // text is in its code, in Korean only; this is ours
        Controller.LocaleNameRequired += () =>
        {
            MessageBoxLayer.Ensure(this);
            MessageBoxQueue.ShowWithCallback("You must log in with a locale account.", 0, (_, _) => { Controller.SelectLocaleName(); return true; });
        };
        Controller.Failed += DrawingChanged;
        model = StreamerView.Model(new UiModel(GameTables.Shared(assets.Packs, assets.Language)));
        AddScene();
        AskForRegister();
        AskForData();
        FrontEndPadWatch.Attach(this);
        StreamerModeBadge.Ensure(this);
        if (Settings.UpdateCheck) AddChild(new UpdateNoticeBanner { Name = "UpdateNoticeBanner" });
        GameUpdate.PageShown(this, quiet: true);
        Settings.StreamerModeChanged += OnStreamerModeChanged;
        // the client sizes every movie to the back buffer: on a window resize the backdrop runs onResize
        // (GFxMovieBackground::vfunc_16) and the open dialogs align again (UIDialog::vfunc_43 -> alignment)
        GetViewport().SizeChanged += QueueRelayout;
        UiScale.Changed += QueueRelayout;
        LobbyArt.Prepare(packs, GetWindow());       // the character list stands with the characters
        TellTime("screen");
    }

    public override void _ExitTree()
    {
        GameUpdate.PageLeft();
        kept = Controller.Kept = null;   // a password in them goes with the scene
        EndRegister();
        EndData();
        Settings.StreamerModeChanged -= OnStreamerModeChanged;
        CloseServerList();
        GetViewport().SizeChanged -= QueueRelayout;
        UiScale.Changed -= QueueRelayout;
        // the login backdrop and dialog art are not kept past the scene
        LoginPicture.KeepForNext(GetTree());
        titleArt.LetGo();
        dialogArt.LetGo();
        assets?.ReleaseKeptAtlases();
    }

    void OnStreamerModeChanged(bool on)
    {
        if (on && dialog != null && Controller.Host?.Entity != null)
        {
            if (Controller.Native is { } form) form.ForgetName();
            else if (Controller.Host.Child("m_inputID") is { } idField) Controller.Host.Set(idField, "text", "");
        }
        Controller.IdHidden = false;
        if (ServerList != null && !ServerList.IsClosed) ServerList.BuildServerList();
        accountPage?.StreamingChanged();
    }

    bool relayoutQueued;
    void QueueRelayout()
    {
        if (relayoutQueued) return;
        relayoutQueued = true;
        CallDeferred(MethodName.Relayout);
    }

    /// <summary>The backdrop fitted again; the dialog gets the new stage and aligns again (UIDialog::vfunc_43 -> alignment).</summary>
    void Relayout()
    {
        relayoutQueued = false;
        if (!IsInsideTree()) return;
        window = GetViewportRect().Size;
        background?.Fit(window);
        sceneMovie?.Relayout(window);
        dialog?.Relayout(window);
        RelayoutPhone();
        serverListDialog?.Relayout(window);
        RelayoutRegister();
    }

    /// <summary>
    /// The backdrop (LoginBackground): this month's movie from table/loginbgbgm.xml, picked at random as the client does,
    /// or the month's first one for shots (repeatable). Shots show it settled: the title on its last frame, the intro gone.
    /// </summary>
    void AddBackground(Vector2 window, bool forShots)
    {
        var url = Flow.GameFlow.SelectedLoginBgDay;
        if (string.IsNullOrEmpty(url) && assets.Packs.Exists("Xml", "table/loginbgbgm.xml"))
            url = LoginBackground.Select(assets.Table("table/loginbgbgm.xml"), Flow.GameFlow.LoginMonth(), n => forShots ? 0 : (int)(GD.Randi() % (uint)n));
        settled = forShots;
        picture = LoginPicture.Of(assets, LoginBackground.MovieName(url));
        if (picture == null) { NoTitle(); return; }
        // the launcher has shown it, or the start has read it by now; else the form does not wait for it
        if (picture.Ready || forShots) ShowBackground();
        else _ = ShowLater();
    }

    LoginPicture picture;
    bool settled;

    async System.Threading.Tasks.Task ShowLater()
    {
        try { await picture.Wait(); }
        catch (Exception) { }       // told where it is shown
        if (IsInstanceValid(this) && IsInsideTree() && background == null) ShowBackground();
    }

    void ShowBackground()
    {
        if ((background = LoginBackdrop.Of(picture, assets)) == null) { NoTitle(); return; }
        background.Fit(window);
        AddChild(background);
        MoveChild(background, 0);
        background.Play(settled, SendTitleEvent);
    }

    /// <summary>No picture at all: the start that waits for its title (<see cref="SceneLoginController.Passport"/>) goes on without.</summary>
    void NoTitle() => Callable.From(() =>
    {
        if (!IsInsideTree()) return;
        Scene.BackgroundEvent(Ms2.Ui.LoginTitleEvents.ShowTitle);
        Scene.BackgroundEvent(Ms2.Ui.LoginTitleEvents.EndShowTitle);
    }).CallDeferred();

    FrontEndOptions options;
    /// <summary>The options dialog of this scene, null until the first OnGameOption.</summary>
    public FrontEndOptions Options => options;

    /// <summary>OnGameOption (FUN_1418fc760, uichatballoon.cpp:462-476, from UISceneLogin::vfunc_28, uiscenelogin.cpp:288):
    /// OpenDialog(0x4ef3), simple in this scene (0x6200009).</summary>
    void OpenGameOption()
    {
        if (options == null)
        {
            AddChild(options = new FrontEndOptions(assets, global::Ms2Godot.Flow.GameFlow.SceneIdFor(global::Ms2Godot.Flow.GameFlow.State.Login)) { WindowsChanged = DrawingChanged });
        }
        options.Open();
    }

    /// <summary>Ours: a language switch builds the login screen again in the new language, with what was typed (the tables take a
    /// while the first time, and the player may type meanwhile).</summary>
    public void ReloadForLanguage()
    {
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        typed = DialogOpen ? Controller.Typed() : kept;
        ticketTried = Scene.PassportTried;
        var tree = GetTree();
        // whichever scene comes: a change asked for in the same frame replaces the reload, and nobody would take them
        tree.SceneChanged += DropCarried;
        if (tree.ReloadCurrentScene() != Error.Ok) DropCarried();
    }

    /// <summary>From the login screen a language switch ends to the one it opens, for that change only (<see cref="DropCarried"/>):
    /// what was typed, and whether the launcher's ticket was already used. Taken by <see cref="_Ready"/>.</summary>
    static LoginDialogController.Input? typed;
    static bool ticketTried;

    static void DropCarried()
    {
        ((SceneTree)Engine.GetMainLoop()).SceneChanged -= DropCarried;
        (typed, ticketTried) = (null, false);
    }

    /// <summary>What the last build of this screen held, until the login dialog gets it.</summary>
    LoginDialogController.Input? kept;

    public bool LanguageReloadHeld => Controller.Connecting || ServerListOpen || accountPage != null || ServerDataLayer.IsOpen || RestartBoxLayer.IsOpen || ILanguageScene.Held(options);

    /// <summary>
    /// The scene's movie over the backdrop. vfunc_49 (entering the scene) starts the progress; the backdrop is already
    /// loaded, so the load runs vfunc_60 (the title shown, the backdrop on to endTitleAni). vfunc_55 (bit 1) comes when
    /// the login field is loaded (OnLoadComplete's WorldService::FUN_141bcfbd0, state 4); the backdrop is that field here.
    /// </summary>
    void AddScene()
    {
        var packs = assets.Packs;
        Scene.IsFeatureEnabled = id => id >= 1 && id <= FeatureTable.Names.Length && LobbyFeatures.IsEnabledByName(packs, FeatureTable.Names[id - 1]);
        // without a picture, or before it is there, the screen goes on all the same: the login does not wait for it
        Scene.BackgroundGotoAndPlay = label => background == null || background.GotoAndPlay(label);
        Scene.OpenLoginDialogs += OpenLoginDialog;
        Scene.GameExit += ShowGameExitBox;
        Scene.GameOption += OpenGameOption;
        // STILL-OPEN: mode select scene (0x6200085) is gated on feature 0xd8 (MushKingRoyaleModeSelect, False on KMS restore and GMS2).
        Scene.Prev += () => GD.Print("login: OnPrev (the mode select scene 0x6200085 is gated off by feature 0xd8)");
        // the launcher ticket's start (the Nexon platform's): no login dialog; the hidden movie's OnEndPopdown connects to the
        // configured server (UISceneLogin::OnEndPopdown, uiscenelogin.cpp:481-486) and the flow sends the ticket login
        Scene.Passport = Flow.GameFlow.PassportStart;
        Scene.Connected = () => Net.LiveSession.Instance?.LoginConnected == true;
        if (Scene.Passport) Scene.EndPopdown += PassportConnect;
        Scene.Enter();
        Scene.BackgroundLoaded();
        Scene.Region = LobbyFeatures.RegionOf(packs);
        AddChild(sceneMovie = NewTitle());
        Scene.SceneShown();
    }

    /// <summary>UILoginDialog::OnEndPopdown(1) (uilogindialog.cpp:190-201): the popdown ended; the flow connects and logs in.</summary>
    void DialogConnect()
    {
        GD.Print("login: the login dialog popped down; connect");
        UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
    }

    internal void PassportConnect()
    {
        if (ServerDataLayer.IsOpen || RestartBoxLayer.IsOpen) { GD.Print("login: a wait for the server is open; the ticket login waits for its end"); return; }
        GD.Print("login: the scene's movie hid; the ticket login connects");
        UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
    }

    /// <summary>True once the login dialog 0x4e22 was opened (the passport start opens none).</summary>
    public bool DialogOpen => dialog != null;

    /// <summary>
    /// The background title's frame scripts (<see cref="Ms2.Ui.LoginTitleEvents"/>) as its playhead reaches them: showTitle and
    /// endShowTitle to UISceneLogin::vfunc_61 (uiscenelogin.cpp:243-255), on every start, as Background.onDispathEvent passes
    /// them on. The id and password start has shown the title already (vfunc_60), so its showTitle finds the movie shown.
    /// </summary>
    void SendTitleEvent(string ev, int frame)
    {
        if (!IsInsideTree()) return;
        if (Ms2Godot.Net.LiveSession.LiveCheck) GD.Print($"login: title {ev} at frame {frame + 1}");
        Scene.BackgroundEvent(ev);
    }

    /// <summary>OpenLoginDialogs (uiscenelogin.cpp, @0x141acfa00): the login dialog 0x4e22 over the scene's movie.</summary>
    void OpenLoginDialog()
    {
        if (dialog != null) return;
        string saved = GameOptions.Current.ConnectOption.UserName ?? "";   // OnLoadComplete: no id given at start-up, so GameOption's saved id
        Controller.SavedId = Ms2.Formats.Options.StreamerMode.LoginSavedId(saved, Settings.StreamerMode);
        Controller.SavedIdHidden = Controller.SavedId != saved;
        Controller.Kept = kept;
        kept = null;
        AddChild(dialog = NewLoginDialog());
        TellTime("form");
    }

    /// <summary>OnGameExit (FUN_1418fc760, uichatballoon.cpp:467): FUN_140d73bc0(0x288 s_msg_game_over, 0x17, 0, "gameexit");
    /// the message box layer's yes answer quits (GameFlow).</summary>
    void ShowGameExitBox() =>
        Ms2.Ui.Hud.QuitFlow.ShowExitConfirm(new GameStrings(assets.Packs, assets.Language).Common());

    /// <summary>
    /// Opens UIServerListDialog (0x4ef0, uiserverlistdialog.cpp) over the login backdrop, wiring its banner
    /// (UIBannerAdvertisingDialog 0x4eca, uiserverlistdialog.cpp:355, :446) through <see cref="MessageBoxLayer"/>.
    /// </summary>
    public ServerListDialogController OpenServerList(Ms2.Net.Packets.ServerList list, bool showDialog,
        Action<string, int, int, string, ushort> onConnect, Action onEnterCharacters, Action onBackToLogin)
    {
        CloseServerList();
        var saved = GameOptions.Current.ConnectOption;
        var c = new ServerListDialogController
        {
            ServerName = saved.WorldName ?? "",
            SavedChannel = saved.ChannelNumber,
            ShowServerList = showDialog,
            ShowBannerAdvertising = () => MessageBoxLayer.Ensure(this).OpenBannerAdvertising(),
            HideBannerAdvertising = () => MessageBoxLayer.Instance?.ReleaseBannerAdvertising(),
            GameExit = ShowGameExitBox,
            GameOption = OpenGameOption,
            CloseGameOption = () => options?.Close(),
            SaveChannel = GameOptions.RememberChannel,
            ShowMessageBox = text =>
            {
                MessageBoxLayer.Ensure(this);
                MessageBoxQueue.Show(MessageBoxQueue.Create(0, text, null, ""));
            },
            ConnectRequested = onConnect,
            EndPopdownToCharacters = onEnterCharacters,
            EndPopdownToLogin = onBackToLogin,
            StreamerMode = static () => Settings.StreamerMode,
        };
        c.ReceiveServerList(list);
        if (Ms2Godot.Net.LiveSession.LiveCheck)
            GD.Print("server list type " + LobbyFeatures.ServerType + " (live name); feature levels stay the start type's: " + LobbyFeatures.StartServerType
                + "; DirectQuestFindParty " + (LobbyFeatures.IsEnabled(assets.Packs, FeatureTable.Names[0xdc - 1]) ? "on" : "off"));
        ServerList = c;
        if (dialog != null) dialog.Visible = false;
        NeedMovieCode();
        serverListDialog = new MovieDialog(assets, c, model, GetViewportRect().Size);
        AddChild(serverListDialog);
        return c;
    }

    /// <summary>Closes UIServerListDialog (0x4ef0), releasing its banner reference (uiserverlistdialog.cpp:446).</summary>
    public void CloseServerList()
    {
        if (ServerList != null && !ServerList.IsClosed) ServerList.Close();
        if (serverListDialog != null)
        {
            serverListDialog.Host.Unload();
            serverListDialog.QueueFree();
            serverListDialog = null;
        }
        ServerList = null;
    }

    /// <summary>Restores the login dialog after returning from UIServerListDialog (uiserverlistdialog.cpp:415-418, :712-715).</summary>
    public void ShowLoginDialog()
    {
        if (dialog != null) dialog.Visible = true;
    }

    /// <summary>
    /// The login background as it is when the character select opens over it: the login dialog gone (the client
    /// pops it down before the list opens), one frame drawn, then kept.
    /// </summary>
    public async System.Threading.Tasks.Task<Texture2D> CaptureBackdrop()
    {
        if (dialog != null) dialog.Visible = false;
        if (serverListDialog != null) serverListDialog.Visible = false;
        FollowRegister();
        // a frame without the dialogs (DrawnFrame); none drawn (headless, minimized) or the scene gone: no backdrop
        bool drawn = await DrawnFrame.Next(GetTree());
        if (!drawn || !IsInstanceValid(this) || !IsInsideTree()) return null;
        return await KeptFrame.OfScreen(this);
    }

    /// <summary>
    /// UISceneLogin::vfunc_13: Escape skips the title. UILoginDialog::vfunc_13 (uilogindialog.cpp:310-327): Enter ->
    /// onEnterKey, Tab -> onTabKey, ahead of the movie.
    /// </summary>
    public override void _Input(InputEvent e)
    {
        FrontEndPadWatch.OnInput(this, e);
        var vp = GetViewport();   // taken before the dispatches, which can change the scene
        if (ServerDataLayer.IsOpen && !RegisterCovered) return;      // the layer has the keys
        if (accountPage != null)
        {
            if (e is InputEventKey { Pressed: true } typed && !RegisterCovered && accountPage.Pressed(typed)) vp.SetInputAsHandled();
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && Scene.EscapePressed())
        {
            if (IsInstanceValid(vp)) vp.SetInputAsHandled();
            return;
        }
        if (ServerListOpen)
        {
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter } && ServerList.EnterKey())
            {
                if (IsInstanceValid(vp)) vp.SetInputAsHandled();
            }
            return;
        }
        if (!MovieDialog.IsViewShown(dialog)) return;
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode == Key.Enter) { if (PasswordNext) Controller.TabKey(); else Controller.EnterKey(); if (IsInstanceValid(vp)) vp.SetInputAsHandled(); }
            else if (k.Keycode == Key.Tab) { Controller.TabKey(); if (IsInstanceValid(vp)) vp.SetInputAsHandled(); }
        }
    }

    /// <summary>Enter of the screen's own keyboard in the id while there is no password yet goes on to the password, which that
    /// keyboard covers: a login would only be refused.</summary>
    bool PasswordNext => SystemKeyboard.Height > 0f && Controller.Password.Length == 0 && Controller.Id.Length > 0
        && As3View.FocusedInputField(out _) != null && !Controller.InPassword;

    public override void _Process(double delta)
    {
        Scene.Tick();       // UISceneLogin::vfunc_15
        FollowKeyboard();
        Controller.FollowHiddenId();
        FollowRegister();
        if (shotDir == null) return;
        frames++;
        if (frames == 90) Save("login_default.png");
        if (frames == 91 && typeId != null)
            Type(typeId);            // into the id field initData focused
        if (frames == 120 && typeId != null)
        {
            Save("login_id_typed.png");
            Controller.TabKey();                 // to the password field (its TextField takes the focus when it draws)
        }
        if (frames == 125 && typeId != null)
            Type("secret");
        if (frames == 135 && typeId != null)
        {
            // a click on the Login button (window pixels)
            var at = new Vector2(640, 670);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at });
        }
        if (frames == 140)
        {
            if (typeId != null) Save("login_password_typed.png");
            if (resizeTo == null) GetTree().Quit();
            else GetWindow().Size = resizeTo.Value;          // the window resized after the scene is up
        }
        if (frames == 170) { Save($"login_resized_{resizeTo?.X}x{resizeTo?.Y}.png"); GetTree().Quit(); }
    }

    /// <summary>Keys as the window sends them: each character's key event (keycode and unicode) down and up through the
    /// engine's input, the path a keyboard takes.</summary>
    static void Type(string text)
    {
        foreach (var ch in text)
        {
            var key = char.IsAsciiLetter(ch) ? (Key)char.ToUpperInvariant(ch) : char.IsAsciiDigit(ch) ? (Key)ch : Key.None;
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = ch, Pressed = true });
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        }
    }

    void Save(string name)
    {
        DirAccess.MakeDirRecursiveAbsolute(shotDir);
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(System.IO.Path.Combine(shotDir, name));
        GD.Print("saved " + name + $" (id \"{Controller.Id}\", password {Controller.Password.Length} chars)");
    }
}

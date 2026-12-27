using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.Look;
using Ms2Godot.Net;
using Ms2Godot.Ui.Contracts;
using Ms2Godot.Ui.Create;
using Ms2.Ui;

namespace Ms2Godot.Ui;

/// <summary>
/// Character select as CSceneStateMulti runs it in select mode, without a server. The field is the lobby map of the
/// selected character's job (EnterSelectMode: GetSelectMapForSelectedJob, LobbyFieldTable::GetSelectMap of the
/// character's job group, job 1's map with no character), the camera its Camera0 entity, and the selected character
/// stands at its spawn point dressed in its equips (UICharacterListDialog::PreviewCharacter -> FUN_14107b7e0).
/// uicharacterlistdialog runs on top as the client's own movie with UICharacterListDialog's C++ side
/// (<see cref="CharacterListController"/>), filled from the game flow's list (the stub list when the scene runs alone).
/// Selecting another character goes through OnSelectCharacter -> EnterSelectScene -> EnterSelectMode -> LoadMap of the
/// new character's select map; the preview follows once the map is in (CSceneStateMulti vfunc_1 ->
/// PreviewSelectedCharacter). As the restored client shows it: on the same map the field stays and only the character
/// is swapped (a hard cut); on another map the old frame crossfades into the new field; the selected row again does nothing.
/// The movie's Start, a double click and Enter (vfunc_13 -> onEnterKey) start the game (OnGameStart) or begin character
/// creation on an empty slot (OnCreatePC). The list takes no keys (CharacterList.configUI preventKeyInput).
/// Args after `--`: --shots DIR renders shots and quits; with --resize WxH the window is resized after the first shot and
/// a second one taken; --limit N sets the account's character limit (CharMaxCount), 6 without it or a live session.
/// </summary>
public partial class CharacterListScene : LobbyFieldScene, ILanguageScene
{
    PackSet uiPacks;
    CreateTables tables;
    UiAssets assets;
    LobbyCharacterData data;
    CanvasLayer layer;
    MovieDialog dialog;
    CharacterListController controller;
    /// <summary>The dialog of the scene a map change left; the new one carries its state (the client keeps the dialog open).</summary>
    static CharacterListController carried;
    /// <summary>The dialog's m_1a0 and m_198 as the client keeps them: CUIService makes the one UICharacterListDialog at startup
    /// (uiservice.cpp:2383), whose constructor reads the options' CharSN and CharName (:554-555); then each preview's
    /// SelectCharacter (:1263-1267) takes its id and empties the name. Null until the options are read.</summary>
    static string lastSn, lastName;

    static void SeedSaved()
    {
        if (lastSn != null) return;
        var c = GameOptions.Current.ConnectOption;
        lastSn = c.CharSN == 0 ? "" : c.CharSN.ToString(System.Globalization.CultureInfo.InvariantCulture);
        lastName = c.CharName ?? "";
    }

    /// <summary>UICharacterListDialog::SelectCharacter (uicharacterlistdialog.cpp:1263-1267) outside the dialog: the create
    /// answer selects the new character (mode 1, :920-930), which the next list starts from.</summary>
    public static void SelectCharacter(CharacterEntry e)
    {
        SeedSaved();
        lastSn = e.User.CharacterId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        lastName = "";
        Flow.Session.SelectedIndex = Flow.Session.List().IndexOf(e);
        pendingBurningPopup = e.User.CharacterId;   // :932, ShowBurningLevelupPopup(id) once the list is up
    }

    /// <summary>The character whose burning level-up pick box (ShowBurningLevelupPopup) the next list shows: the create answer's
    /// mode 1 shows it right after SelectCharacter; here the list is built on the lobby scene that follows.</summary>
    static long? pendingBurningPopup;

    /// <summary>The row the dialog's RefreshLobby selects from <see cref="lastName"/> / <see cref="lastSn"/>. In the client that
    /// selection's OnSelectCharacter loads the select map and previews the character; here the scene loads the map and
    /// previews before the dialog is built, so it starts from the same row.</summary>
    static void SelectSavedRow()
    {
        SeedSaved();
        var list = Flow.Session.List();
        SortSaved(list);
        Flow.Session.SelectedIndex = list.Count == 0 ? 0 : CharacterListController.SavedRow(list.Count, i => list[i].User.Name,
            i => list[i].User.CharacterId.ToString(System.Globalization.CultureInfo.InvariantCulture), lastName, lastSn);
    }
    static readonly List<CharacterEntry> sortScratch = new();
    static readonly List<ulong> orderScratch = new();

    /// <summary>SortCharacters (uicharacterlistdialog.cpp:1226-1260, from RefreshLobby :1349) over the flow's list (the client's
    /// m_1a8): the order the option file's connect CharList saved.</summary>
    static void SortSaved(List<CharacterEntry> list) =>
        CharacterListController.SortCharacters(list, e => (ulong)e.User.CharacterId, GameOptions.Current.ConnectOption.CharList, sortScratch);

    /// <summary>UICharacterListDialog::vfunc_4 (uicharacterlistdialog.cpp:821-838): as the dialog closes, the ids of the dialog's
    /// own characters (m_1a8, the arrows' swaps included) go to the option file's connect CharList, and both files are written
    /// (FUN_141260cb0). A map change keeps the dialog open (the carried controller), so it writes nothing. The dialog's rows,
    /// not the flow's list: a server list login puts its new list, in the server's order, there before this scene leaves.</summary>
    static void SaveOrder(CharacterListController dialog)
    {
        orderScratch.Clear();
        foreach (var r in dialog.Characters)
            if (r != null && ulong.TryParse(r.CharSN, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ulong id))
                orderScratch.Add(id);
        GameOptions.RememberCharacterOrder(orderScratch);
    }

    /// <summary>The character previewed in this scene, null for none.</summary>
    string previewSn;
    int? limitArg;
    ModelBuilder builder;
    int mapId;
    string shotDir;
    Vector2I? resizeTo;
    bool enterShots;
    int frames;

    /// <summary>The scene's UICharacterListDialog, null before the list is built.</summary>
    public CharacterListController Controller => controller;

    /// <summary>The list is built and takes input (no lobby change under way).</summary>
    public bool ListReady => controller != null && controller.InputOn && !controller.Selecting;

    /// <summary>The row the movie's list has selected.</summary>
    public int ListIndex => controller?.ListIndex ?? -1;

    /// <summary>A click on row <paramref name="row"/>: the list's selectedIndex set as CLIK's itemClick sets it (INDEX_CHANGE -> onChangeCharacter).</summary>
    public void SelectRow(int row)
    {
        if (controller?.Native is { } n) { n.Pick(row); return; }
        if (controller?.Host is not { } h || h.Get(h.Entity, "m_charlist") is not { } list) return;
        h.Set(list, "selectedIndex", row);
    }

    /// <summary>Steps the selected character row by <paramref name="delta"/> (-1 up, +1 down), including the empty create slot.</summary>
    public bool PadStepRow(int delta)
    {
        if (!ListReady || delta == 0) return false;
        if (controller.Native is { } n) return n.Step(Math.Sign(delta));
        int slots = controller.Characters.Count < controller.CharacterLimit
            ? controller.Characters.Count + 1
            : controller.Characters.Count;
        int maxRow = Math.Min(controller.CharacterRows, slots) - 1;
        if (maxRow < 0) return false;
        int cur = ListIndex;
        int next = cur < 0 ? 0 : Math.Clamp(cur + delta, 0, maxRow);
        if (next == cur) return false;
        SelectRow(next);
        return true;
    }

    /// <summary>The window point at the middle of row <paramref name="row"/>'s renderer (stage origin at UiScale.MovieOrigin, the
    /// stage at UiScale.For of the window), for a scripted mouse click; null without that row.</summary>
    public Vector2? RowPoint(int row)
    {
        if (controller?.Native != null)
            return dialog?.View?.Native switch
            {
                Native.CharacterListCanvas c => c.RowPoint(row),
                Native.PhonePageCanvas { Page: Ms2.Ui.Hud.PhoneCharacterListWindow p } => p.PointOf(row) is { } at ? new Vector2(at.X, at.Y) : null,
                _ => null,
            };
        if (controller?.Host is not { } h || h.Invoke(h.Entity, "getCharacterRenderer", row) is not Ms2.Avm2.Flash.AsDisplayObject r) return null;
        var b = r.GetBounds(null);
        return UiScale.MovieOrigin + new Vector2((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2)) * UiScale.For(GetViewport().GetVisibleRect().Size);
    }

    /// <summary>The window point on the picked row's arrow in the list drawn by the engine, for a scripted click; null where it cannot be pressed.</summary>
    internal Vector2? ArrowPoint(bool down) => (dialog?.View?.Native as Native.CharacterListCanvas)?.ArrowPoint(down);

    /// <summary>The movie's OnGameStart for character <paramref name="sn"/>, as its Start button sends it (clickStart), for scripted
    /// runs: also while a selection is being handled, when the movie's own button takes no mouse. False while the scene has no
    /// dialog yet (its field still loading).</summary>
    public bool SendGameStart(string sn) => controller?.Host?.Entity != null && controller.OnCallback("OnGameStart", new object[] { sn });

    /// <summary>The movie's Start button (onClickStart), as a click on it.</summary>
    public void ClickStart() { if (controller?.Native is { } n) n.Start(); else if (controller?.Host is { } h) h.Invoke(h.Entity, "onClickStart", (object)null); }

    public override void _EnterTree()
    {
        base._EnterTree();
        LobbyLayout.UseWindowPixels(this);
        // entering the lobby sets interface size 1 (UISceneLobby::vfunc_48 @0x141acdaf0, uiscenelobbyselect.cpp:209); a map
        // change of the open lobby only loads the field again and keeps the size
        if (!reselecting) UiScale.SetOptionScale(1f);
        UiScale.SetLobby(true);
        FrontEndPadWatch.Attach(this);
        Net.ProfileImageService.Images.Ready += ProfileImageReady;
        if (Net.LiveSession.Instance is { } session)
        {
            (burningSession = session).LobbyBurningLevelupPicked += OnBurningLevelupPicked;
            session.LobbyMap.Changed += OnLobbyMapChanged;
        }
        Settings.StreamerModeChanged += OnStreamerModeChanged;
        StreamerModeBadge.Ensure(this);
    }

    public override void _ExitTree()
    {
        Settings.StreamerModeChanged -= OnStreamerModeChanged;
        if (controller != null && carried != controller) SaveOrder(controller);
        if (layer != null)
        {
            GetViewport().SizeChanged -= QueueRelayout;
            UiScale.Changed -= QueueRelayout;
        }
        Net.ProfileImageService.Images.Ready -= ProfileImageReady;
        if (burningSession != null)
        {
            burningSession.LobbyBurningLevelupPicked -= OnBurningLevelupPicked;
            burningSession.LobbyMap.Changed -= OnLobbyMapChanged;
        }
        burningSession = null;
        base._ExitTree();       // the art stays for the lobby's next scene; the field lets go of it (LobbyArt.Release)
    }

    void OnStreamerModeChanged(bool _)
    {
        if (!IsInsideTree() || layer == null || controller == null) return;
        dialog?.QueueFree();
        BuildList(false, false);
        controller.FadeInComplete();
    }

    /// <summary>The option "Original windows" or the screen changed: the open list in the window that is chosen now, with everything it had
    /// under way. A list that is leaving, or that waits for its next scene, stays: that scene opens the chosen one.</summary>
    void DrawingChanged()
    {
        ListAgain();
        NoticeAgain();
    }

    void ListAgain()
    {
        if (!IsInsideTree() || layer == null || controller is not { Occupied: false } old || dialog == null || !IsInstanceValid(dialog)) return;
        if (!LobbyArt.Outdated(dialog, WindowLook, GetWindow())) return;
        bool input = old.InputOn;
        carried = old;
        dialog.QueueFree();
        BuildList(true, false);
        if (input) controller.FadeInComplete();
    }
    void QueueDrawingChanged() => Callable.From(DrawingChanged).CallDeferred();

    /// <summary>UICharacterListDialog's UIUGCEventDispatcher listener (<see cref="CharacterListController.OnProfileImage"/>):
    /// the character's row gets GetProfileImagePath(key, 1).</summary>
    void ProfileImageReady(long characterId, string key) =>
        controller?.OnProfileImage(characterId, Net.ProfileImageService.Images.ProfileImagePath(key, true));

    static CharacterEntry Selected()
    {
        var list = Flow.Session.List();
        int i = Flow.Session.SelectedIndex;
        return i >= 0 && i < list.Count ? list[i] : null;
    }

    /// <summary>GetSelectMapForSelectedJob: the selected character's job group (m_3c), 0 without one.</summary>
    static int SelectedJobGroup() => Selected()?.User.JobCode ?? 0;

    protected override string FieldNameFor(string defaultName)
    {
        var args = TestHooks.Args();
        enterShots = args.Contains(Flag.ENTER);
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == Flag.SHOTS) shotDir = args[i + 1];
            if (args[i] == Flag.RESIZE && args[i + 1].Split('x') is [var w, var h] && int.TryParse(w, out int rw) && int.TryParse(h, out int rh)) resizeTo = new Vector2I(rw, rh);
            if (args[i] == Flag.LIMIT && int.TryParse(args[i + 1], out int lim)) limitArg = lim;
        }
        if (string.IsNullOrEmpty(Settings.DataDir)) return defaultName;
        uiPacks = PackSet.Shared(Settings.DataDir);
        tables = new CreateTables(uiPacks);
        if (!reselecting) SelectSavedRow();
        mapId = LobbyMapOr(uiPacks, tables, tables.SelectMap(SelectedJobGroup()));   // EnterSelectMode (scenestatemulti.cpp:807)
        return tables.XBlockOf(mapId) ?? defaultName;
    }

    /// <summary>
    /// CSceneStateMulti::GetLobbyMap (@0x14174ff70, scenestatemulti.cpp:828) before the job's map: EnterSelectMode (:807) and
    /// EnterCreateMode (:817) load the lobby map when it is not 0 (the birthday field in the SyncWorld month, else the
    /// LobbyMap event's map), else <paramref name="jobMap"/>. A lobby map whose field has no block in the data (the restored set's
    /// field 19 row has no environment) also takes the job's map: the client would load an empty field there.
    /// </summary>
    internal static int LobbyMapOr(PackSet packs, CreateTables tables, int jobMap)
    {
        if (Net.LiveSession.Instance is not { } live) return jobMap;
        int birthday = Ms2.Ui.FeatureElements.Constants(packs).Int("BirthdayFieldID", 19);   // constantsblocks.cpp:1546
        int lobby = live.LobbyMap.GetLobbyMap(live.ServerTime, birthday);
        return lobby != 0 && lobby != jobMap && tables.XBlockOf(lobby) != null ? lobby : jobMap;
    }

    /// <summary>CSceneStateMulti::OnGameEventChanged (@0x14174ffb0, scenestatemulti.cpp:839): a LobbyMap event came or went, the
    /// select mode enters itself again (EnterSelectMode); the field is loaded again when the map it picks is another one.</summary>
    void OnLobbyMapChanged()
    {
        if (tables == null || !IsInsideTree()) return;
        if (LobbyMapOr(uiPacks, tables, tables.SelectMap(SelectedJobGroup())) != mapId) Callable.From(() => CrossfadeReload(hold: true)).CallDeferred();
    }

    protected override void OnFieldBuilt(ModelBuilder builder, FieldMap map, string fieldName)
    {
        this.builder = builder;
        PlaceLobby(map);
        GD.Print($"character select: field {fieldName} (map {mapId})");
        assets = LobbyArt.Assets(packs);
        LobbyArt.Prepare(packs, GetWindow());
        data = new LobbyCharacterData(packs, assets.Language);
        StubCharacterList.Dress(packs, Flow.Session.List());
        layer = new CanvasLayer { Name = "UI" };
        AddChild(layer);

        // the dialog opens with its popup (CharacterListDialog.buildCharacterList -> popup) when the select scene is
        // entered; a map change keeps the open dialog (only the field is loaded again)
        bool reselect = reselecting;
        reselecting = false;
        // the engine's list needs no first frame to open in: it is there as soon as the characters are
        bool popup = !reselect && (shotDir == null || enterShots) && OptionArt.MovieChosen;
        PreviewSelected();
        if (!popup) BuildList(reselect, false);
        // the previous map or the login backdrop over the new field, under the dialog
        var from = fadeFrom ?? (reselect ? null : EnterFrom);
        fadeFrom = null;
        if (from == enterFrom) enterFrom = null; else EnterFrom = null;
        var fade = KeptFrame.Over(this, layer.Layer - 1, from);
        StartAfterFirstFrame(popup, fade);
        // the client sizes every movie to the back buffer: on a window resize the open dialogs align again
        // (UIDialog::vfunc_43 -> alignment), as on the login screen
        GetViewport().SizeChanged += QueueRelayout;
        UiScale.Changed += QueueRelayout;
    }

    bool relayoutQueued;
    void QueueRelayout()
    {
        if (relayoutQueued) return;
        relayoutQueued = true;
        CallDeferred(MethodName.Relayout);
    }

    /// <summary>The dialog gets the new stage and aligns again (UIDialog::vfunc_43 -> alignment).</summary>
    void Relayout()
    {
        relayoutQueued = false;
        if (!IsInsideTree()) return;
        var window = GetViewport().GetVisibleRect().Size;
        dialog?.Relayout(window);
        loginNotice?.Relayout(window);
        DrawingChanged();       // a phone's page is laid out for one screen
    }

    /// <summary>
    /// uicharacterlistdialog for the current window: the controller filled from the flow's list (FUN_1418f42c0 per
    /// character), the movie loaded (OnLoadComplete -> initData, RefreshLobby -> buildCharacterList -> popup). With
    /// <paramref name="reselect"/> it carries the dialog of the scene a map change left; without <paramref name="popupPlays"/>
    /// the movie is stepped to the popup's end (the dialog was already open).
    /// </summary>
    void BuildList(bool reselect, bool popupPlays)
    {
        controller = NewController(assets, uiPacks ?? packs, data, Flow.Session.List(), limitArg);
        SeedSaved();
        if (reselect && carried != null) controller.CarryFrom(carried, Flow.Session.SelectedIndex);
        else { controller.SavedSn = lastSn; controller.SavedName = lastName; }
        carried = null;
        controller.Previewed(previewSn);
        if (previewSn != null) { lastSn = previewSn; lastName = ""; }
        controller.SelectCharacter += OnSelectCharacter;
        controller.GameStart += sn => UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnGameStart, sn);
        controller.CreateCharacter += () => UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnCreatePC);
        controller.CharacterLimitReached += (id, limit) =>
        {
            MessageBoxLayer.Ensure(this);
            Ms2.Ui.Hud.MessageBoxQueue.ShowMessageBox(CharacterListController.LimitText(new GameStrings(assets.Packs, assets.Language).Common(), limit, id), 0, null, "");
        };
        controller.DeleteCharacter += () => UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnDeletePC);
        // the delete requests go to the live session; its answers come back to this dialog (GameFlow.Manage)
        controller.DeleteRequest += sn => Flow.GameFlow.Manage(Ms2.Net.Packets.CharacterIdCommand.BeginDelete, sn);
        controller.CancelDeleteRequest += sn => Flow.GameFlow.Manage(Ms2.Net.Packets.CharacterIdCommand.CancelDelete, sn);
        controller.FinalDeleteRequest += sn => Flow.GameFlow.Manage(Ms2.Net.Packets.CharacterIdCommand.ConfirmDelete, sn);
        controller.ListEmptied += () => { Flow.Session.SelectedIndex = -1; PreviewSelected(); };
        controller.RemoveCharacterFolder += RemoveCharacterFolder;
        controller.ServerList += () => UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnSceneLobbyServer);
        controller.ExitToServerList += Flow.GameFlow.ReturnToServerList;
        controller.QuitToLogin += Flow.GameFlow.QuitToLoginScene;
        controller.GameExit += () => Ms2.Ui.Hud.QuitFlow.ShowExitConfirm(new GameStrings(assets.Packs, assets.Language).Common());
        controller.GameOption += OpenGameOption;
        controller.Swapped += (a, b) =>
        {
            var list = Flow.Session.List();
            if (a >= list.Count || b >= list.Count) return;
            (list[a], list[b]) = (list[b], list[a]);
            // CharacterList.swapIndex selects the selected renderer's new row: the selected character moves with it
            int sel = Flow.Session.SelectedIndex;
            if (sel == a) Flow.Session.SelectedIndex = b;
            else if (sel == b) Flow.Session.SelectedIndex = a;
        };
        // the burning level-up parts read the lobby's events and values (RefreshLobby's icons and OnLoadComplete's desc button run in
        // the load below); the pick box's OK is EventReward 0x10 on the login connection (SendEventReward, FUN_140710590)
        if (Net.LiveSession.Instance is { } live)
        {
            controller.Burning = live.BurningLevelups;
            controller.UserValues = live.UserValues;
            controller.BurningLevelupPick += id => Net.LiveSession.Instance?.SendLobby(new Ms2.Net.Packets.BurningLevelupPickRequest(id));
        }
        dialog = OpenList(assets, controller, GetViewport().GetVisibleRect().Size, GetWindow(), DrawingChanged);
        // FUN_1412761e0(m_30, 0) (HidePopups, OnSelectCharacter) takes the mouse from the whole dialog; the runtime's hit test still
        // targets a mouse-enabled child under a root with mouseChildren and mouseEnabled off (as3-runtime-gaps.md), so the view
        // takes no mouse while the dialog's input is off: a row click after Start would move the list's highlight
        var c = controller;
        dialog.View.Blocked = () => c.Host?.Entity != null && !c.InputOn;
        layer.AddChild(dialog);
        if (!popupPlays) dialog.Step(PopupFrames);
        if (loginNotice != null) layer.MoveChild(loginNotice, -1);      // it stands over the list, also over one built anew
        else if (!noticeShown && LoginNoticeRunning()) OpenLoginNotice();   // OnLoadComplete (uicharacterlistdialog.cpp:709-710)
        if (pendingBurningPopup is long pick)
        {
            pendingBurningPopup = null;
            controller.ShowBurningLevelupPopup(pick);
        }
        controller.ResumeGameStart();   // the preview came with the field (PreviewCharacter -> FUN_1418f1d00): a Start made meanwhile goes on
    }

    Net.LiveSession burningSession;
    void OnBurningLevelupPicked(long id) => controller?.OnBurningLevelupRewardTaken(id);

    MovieDialog loginNotice;
    /// <summary>The notice comes once with the list: one the player closed stays closed when the list is only drawn another way.</summary>
    bool noticeShown;

    /// <summary>IsBurningLevelupEventRunning (@0x1418ed650): the lobby holds the login notice event and the attend table's kind 900 is not true.</summary>
    static bool LoginNoticeRunning() =>
        Net.LiveSession.Instance is { } live
        && live.LoginNotice.IsBurningLevelupEventRunning(() => live.UserValues.GetBool(0, Ms2.Ui.Hud.LoginNoticeController.AttendKind, 0));

    /// <summary>CUIService::OpenDialog(0x4f2a): one notice at a time (an open dialog is not loaded again). Its create button opens the
    /// character create (0x4eea) as the list's own Create does, and its load sends NoticeDialog to the login server.</summary>
    void OpenLoginNotice(bool again = false)
    {
        if (loginNotice != null) return;
        var c = new Ms2.Ui.Hud.LoginNoticeController();
        if (!again) c.Send = pk => Net.LiveSession.Instance?.SendLobby(pk);
        c.OpenDialog += id =>
        {
            if (id == Ms2.Ui.Hud.LoginNoticeController.CreateDialogId) UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnCreatePC);
        };
        var m = LobbyArt.Open(NoticeLook, assets, c, StreamerView.Model(new UiModel(GameTables.Shared(assets.Packs, assets.Language))), GetViewport().GetVisibleRect().Size, GetWindow(), NoticeAgain);
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (loginNotice == m) loginNotice = null;
        };
        loginNotice = m;
        noticeShown = true;
        layer.AddChild(m);
    }

    /// <summary>The notice's window: the engine's, the phone's page, or the client's movie.</summary>
    internal static readonly LobbyLook NoticeLook = new(Native.LoginNoticeCanvas.Movie, Native.LoginNoticeCanvas.Ask, Ms2.Ui.Hud.PhoneLoginNoticeWindow.LayoutWidth,
        static (c, d) =>
        {
            var host = new Ms2.Ui.Hud.LoginNoticeWindowHost((Ms2.Ui.Hud.LoginNoticeController)c);
            d.Show = (image, missing) => new Native.LoginNoticeCanvas(host, d.Assets, d.Art, image, missing);
            return host;
        },
        static (c, kit) => Ms2.Ui.Hud.PhoneLoginNoticeWindow.For((Ms2.Ui.Hud.LoginNoticeController)c, kit));

    /// <summary>The open notice in another window: the player's choice or the screen changed, or a picture was missing. The server hears of
    /// one notice only.</summary>
    void NoticeAgain()
    {
        if (!IsInsideTree() || loginNotice is not { } old || !LobbyArt.Outdated(old, NoticeLook, GetWindow())) return;
        loginNotice = null;
        old.Host.Unload();
        old.QueueFree();
        OpenLoginNotice(again: true);
    }

    FrontEndOptions options;
    /// <summary>The options dialog of this scene, null until the first OnGameOption.</summary>
    public FrontEndOptions Options => options;

    /// <summary>OnGameOption (FUN_1418fc760, uichatballoon.cpp:462-476, from UICharacterListDialog::vfunc_28,
    /// uicharacterlistdialog.cpp:2211): OpenDialog(0x4ef3), simple in this scene (0x620000d). Public for scripted runs.</summary>
    public void OpenGameOption()
    {
        if (options == null)
        {
            AddChild(options = new FrontEndOptions(assets, global::Ms2Godot.Flow.GameFlow.SceneIdFor(global::Ms2Godot.Flow.GameFlow.State.Lobby)));
            options.WindowsChanged = QueueDrawingChanged;
        }
        options.Open();
    }

    /// <summary>
    /// The character list arrived after the scene was entered (GameToLogin switches at MoveResult, the list follows from the login server): the dialog is
    /// built again over the new list, the preview of the selected character with it (RefreshLobby, uicharacterlistdialog.cpp).
    /// </summary>
    public void ReplaceList()
    {
        if (!IsInsideTree() || layer == null) return;
        StubCharacterList.Dress(packs, Flow.Session.List());
        SelectSavedRow();
        PreviewSelected();
        if (controller == null) return;   // the first build is still to come: it reads the list as it is then
        dialog?.QueueFree();
        BuildList(false, true);
        controller.FadeInComplete();
    }

    /// <summary>
    /// The deleted character's folder (CharacterRemoved, uicharacterlistdialog.cpp:1410-1413): the client's
    /// "../../Config/&lt;account&gt;/&lt;character&gt;" is ours under the folder the game option file is in (user://Config, or
    /// the --options-file folder of a test run), &lt;account id&gt;/&lt;character id&gt;, where the dialogs' settings, the character
    /// options and the learning quest's file are kept. The account is the live login's; offline nothing is removed.
    /// </summary>
    static void RemoveCharacterFolder(string sn)
    {
        if (Net.LiveSession.Instance is not { } live || !ulong.TryParse(sn, out var id)) return;
        var root = System.IO.Path.GetDirectoryName(GameOptions.FilePath);
        var account = System.IO.Path.Combine(root, ((ulong)live.OwnAccountId).ToString(System.Globalization.CultureInfo.InvariantCulture));
        int n = Ms2.Ui.CharacterFolderRemoval.Remove(account, id);
        GD.Print($"character list: character {sn}'s folder under {account}: {n} files removed");
    }

    /// <summary>Frames stepped to put a dialog that was already open at the end of its popup (the popup labels are shorter).</summary>
    public const int PopupFrames = 60;

    /// <summary>
    /// A character list controller over the flow's characters: the account's limit from CharMaxCount (the live session's,
    /// else <paramref name="limit"/>, else 6), the server line (FUN_141900750) and the DeleteAccount feature.
    /// </summary>
    public static CharacterListController NewController(UiAssets assets, PackSet features, LobbyCharacterData data, IEnumerable<CharacterEntry> characters, int? limit = null)
    {
        var info = Flow.Session.ServerInfo(assets);
        bool sm = Settings.StreamerMode;
        var c = new CharacterListController
        {
            CharacterLimit = Net.LiveSession.Instance is { CharacterLimit: > 0 } live ? live.CharacterLimit : limit ?? 6,
            EventCharacterLimit = () => Net.LiveSession.Instance?.CharacterCount.Limit,
            CharacterRows = Net.LiveSession.Instance is { CharacterRows: > 0 } liveRows ? liveRows.CharacterRows : 8,
            Server = sm ? (Ms2.Formats.Options.StreamerMode.HiddenServerLabel, "") : (info.Name, info.IconPath),
            // UICharacterListDialog::OnLoadComplete: feature 0x112; feature.xml has DeleteAccount at KR level 100, over the
            // Live server level (feature_setting.xml Live KR 78)
            DeleteAccountEnabled = LobbyFeatures.IsEnabled(features, "DeleteAccount"),
            HealthAdvice = LobbyFeatures.RegionOf(features) == 3,
            ConstantText = key => FeatureElements.Constants(assets.Packs).String(key, ""),
            ServerListScene = CharacterListController.ServerListSceneFor(LobbyFeatures.RegionOf(features)),
            // GetServerTime for the delete waits: the login session's clock (UTC without a sync)
            ServerNow = () => Net.LiveSession.Instance?.ServerTime ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ServerTick = () => (long)Time.GetTicksMsec(),
            // m_1e8, the list's EndList flag, and CBanTextChecker::FUN_140225210(name, reason, 1) for the start's rename check
            CheckNames = Net.LiveSession.Instance?.CheckNames ?? false,
        };
        (c.RegionListEnabled, c.ServerListEnabled) = CharacterListController.ListButtonsFor(LobbyFeatures.RegionOf(features), LobbyFeatures.IsEnabled(features, "Develop"));
        Ms2.Formats.Text.BanTextChecker names = null;
        c.CheckName = name => (names ??= Ms2.Formats.Text.BanTextChecker.FromPacks(assets.Packs, assets.Language)).CheckCharacterName(name, out _, true);
        int lang = Array.IndexOf(new[] { "KR", "JP", "EN", "CN", "FR", "DE", "PT", "ES" }, (assets.Language ?? "").ToUpperInvariant());
        c.DateText = unix => Ms2.Ui.MailTexts.DateString(unix, Math.Max(0, lang));   // FUN_14083bdc0(CMsTime(t), true, "/", ":")
        foreach (var e in characters)
            c.Characters.Add(data.Row(e));   // the real name also in streamer mode: the controller masks what it draws
        return c;
    }

    /// <summary>The list's window: the engine's, the phone's page, or the client's movie.</summary>
    internal static readonly LobbyLook WindowLook = new(Native.CharacterListCanvas.Movie, Native.CharacterListCanvas.Ask, Ms2.Ui.Hud.PhoneCharacterListWindow.LayoutWidth,
        static (c, d) =>
        {
            var host = new Ms2.Ui.Hud.CharacterListWindowHost((CharacterListController)c);
            d.Show = (image, missing) => new Native.CharacterListCanvas(host, d.Assets, d.Art, image, missing);
            return host;
        },
        static (c, kit) => Ms2.Ui.Hud.PhoneCharacterListWindow.For((CharacterListController)c, kit));

    /// <summary>The dialog for <paramref name="controller"/> in the window the player chose.</summary>
    internal static MovieDialog OpenList(UiAssets assets, CharacterListController controller, Vector2 size, Window window, Action again)
    {
        var model = StreamerView.Model(new UiModel(GameTables.Shared(assets.Packs, assets.Language)) { OpenExternalWeb = WebBrowser.OpenExternal });
        return LobbyArt.Open(WindowLook, assets, controller, model, size, window, again);
    }

    /// <summary>The select preview's equipment applier. The preview is a full MyPC (unit_14107ac30_tcreatecharinfo.cpp:364-439),
    /// whose CEquipItem hangs the enchant glow while the graphic option shows it (equipitem.cpp:499-518;
    /// EquipApplier.EnchantEffectShown), as on the field.</summary>
    internal static EquipApplier PreviewEquip(PackSet packs, ModelBuilder builder) =>
        new(packs, builder) { Palettes = ColorPalettes.Of(packs), EnchantGlow = true };

    /// <summary>
    /// UICharacterListDialog::PreviewCharacter: the selected character at the spawn point (FUN_14107b7e0: the gender's
    /// body, its skin colours and its items), or no preview without one.
    /// </summary>
    void PreviewSelected()
    {
        var e = Selected();
        previewSn = e?.User.CharacterId.ToString();
        if (e == null) { ClearPreview(); return; }
        try
        {
            int g = e.User.Gender;
            string dir = g == 0 ? "male" : "female";
            var md = builder.LoadModel($"{dir}/{(g == 0 ? "m_body.nif" : "f_body.nif")}");
            var visual = builder.Build(md, g == 0 ? "Male" : "Female");
            var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            anim.GetAnimationLibrary("").AddAnimation("idle", ModelBuilder.BuildAnimation(builder.LoadKf($"{dir}/idle_a.kf"), md));
            var equip = PreviewEquip(packs, builder);
            equip.Apply(visual, md, g, e.Equips, e.User.Skin.Primary, e.User.Skin.Secondary);
            var face = Look.FaceRest.Attach(visual, builder, packs, g, equip.FaceItem(visual));      // the face item's rest face (FUN_14166f380)
            // the job's select pose (CHARACTER_SELECT_BORE, then CHARACTER_SELECT_BORE_IDLE for good), else the idle
            var pose = SelectPose.For(packs, e.User.JobCode, g);
            if (pose != null && SelectPosePlayer.AddSequences(pose, anim, builder, md, dir))
            {
                ShowPreview(visual, null);
                visual.AddChild(new SelectPosePlayer(pose, anim, visual.GetNode<Node3D>("Model"), builder, packs,
                    g, e.User.JobCode, face?.Face));
            }
            else ShowPreview(visual, anim);
        }
        catch (Exception ex) { GD.PushWarning("character select preview: " + ex.Message); }
    }

    /// <summary>
    /// The controller let an OnSelectCharacter through (the dialog's input is off, m_180 set): 0x4c8 is posted ->
    /// EnterSelectScene -> EnterSelectMode -> WorldService::LoadMap(select map, 1, 0).
    /// </summary>
    void OnSelectCharacter(string sn)
    {
        UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnSelectCharacter, sn);
        Flow.Session.SelectedIndex = controller.ListIndex;
        carried = controller;
        // WorldService::LoadMap returns early only while that map is still loading (m_state 2; a loaded map is at 4,
        // HandleWorldLoadedMessage result 4), so the select map already up is loaded again too, and the preview comes
        // back through the world-loaded callback (CSceneStateMulti::vfunc_1 -> PreviewSelectedCharacter). The restored
        // client's captures agree: on the same job the old character crossfades into the new one over about 0.4 s,
        // starting about 0.6 s after the click, as on a job change (front-end clips 1_b, eagle e2/e3).
        CrossfadeReload(hold: false);
    }

    /// <summary>The frame on screen when the map changes; the next scene fades it out over its own first frames.</summary>
    static Texture2D fadeFrom;
    static bool reselecting;
    /// <summary>The login backdrop the select scene is entered from (set by the flow); the new field fades in over it.</summary>
    public static Texture2D EnterFrom
    {
        get => enterFrom;
        set
        {
            if (enterFrom != value) KeptFrame.Drop(enterFrom);
            enterFrom = value;
        }
    }
    static Texture2D enterFrom;
    /// <summary>Crossfade length, from the restored client's 10 fps strip of a job change (about 0.4-0.5 s).</summary>
    const double CrossfadeSeconds = 0.45;

    /// <summary>
    /// Another map: the frame with the new highlight is kept (rendered once more, so the moved highlight is in it), the scene
    /// is loaded again on the new map, and the kept frame fades out over it. With <paramref name="hold"/> (no row was selected, so the
    /// dialog's own input is still on) the scene takes no input until then: a start pressed in between would lose its scene.
    /// </summary>
    async void CrossfadeReload(bool hold)
    {
        int transition = Flow.GameFlow.Transition;
        if (hold) Flow.GameFlow.SceneLeaving = true;
        Texture2D picture = null;
        bool here;
        try { picture = await KeptFrame.OfField(this); }
        finally
        {
            here = Flow.GameFlow.Transition == transition;
            if (hold && here) Flow.GameFlow.SceneLeaving = false;
        }
        // freed or left during the wait (DrawnFrame.Next), or on the way into another scene, which a reload would replace
        if (!here || !IsInstanceValid(this) || !IsInsideTree()) { KeptFrame.Drop(picture); return; }
        KeptFrame.Drop(fadeFrom);
        fadeFrom = picture;
        reselecting = true;
        Reload();
    }

    /// <summary>
    /// The field alone as the camera sees it, read into memory (a screenshot's file, a check); a picture that is only shown again is kept with
    /// <see cref="KeptFrame"/>. Null when no frame could be drawn.
    /// </summary>
    internal static async Task<Image> CaptureField(Node host)
    {
        if (AddFieldView(host, host.GetViewport()) is not { } sub) return null;
        // read once a frame queued after the viewport was made is drawn (DrawnFrame): at the next post-draw signal the
        // viewport had never been drawn, and its texture held old video memory (GitHub issue #172); none drawn, no picture
        bool drawn = await DrawnFrame.Next(host.GetTree());
        // a viewport out of the tree is inactive (SubViewport's exit-tree turns it off) and was not drawn
        var image = drawn && IsInstanceValid(sub) && sub.IsInsideTree() ? sub.GetTexture().GetImage() : null;
        if (IsInstanceValid(sub)) sub.QueueFree();
        return image;
    }

    /// <summary>
    /// One render of <paramref name="vp"/>'s world through a copy of its camera, in a viewport the size of the window made under
    /// <paramref name="under"/>: the dialog stays on screen over the crossfade, so the kept frame must not hold it (a frame with the dialog
    /// showed through the new, translucent dialog: the old row's swap arrows stayed as a faint pair). Null without a camera.
    /// </summary>
    internal static SubViewport AddFieldView(Node under, Viewport vp)
    {
        if (vp.GetCamera3D() is not { } cam) return null;
        var sub = new SubViewport
        {
            Size = ScreenMode.PictureSize(vp), World3D = vp.World3D, RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
            Msaa3D = vp.Msaa3D, ScreenSpaceAA = vp.ScreenSpaceAA, UseTaa = vp.UseTaa, UseDebanding = vp.UseDebanding,
            AnisotropicFilteringLevel = vp.AnisotropicFilteringLevel, TextureMipmapBias = vp.TextureMipmapBias,
            Scaling3DMode = vp.Scaling3DMode, Scaling3DScale = vp.Scaling3DScale, PositionalShadowAtlasSize = vp.PositionalShadowAtlasSize,
        };
        var copy = new Camera3D
        {
            Projection = cam.Projection, Fov = cam.Fov, Size = cam.Size, Near = cam.Near, Far = cam.Far, KeepAspect = cam.KeepAspect,
            HOffset = cam.HOffset, VOffset = cam.VOffset, CullMask = cam.CullMask, Environment = cam.Environment, Attributes = cam.Attributes,
            Compositor = cam.Compositor,   // the bloom and its gamma -> linear conversion (the buffer holds gamma values)
        };
        sub.AddChild(copy);
        // the field backdrop (FieldBackdrop) is a canvas layer of the window, which the environment draws as the 3D
        // background; the copy viewport has its own canvas, so it gets a copy of those layers (without, the sky was the empty clear colour)
        if ((cam.Environment ?? vp.World3D?.Environment) is { BackgroundMode: Godot.Environment.BGMode.Canvas } env)
            foreach (var node in vp.FindChildren("*", nameof(CanvasLayer), true, false))
                if (node is CanvasLayer { Visible: true } bg && bg.Layer <= env.BackgroundCanvasMaxLayer && bg.GetViewport() == vp)
                    sub.AddChild(bg.Duplicate());
        under.AddChild(sub);
        copy.GlobalTransform = cam.GlobalTransform;
        copy.Current = true;
        return sub;
    }

    /// <summary>Ours: a language switch from the options builds the scene again in the new language, the selection kept and
    /// faded over as on a map change.</summary>
    public void ReloadForLanguage()
    {
        if (IsInstanceValid(this) && IsInsideTree()) CrossfadeReload(hold: true);
    }

    public bool LanguageReloadHeld => controller?.Occupied == true || ILanguageScene.Held(options);

    void Reload()
    {
        GetTree().ReloadCurrentScene();
    }

    double fadeStart = -1;
    /// <summary>
    /// The popup and the crossfade start once the new scene has been drawn: the frame that builds the field takes long,
    /// and its time would otherwise be taken off the start of both.
    /// The dialog's input comes on as the crossfade starts (or at once without one): the client's comes at the end of the
    /// scene's fade-in (UISceneLobbySelect::vfunc_58 -> the dialog's FUN_1418f1fd0); ours does not wait for the fade, which
    /// only shows the new map under the list.
    /// </summary>
    async void StartAfterFirstFrame(bool popup, TextureRect fade)
    {
        await DrawnFrame.Next(GetTree());   // a frame of this scene (the next post-draw signal can be the old scene's)
        if (!IsInstanceValid(this) || !IsInsideTree()) return;   // freed or left during the wait
        if (popup) BuildList(false, true);
        controller.FadeInComplete();
        if (fade == null) return;
        var tween = CreateTween();
        tween.TweenProperty(fade, "modulate:a", 0f, CrossfadeSeconds);
        tween.TweenCallback(Callable.From(fade.GetParent().QueueFree));
        fadeStart = Time.GetTicksMsec() / 1000.0;
    }

    /// <summary>UICharacterListDialog::vfunc_13 (uicharacterlistdialog.cpp:787-800): Enter -> onEnterKey, ahead of the movie.</summary>
    public override void _Input(InputEvent e)
    {
        FrontEndPadWatch.OnInput(this, e);
        if (controller == null) return;
        // the open notice is closed by Escape, as every dialog of the client is; a box over it takes the key first
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && loginNotice is { } notice && MovieDialog.IsViewShown(notice)
            && MessageBoxLayer.Instance?.Drawn != true && notice.Host.Controller is Ms2.Ui.Hud.LoginNoticeController n && n.EscapeKey())
        {
            GetViewport()?.SetInputAsHandled();
            return;
        }
        TurnPreviewInput(e);   // GitHub issue #54
        // the answer may change the scene at once (OnCreatePC / OnGameStart): this one is then out of the tree
        var vp = GetViewport();
        if (e is InputEventKey { Pressed: true, Echo: false } k && k.Keycode == Key.Enter && MovieDialog.IsViewShown(dialog) && controller.EnterKey())
            if (IsInstanceValid(vp)) vp.SetInputAsHandled();
    }

    /// <summary>Shots step, kept over the reloads of a map change.</summary>
    static int shotStep;
    bool midSaved;
    double enterT, enterNext;

    public override void _Process(double delta)
    {
        base._Process(delta);
        controller?.Tick();   // UICharacterListDialog::vfunc_15: the delete waits' time left
        if (shotDir == null || controller == null) return;
        frames++;
        if (!midSaved && fadeStart >= 0 && Time.GetTicksMsec() / 1000.0 - fadeStart >= 0.2)
        {
            midSaved = true;
            Save($"charselect_{shotStep}_crossfade.png");
        }
        if (enterShots)
        {
            // --enter: the popup, a shot every 133 ms (every 4th frame at 30 fps) from the first frame, then quit
            enterT += delta;
            if (enterT >= enterNext) { Save($"enter_{(int)Math.Round(enterNext * 1000):D4}ms.png"); enterNext += 0.133; }
            if (enterNext > 2.0) GetTree().Quit();
            return;
        }
        if (frames == 60) Save($"charselect_{shotStep}_{Flow.Session.SelectedIndex}.png");
        if (resizeTo != null)
        {
            // --resize WxH: the window resized after the scene is up, then one shot
            if (frames == 61) GetWindow().Size = resizeTo.Value;
            if (frames == 90) { Save($"charselect_resized_{resizeTo.Value.X}x{resizeTo.Value.Y}.png"); GetTree().Quit(); }
            return;
        }
        if (frames != 61 && frames != 120 && frames != 180) return;
        // 0 -> 1 (another job's map: crossfade), 1 -> 3 (the first empty slot, map 2: crossfade), 3 -> 4 (another empty
        // slot on the same map: no reload), 4 again (the selected row: nothing), then quit
        if (frames == 61)
        {
            int step = shotStep++;
            if (step == 0) SelectRow(1);
            else if (step == 1) SelectRow(3);
            else if (step == 2) { GD.Print($"same map: scene {GetInstanceId()}"); SelectRow(4); }
            else GetTree().Quit();
        }
        else if (frames == 120 && shotStep == 3)
        {
            GD.Print($"same map: scene {GetInstanceId()} after the select (no reload)");
            Save($"charselect_3_{Flow.Session.SelectedIndex}.png");
            SelectRow(4);
        }
        else if (frames == 180 && shotStep == 3) { Save("charselect_3_reclick.png"); GetTree().Quit(); }
    }

    void Save(string name)
    {
        DirAccess.MakeDirRecursiveAbsolute(shotDir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, name));
        GD.Print("saved " + name);
    }
}

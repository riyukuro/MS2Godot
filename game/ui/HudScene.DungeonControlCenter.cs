using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The dungeon finder, UIDungeonControlCenter (0x4f84, movie uidungeoncontrolcenter). The game menu's dungeonSearch entry
/// (FUN_14193d5e0, uigamemenudialog.cpp:2213) and the key action 400018 (keytable.cpp:806-808) toggle it while feature 0xf9 is on,
/// else UIDungeonSearchDialog (0x4f1c). Its find component sends the Party match request and cancel, its tiles open the room window,
/// its lobby buttons send RoomDungeon, its 0x53 and 0x1a handlers are fed from the party book and the session.
/// The weekly reward component's detail button toggles the popup UIDungeonPopupRewardDialog (0x4f85).
/// With feature 0xf9 off the entry opens UIDungeonSearchDialog (0x4f1c) with its room picker (0x4f22).
/// </summary>
public partial class HudScene
{
    DungeonControlCenterController dungeonControlCenter;
    MovieDialog dungeonControlCenterMovie;
    /// <summary>The dungeon dialogs' model: it stands for the HUD's local player (their reward slots' item tooltips read WorldService::GetLocalPlayer).</summary>
    UiModel dungeonModel;
    Action unwatchDungeonControlCenter;

    bool DungeonControlCenterOpen => dungeonControlCenter != null && dungeonControlCenterMovie != null && !dungeonControlCenter.IsClosed;

    /// <summary>The 0x53 and 0x1a feeds; once per scene (the client registers them in OnLoadComplete and drops them at close).</summary>
    void WatchDungeonControlCenter()
    {
        if (unwatchDungeonControlCenter != null) return;
        var live = Ms2Godot.Net.LiveSession.Instance;
        Action<PartyMessage> applied = msg =>
        {
            if (DungeonControlCenterOpen) dungeonControlCenter.OnPartyApplied(msg);
            if (DungeonSearchOpen) dungeonSearch.OnPartyApplied(msg);
        };
        Action<int, int> roomPacket = (cmd, _) =>
        {
            if (DungeonControlCenterOpen) dungeonControlCenter.OnRewardPacket(cmd);
            if (DungeonSearchOpen) dungeonSearch.OnRewardPacket(cmd);
            if (DungeonPopupRewardOpen) dungeonPopupReward.OnRewardPacket(cmd);
        };
        Action resetRefused = () =>
        {
            if (DungeonSearchOpen) dungeonSearch.OnResetRefused();
            if (DungeonPopupRewardOpen) dungeonPopupReward.OnResetRefused();
        };
        Action<DungeonMatchError> matchRefused = _ => { if (DungeonControlCenterOpen) dungeonControlCenter.OnMatchRefused(); if (DungeonSearchOpen) dungeonSearch.OnMatchRefused(); };
        Action<int, int> roomRefused = (_, _) => { if (DungeonControlCenterOpen) dungeonControlCenter.OnRoomRefused(); if (DungeonSearchOpen) dungeonSearch.OnRoomRefused(); };
        var book = partyBook;
        if (book != null) book.Applied += applied;
        if (live != null) { live.DungeonMatchErrorReceived += matchRefused; live.RoomDungeonErrorReceived += roomRefused; }
        if (live != null) live.DungeonResetRefused += resetRefused;
        if (live != null) live.DungeonRoomPacket += roomPacket;
        unwatchDungeonControlCenter = () =>
        {
            if (book != null) book.Applied -= applied;
            if (live != null)
            {
                live.DungeonRoomPacket -= roomPacket; live.DungeonResetRefused -= resetRefused;
                live.DungeonMatchErrorReceived -= matchRefused; live.RoomDungeonErrorReceived -= roomRefused;
            }
            if (DungeonControlCenterOpen) dungeonControlCenter.Close();
            if (DungeonSearchOpen) dungeonSearch.Close();
            if (DungeonSearchSelectOpen) dungeonSearchSelect.Close();
            if (DungeonPopupRewardOpen) dungeonPopupReward.Close();
        };
    }

    /// <summary>FUN_14193d5e0 (uigamemenudialog.cpp:2213): ToggleDialog(0x4f84) when feature 0xf9 is on, else ToggleDialog(0x4f1c).</summary>
    void ToggleDungeonSearch()
    {
        if (!hudModel.IsFeatureEnabled(DungeonControlCenterController.FinderFeature))
        {
            if (DungeonSearchOpen) { dungeonSearch.Close(); return; }
            OpenDungeonSearch();
            return;
        }
        if (DungeonControlCenterOpen) { dungeonControlCenter.Close(); return; }
        OpenDungeonControlCenter();
    }

    /// <summary>OpenDialog(0x4f84).</summary>
    void OpenDungeonControlCenter()
    {
        if (GuideRefusesOpen("DungeonControlCenter")) return;
        CloseDungeonControlCenterMovie();
        WatchDungeonControlCenter();
        dungeonModel ??= NewModel(hudModel);
        var tables = dungeonModel.Tables;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new DungeonControlCenterController(partyBook)
        {
            PreloadTables = tables,
            Records = live?.DungeonRecords ?? new DungeonRecordBook(),
            Send = p =>
            {
                if (live != null) live.SendParty(p);
                else GD.Print($"dungeon finder: offline, not sent: {p}");
            },
            LocalPlayer = () => hudModel.HasLocalPlayer ? ((ushort, uint)?)((ushort)hudModel.Player.Level, live?.Me.GearScore ?? 0u) : null,
            SelfCharacterId = () => live?.CharacterId ?? PartyFixture.SelfCharacterId,
            ClearState = id => live?.DungeonEnterStateOf((int)id),                              // CMyCharacter::GetDungeonEnterState
            MemberClearState = (member, id) => live?.Party.Find(member)?.Counter((int)id),      // CPartyMember::counters.Get
            ServerTime = () => live?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            SessionBlocksDungeon = () => live?.InDungeonField == true,                          // FUN_140930b40
            PartySearchBlocked = () => live?.PartySearchBlocked == true,                        // DAT_143ab2878 == 2
            TogglePartySearch = TogglePartySearch,
            OpenSetting = OpenDungeonSearchSetting,
            TogglePopupDetail = ToggleDungeonPopupReward,
            OpenBookmarkRoomDialog = () => OpenDungeonRoom(d => { d.ResetGroup(); return true; }),
            OpenRoomDialog = id => OpenDungeonRoom(d => { d.OpenRoom(id); return true; }),
        };
        c.Unloaded += CloseDungeonControlCenterMovie;
        dungeonControlCenter = c;
        dungeonControlCenterMovie = NewPlainView(FinderLook(), c);
        GD.Print($"dungeon finder: load={dungeonControlCenterMovie.Loaded}");
        uiRoot.AddChild(dungeonControlCenterMovie);
    }

    void CloseDungeonControlCenterMovie()
    {
        if (dungeonControlCenterMovie is not { } m) return;
        dungeonControlCenterMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    DungeonSearchController dungeonSearch;
    MovieDialog dungeonSearchMovie;
    /// <summary>The room sets of the search dialog's pages: the client's dialog object keeps them between opens and field scenes until the game starts (NotifyGameStart: RefreshPages clears both pages; <see cref="DungeonSearchRooms.GameStart"/>).</summary>
    static readonly DungeonSearchRooms dungeonSearchRooms = new();

    PlainLook<DungeonSearchController, DungeonSearchModel> searchLook;
    PlainLook<DungeonSearchController, DungeonSearchModel> SearchLook() => searchLook ??= Row(new PlainLook<DungeonSearchController, DungeonSearchModel>(Native.DungeonSearchCanvas.Movie, Native.DungeonSearchCanvas.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, art) => new DungeonSearchWindowHost(c, Native.DungeonSearchCanvas.PlacesOf(art.Pictures)), Pages = static kit => new PhoneDungeonSearchWindow(kit),
        Draws = (host, art, image, missing) => new Native.DungeonSearchCanvas((DungeonSearchWindowHost)host, assets, art, image, missing),
    }, () => (dungeonSearch, dungeonSearchMovie), m => dungeonSearchMovie = m);

    bool DungeonSearchOpen => dungeonSearch != null && !dungeonSearch.IsClosed;

    /// <summary>OpenDialog(0x4f1c): UIDungeonSearchDialog.</summary>
    void OpenDungeonSearch()
    {
        if (GuideRefusesOpen("DungeonSearchDialog")) return;
        if (dungeonSearchMovie != null)
        {
            dungeonSearchMovie.Host.Unload(); dungeonSearchMovie.QueueFree(); dungeonSearchMovie = null;
        }
        WatchDungeonControlCenter();
        dungeonModel ??= NewModel(hudModel);
        dungeonSearchRooms.GameStart(Ms2Godot.Flow.Session.GameStarts);       // RefreshPages (NotifyGameStart)
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new DungeonSearchController(partyBook, NewDungeonRewardEnv(), dungeonSearchRooms)
        {
            IsGms2 = live?.GameProfile?.IsGms2 == true,
            LocalPlayer = () => hudModel.HasLocalPlayer ? ((ushort, uint)?)((ushort)hudModel.Player.Level, live?.Me.GearScore ?? 0u) : null,
            SelfCharacterId = () => live?.CharacterId ?? PartyFixture.SelfCharacterId,
            ClearState = id => live?.DungeonEnterStateOf((int)id),                              // CMyCharacter::GetDungeonEnterState
            MemberClearState = (member, id) => live?.Party.Find(member)?.Counter((int)id),      // CPartyMember::counters.Get
            SessionBlocksDungeon = () => live?.InDungeonField == true,                          // FUN_140930b40
            TogglePartySearch = TogglePartySearch,
            OpenSelect = OpenDungeonSearchSelect,
            OpenRoomGroup = group => OpenDungeonRoom(d => { d.SetGroupType(group); return true; }),
        };
        c.Unloaded += () =>
        {
            if (dungeonSearch != c || dungeonSearchMovie is not { } m) return;   // the option to see the original window may have put another in its place
            dungeonSearchMovie = null;
            m.Host.Unload();
            m.QueueFree();
        };
        dungeonSearch = c; dungeonSearchMovie = NewPlainView(SearchLook(), c);
        GD.Print($"dungeon search: load={dungeonSearchMovie.Loaded}");
        uiRoot.AddChild(dungeonSearchMovie);
    }

    DungeonSearchSelectController dungeonSearchSelect;
    MovieDialog dungeonSearchSelectMovie;
    PlainLook<DungeonSearchSelectController, RoomPickModel> selectPickLook;
    PlainLook<DungeonSearchSelectController, RoomPickModel> SelectPickLook() => selectPickLook ??= Row(new PlainLook<DungeonSearchSelectController, RoomPickModel>(Native.RoomPickCanvas.Select.Name, Native.RoomPickCanvas.Select.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, _) => new RoomPickWindowHost(c), Pages = static kit => new PhoneRoomPickWindow(kit),
        Draws = (host, art, image, missing) => new Native.RoomPickCanvas(Native.RoomPickCanvas.Select, (RoomPickWindowHost)host, assets, art, image, missing),
    }, () => (dungeonSearchSelect, dungeonSearchSelectMovie), m => dungeonSearchSelectMovie = m);

    bool DungeonSearchSelectOpen => dungeonSearchSelect != null && !dungeonSearchSelect.IsClosed;

    /// <summary>The search dialog's setting button (FUN_140e19380): GetDungeonSearchSelectDialog(0x4f22), InitSelection(page, ids, picked),
    /// OpenDialog. The OK button gives the picked rooms to the open search dialog (SetPageRooms) and closes the picker.</summary>
    void OpenDungeonSearchSelect(int page, IReadOnlyCollection<uint> offered, IReadOnlyCollection<uint> picked)
    {
        if (GuideRefusesOpen("DungeonSearchSelectDialog")) return;
        if (DungeonSearchSelectOpen) dungeonSearchSelect.Close();
        if (dungeonSearchSelectMovie != null) { dungeonSearchSelectMovie.Host.Unload(); dungeonSearchSelectMovie.QueueFree(); dungeonSearchSelectMovie = null; }
        dungeonModel ??= NewModel(hudModel);
        var c = new DungeonSearchSelectController
        {
            RoomTable = () => dungeonModel.Tables.DungeonRooms,
            CanEnterRoom = id => DungeonSearchOpen && dungeonSearch.CanEnterDungeonRoom(id),
            HasLocalPlayer = () => hudModel.HasLocalPlayer,
            ApplyRooms = (n, ids) => DungeonSearchOpen && dungeonSearch.SetPageRooms(n, ids),
        };
        c.InitSelection(page, offered, picked);
        c.Unloaded += () =>
        {
            if (dungeonSearchSelect != c || dungeonSearchSelectMovie is not { } m) return;   // the option to see the original window may have put another in its place
            dungeonSearchSelectMovie = null;
            m.Host.Unload();
            m.QueueFree();
        };
        dungeonSearchSelect = c; dungeonSearchSelectMovie = NewPlainView(SelectPickLook(), c);
        GD.Print($"dungeon search select: load={dungeonSearchSelectMovie.Loaded}");
        uiRoot.AddChild(dungeonSearchSelectMovie);
    }

    /// <summary>UIDungeonSearchSelectDialog's per-frame look at its list.</summary>
    void TickDungeonSearchSelect()
    {
        if (DungeonSearchSelectOpen) dungeonSearchSelect.Tick();
    }

    /// <summary>Scripted runs: the search dialog toggled (feature 0xf9 off); the state afterwards.</summary>
    public bool DungeonSearchScripted()
    {
        if (!DungeonSearchOpen) OpenDungeonSearch();
        return DungeonSearchOpen;
    }

    /// <summary>Scripted runs: the state of the search dialog, for the log.</summary>
    public string DungeonSearchText() => !DungeonSearchOpen
        ? "closed"
        : $"open load={dungeonSearchMovie?.Loaded} custom={dungeonSearchRooms.Custom.Count} random={dungeonSearchRooms.Random.Count} " +
          $"available={dungeonSearch.GetAvailableRooms().Count}";

    /// <summary>Scripted runs: the search dialog's setting button on a page, so the room picker opens.</summary>
    public bool DungeonSearchSelectScripted(int page)
    {
        if (!DungeonSearchOpen) return false;
        dungeonSearch.OnClickSetting(page);
        return DungeonSearchSelectOpen;
    }

    /// <summary>Scripted runs: a page's room set as the picker's OK gives it (SetPageRooms), then the page's find button (OnClickFind).
    /// False with the dialog closed.</summary>
    public bool DungeonSearchFindScripted(int page, IEnumerable<uint> roomIds)
    {
        if (!DungeonSearchOpen) return false;
        dungeonSearch.SetPageRooms(page, roomIds);
        dungeonSearch.OnClickFind(page);
        return true;
    }

    /// <summary>Scripted runs: a page's cancel button (SendPartyMode34). False with the dialog closed.</summary>
    public bool DungeonSearchCancelScripted()
    {
        if (!DungeonSearchOpen) return false;
        dungeonSearch.SendPartyMode34();
        return true;
    }

    /// <summary>Scripted runs: one of the sub panel's twelve buttons (OnSubButton). False with the dialog closed.</summary>
    public bool DungeonSearchSubScripted(int button)
    {
        if (!DungeonSearchOpen) return false;
        dungeonSearch.OnSubButton(button);
        return true;
    }

    /// <summary>Scripted runs: the ids the search dialog offers (GetAvailableRooms), empty with it closed.</summary>
    public uint[] DungeonSearchAvailableScripted() => DungeonSearchOpen ? dungeonSearch.GetAvailableRooms().Select(r => r.Id).ToArray() : [];

    /// <summary>Scripted runs: a common string table text by key ("" when missing).</summary>
    public string CommonTextScripted(string key) => (dungeonModel ??= NewModel(hudModel)).Tables.Common(key) ?? "";

    /// <summary>Scripted runs: the state of the room picker, for the log.</summary>
    public string DungeonSearchSelectText() => !DungeonSearchSelectOpen ? "closed" : $"open load={dungeonSearchSelectMovie?.Loaded}";

    /// <summary>Scripted runs: the finder opened (or left open).</summary>
    public bool DungeonControlCenterScripted()
    {
        if (!DungeonControlCenterOpen) OpenDungeonControlCenter();
        return DungeonControlCenterOpen;
    }

    /// <summary>Scripted runs: the movie's callback on the open finder.</summary>
    public bool DungeonControlCenterCall(string name, params object[] args) =>
        DungeonControlCenterOpen && dungeonControlCenter.OnCallback(name, args);

    /// <summary>Scripted runs: the state of the window, for the log.</summary>
    public string DungeonControlCenterText() => !DungeonControlCenterOpen
        ? "closed"
        : $"open load={dungeonControlCenterMovie?.Loaded} subTab={dungeonControlCenter.SubTab} bookmarks={dungeonControlCenter.Bookmarks.Count} " +
          $"recommended={dungeonControlCenter.GetRecommendedRooms().Count}";

    DungeonPopupRewardController dungeonPopupReward;
    MovieDialog dungeonPopupRewardMovie;

    bool DungeonPopupRewardOpen => dungeonPopupReward != null && dungeonPopupRewardMovie != null && !dungeonPopupReward.IsClosed;

    /// <summary>What the united reward panel of the popup and the search dialog reads: the record book, the player, the send, the chat.</summary>
    DungeonRewardEnv NewDungeonRewardEnv()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        return new DungeonRewardEnv
        {
            Records = live?.DungeonRecords ?? new DungeonRecordBook(),
            LocalLevel = () => hudModel.HasLocalPlayer ? (ushort)hudModel.Player.Level : null,
            ServerTime = () => live?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Send = p =>
            {
                if (live != null) live.SendParty(p);
                else GD.Print($"dungeon finder: offline, not sent: {p}");
            },
            ChatLine = (text, kind) => ChatLog.AddSystemLine(text, kind),
        };
    }

    void CloseDungeonPopupRewardMovie()
    {
        if (dungeonPopupRewardMovie is not { } m) return;
        dungeonPopupRewardMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>ToggleDialog(0x4f85): the detail popup of the weekly reward component.</summary>
    void ToggleDungeonPopupReward()
    {
        if (DungeonPopupRewardOpen) { dungeonPopupReward.Close(); return; }
        if (GuideRefusesOpen("DungeonPopupRewardDialog")) return;
        CloseDungeonPopupRewardMovie();
        WatchDungeonControlCenter();
        dungeonModel ??= NewModel(hudModel);
        var c = new DungeonPopupRewardController(NewDungeonRewardEnv());
        c.Unloaded += CloseDungeonPopupRewardMovie;
        dungeonPopupReward = c;
        dungeonPopupRewardMovie = NewPlainView(PopupRewardLook(), c);
        GD.Print($"dungeon popup reward: load={dungeonPopupRewardMovie.Loaded}");
        uiRoot.AddChild(dungeonPopupRewardMovie);
    }

    /// <summary>Scripted runs: the popup toggled; the state afterwards.</summary>
    public bool DungeonPopupRewardScripted()
    {
        ToggleDungeonPopupReward();
        return DungeonPopupRewardOpen;
    }

    /// <summary>Scripted runs: the state of the popup, for the log.</summary>
    public string DungeonPopupRewardText() => !DungeonPopupRewardOpen
        ? "closed"
        : $"open load={dungeonPopupRewardMovie?.Loaded} steps={dungeonPopupReward.Reward?.Steps.Count} weekly=\"{dungeonPopupReward.Reward?.WeeklyText}\" " +
          $"daily={dungeonPopupReward.Reward?.DailyVisible} gauge={dungeonPopupReward.Reward?.GaugeWidth}";

    DungeonSearchSettingController dungeonSearchSetting;
    MovieDialog dungeonSearchSettingMovie;
    PlainLook<DungeonSearchSettingController, RoomPickModel> settingPickLook;
    PlainLook<DungeonSearchSettingController, RoomPickModel> SettingPickLook() => settingPickLook ??= Row(new PlainLook<DungeonSearchSettingController, RoomPickModel>(Native.RoomPickCanvas.Setting.Name, Native.RoomPickCanvas.Setting.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, _) => new RoomPickWindowHost(c), Pages = static kit => new PhoneRoomPickWindow(kit),
        Draws = (host, art, image, missing) => new Native.RoomPickCanvas(Native.RoomPickCanvas.Setting, (RoomPickWindowHost)host, assets, art, image, missing),
    }, () => (dungeonSearchSetting, dungeonSearchSettingMovie), m => dungeonSearchSettingMovie = m);

    bool DungeonSearchSettingOpen => dungeonSearchSetting != null && !dungeonSearchSetting.IsClosed;

    /// <summary>
    /// UIDungeonControlCenter::OnSetting's dialog (uidungeoncontrolcenter.cpp): GetDungeonSearchSettingDialog(0x4f86), SetSelected(bookmarks),
    /// OpenDialog. The OK button gives the ticked ids to the open control center (SetBookmarks) and closes the dialog.
    /// </summary>
    void OpenDungeonSearchSetting(IReadOnlyCollection<uint> bookmarks)
    {
        if (GuideRefusesOpen("DungeonSearchSettingDialog")) return;
        if (DungeonSearchSettingOpen) dungeonSearchSetting.Close();
        if (dungeonSearchSettingMovie != null) { dungeonSearchSettingMovie.Host.Unload(); dungeonSearchSettingMovie.QueueFree(); dungeonSearchSettingMovie = null; }
        dungeonModel ??= NewModel(hudModel);
        var c = new DungeonSearchSettingController
        {
            RoomTable = () => dungeonModel.Tables.DungeonRooms,
            CanEnterRoom = id => DungeonControlCenterOpen && dungeonControlCenter.CanEnterDungeonRoom(id),
            HasLocalPlayer = () => hudModel.HasLocalPlayer,
            ApplyBookmarks = ids => { if (DungeonControlCenterOpen) dungeonControlCenter.SetBookmarks(ids); },
        };
        c.SetSelected(bookmarks);
        c.Unloaded += () =>
        {
            if (dungeonSearchSetting != c || dungeonSearchSettingMovie is not { } m) return;   // the option to see the original window may have put another in its place
            dungeonSearchSettingMovie = null;
            m.Host.Unload();
            m.QueueFree();
        };
        dungeonSearchSetting = c; dungeonSearchSettingMovie = NewPlainView(SettingPickLook(), c);
        GD.Print($"dungeon search setting: load={dungeonSearchSettingMovie.Loaded}");
        uiRoot.AddChild(dungeonSearchSettingMovie);
    }

    /// <summary>UIDungeonSearchSettingDialog's per-frame look at its list.</summary>
    void TickDungeonSearchSetting()
    {
        if (DungeonSearchSettingOpen) dungeonSearchSetting.Tick();
    }
}

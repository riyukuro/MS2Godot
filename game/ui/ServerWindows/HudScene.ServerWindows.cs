using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.ServerWindows;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Ours: the windows a server describes (docs/server-windows.md), their notice line and their entries in the game menu.</summary>
public partial class HudScene
{
    static ServerWindowState offlineServerWindows;
    /// <summary>What the server has open; without a session one of our own, which the offline shots fill.</summary>
    static ServerWindowState ServerWindowsNow => Net.LiveSession.Instance?.ServerWindows
        ?? (offlineServerWindows ??= new(static _ => { }, static () => GameOptions.StringLanguage, static () => Time.GetTicksMsec() / 1000.0));

    static PressGate offlinePresses;
    static PressGate ServerPressesNow => Net.LiveSession.Instance?.ServerPresses ?? (offlinePresses ??= new(GameAsks.Game));
    static string ServerNameNow() => Net.LiveSession.Instance?.ServerName ?? "";

    ServerWindowDialogController serverWindow;
    MovieDialog serverWindowMovie;
    ServerWindowNames serverWindowNames;
    bool ServerWindowOpen => serverWindowMovie != null && serverWindow?.IsClosed == false;

    void EnterServerWindows()
    {
        var state = ServerWindowsNow;
        state.Covered = ServerWindowsCovered;
        state.Engaged = ServerWindowsEngaged;
        state.Says -= OnServerWindowSays;
        state.Says += OnServerWindowSays;
        FollowServerMenu(state);
    }

    void LeaveServerWindows()
    {
        var state = ServerWindowsNow;
        state.Says -= OnServerWindowSays;
        if (state.Covered == ServerWindowsCovered) (state.Covered, state.Engaged) = (static () => true, static () => false);
        CloseServerWindowMovie();
        UnloadServerNotice();
    }

    void OnServerWindowSays(ServerWindowSay what)
    {
        if (what == ServerWindowSay.NeedsNewerClient) SystemNoticeText(assets.Str("$s_ms2godot_server_window_newer"));
    }

    /// <summary>The game asks something, or a scene or the loading picture is on the screen: no server window comes over it by itself.</summary>
    bool ServerWindowsCovered() => GameAsksNow() || MovieLayerHost.Layers.InCutScene || Net.LiveSession.Instance?.Movie?.IsPlaying == true
        || CutSceneVideoShown || Ms2.Ui.FieldMoveCover.Up;

    /// <summary>The player talks, fights or has a page over a phone's whole screen: a notice waits, for its line would go unseen.</summary>
    bool ServerWindowsEngaged() => PhoneWindows.HasScreen || MovieLayerHost.Layers.InTalk || World.NpcTalk.Current?.Open == true || Net.LiveSession.Instance?.InCombatCooldown == true;

    void TickServerWindows()
    {
        var state = ServerWindowsNow;
        state.Tick();
        FollowServerMenu(state);
        if (state.Shown != null || state.Notice != null) ServerItems.Follow(state.Shown, state.Notice);
        if (ServerWindowOpen) serverWindow.Tick();
        else if (state.Shown != null) OpenServerWindow(state);
        TickServerNotice(state);
    }

    void OpenServerWindow(ServerWindowState state)
    {
        CloseServerWindowMovie();
        if (!ServerWindowDrawn || GuideRefusesOpen(ServerWindowDialogController.Name)) { state.Close(); return; }
        var c = new ServerWindowDialogController
        {
            State = state, Names = ServerTextNames, Npcs = World.FieldContents.Npcs(assets.Packs), Reads = ServerItems,
            Gate = ServerPressesNow, Server = ServerNameNow, Drawn = () => serverWindowMovie is not { } m || MovieDialog.IsViewShown(m),
            SignIsNew = () => Net.LiveSession.ServerSignIsNew, SignSeen = Net.LiveSession.ServerSignSeen,
        };
        c.Unloaded += CloseServerWindowMovie;
        serverWindow = c;
        serverWindowMovie = NewServerWindowView();
        uiRoot.AddChild(serverWindowMovie);
    }

    /// <summary>The names of the game's own things in a server's texts.</summary>
    ServerWindowNames ServerTextNames => serverWindowNames ??= new(hudModel.Tables) { ShownName = name => hudModel.ShownName(name) };

    /// <summary>Streamer mode went on or off: the players' names in what stands are written anew.</summary>
    void RenameServerWindows()
    {
        serverMenuShown = -1;
        serverNotice?.Again();
        serverWindow?.Native?.Again();
        Net.LiveSession.Instance?.NameServerBlocks();
    }

    /// <summary>The item data the server's windows need.</summary>
    ServerItemReads ServerItems => serverItemReads ??= new(hudModel.Tables, ids => hudModel.Tables.PrefetchItems(ids));
    ServerItemReads serverItemReads;

    ProgressLook serverWindowLook;
    ProgressLook ServerWindowLook() => serverWindowLook ??= new(Native.ServerWindowCanvas.Movie, Native.ServerWindowCanvas.Ask)
    {
        NoMovie = true,
        Shown = () => ServerWindowOpen ? serverWindowMovie : null,
        IsNative = () => serverWindow?.Native != null,
        Again = () =>
        {
            if (!ServerWindowDrawn) { ServerWindowsNow.Close(); CloseServerWindowMovie(); return; }
            serverWindow.Keep();
            serverWindowMovie = serverWindowMovie.ReplacedBy(NewServerWindowView);
        },
    };

    /// <summary>The window can be drawn here; it has no movie to fall back to.</summary>
    bool ServerWindowDrawn => PagesFor(ServerWindowLook()) || BoardArt(ServerWindowLook()) != null;

    MovieDialog NewServerWindowView()
    {
        var c = serverWindow;
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(ServerWindowLook(), c, PhoneServerWindow.LayoutWidth,
            () => { var h = new ServerWindowHost(c); return (h, (art, image, missing) => new Native.ServerWindowCanvas(h, assets, art, image, missing)); },
            kit =>
            {
                var page = new PhoneServerWindow(kit);
                c.Native = page.View;
                return (new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; }), page);
            });
    }

    void CloseServerWindowMovie()
    {
        if (serverWindowMovie is not { } m) return;
        serverWindowMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    void ServerWindowShot()
    {
        ServerWindowFixture.Connect(ServerWindowsNow);
        ServerWindowFixture.Open(ServerWindowsNow, 1, ServerWindowFixture.Board);
        ServerWindowsNow.TakeNotice();
    }
    void ServerNoticeShot()
    {
        ServerWindowFixture.Connect(ServerWindowsNow);
        ServerWindowFixture.Open(ServerWindowsNow, 1, ServerWindowFixture.Board);
    }

    // ---- the entries in the game menu -----------------------------------------------------------------------------------

    static int serverMenuShown = -1;
    static ServerWindowState serverMenuOf;

    /// <summary>The game menu names what the server offers now.</summary>
    void FollowServerMenu(ServerWindowState state)
    {
        if (serverMenuOf == state && serverMenuShown == state.MenuVersion) return;
        if (gameMenuTable == null && state.Menu.Count == 0) return;
        (serverMenuOf, serverMenuShown) = (state, state.MenuVersion);
        if (LoadGameMenuTable().SetServerEntries(state.Menu.Select(e => e.Title.Line(ServerTextNames, WindowLimits.ShortText)).ToArray())) gameMenu?.RefreshMenu();
    }

    /// <summary>A click on an entry of the server; false for another one.</summary>
    static bool ServerMenuAction(GameMenuDef def)
    {
        if (def.Action != GameMenuActions.AskServerWindow) return false;
        int at = def.Id - GameMenuTable.ServerEntryId;
        var state = ServerWindowsNow;
        if (at >= 0 && at < state.Menu.Count) state.Ask(state.Menu[at].Id);
        return true;
    }

    // ---- the notice line ------------------------------------------------------------------------------------------------

    DepthSlot serverNoticeSlot;
    MovieDialog serverNoticeMovie;
    ServerNoticeController serverNotice;
    HeldWindow spokenNotice;
    /// <summary>The ticker's pictures; the line has no movie of its own.</summary>
    readonly DrawnLook serverNoticeLook = new(Native.ServerNoticeCanvas.Movie, Native.ServerNoticeCanvas.Ask) { NoMovie = true };
    /// <summary>What a finger hits of the line on a phone, in pixels.</summary>
    RectD serverNoticeBox;

    void ServerNoticeSlot(Control ui) =>
        ui.AddChild(serverNoticeSlot = new DepthSlot { Name = "servernotice", Layer = Ms2.Ui.CommonDepth.Damage, MouseFilter = Control.MouseFilterEnum.Ignore });

    void TickServerNotice(ServerWindowState state)
    {
        if (serverNoticeMovie != null && !IsInstanceValid(serverNoticeMovie)) serverNoticeMovie = null;
        if (!state.NoticeVisible) { UnloadServerNotice(); return; }
        if (serverNoticeMovie == null && BoardArtRead(serverNoticeLook)) LoadServerNotice(state);
        if (serverNoticeMovie is not { Released: false }) return;
        serverNotice.Tick();
        if (spokenNotice == state.Notice) return;
        spokenNotice = state.Notice;
        GameTts.SpeakNotice(serverNotice.Spoken(state.Notice));
    }

    void LoadServerNotice(ServerWindowState state)
    {
        if (serverNoticeSlot == null || !IsInstanceValid(serverNoticeSlot) || BoardArt(serverNoticeLook) is not { } art) return;
        var c = serverNotice = new ServerNoticeController { State = state, Names = ServerTextNames, Words = assets.Str, Server = ServerNameNow, TickerShown = () => CommunityPopup is { IsOpen: true } };
        var m = new MovieDialog(assets, c, NewModel(), ScreenMode.PixelSize(GetWindow()), native: NativeServerNotice.NewHost(c)) { PlacedByOwner = true };
        if (c.Native is { } part)
            m.View.AddNative(part.Root, () => new Native.ServerNoticeCanvas(part, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(serverNoticeLook, what);
                UnloadServerNotice();
            }));
        serverNoticeMovie = m;
        serverNoticeSlot.AddChild(m);
    }

    void UnloadServerNotice()
    {
        if (serverNoticeMovie is not { } m) return;
        serverNoticeMovie = null;
        serverNotice.Gone();
        serverNoticeBox = default;
        if (!IsInstanceValid(m)) return;
        m.Host.Unload();
        m.GetParent()?.RemoveChild(m);
        m.QueueFree();
    }

    /// <summary>On a phone the line stands where the ticker does, or under it while that shows a line.</summary>
    void PlaceServerNotice()
    {
        serverNoticeBox = default;
        if (serverNoticeMovie is not { Released: false } m || serverNotice?.Native is not { } part || m.Host?.Entity is not AsDisplayObject at) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.Reach = 0;
            m.FitTo(null);
            return;
        }
        var place = TickerPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, TickerBeside(TouchHudPart.ChatLine), EntranceBeside(TickerBeside), TickerBeside(TouchHudPart.Buttons));
        part.Reach = place.Reach;
        var panel = NativeServerNotice.Panel;
        double more = (place.Reach - panel.H) / 2, down = TickerBoxNow is { IsEmpty: false } ticker ? ticker.Y + ticker.H - (place.Y - more * place.Scale) : 0;
        serverNoticeBox = new(place.X, place.Y - more * place.Scale + down, panel.W * place.Scale, place.Reach * place.Scale);
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y + (float)down - (float)at.y * place.Scale));
    }

    /// <summary>The ticker's box on a phone; empty while it shows nothing.</summary>
    RectD TickerBoxNow => CommunityPopup is { IsOpen: true, Native: not null } ? tickerBox : default;

    bool ServerNoticeAt(Vector2 at) => serverNoticeMovie is { } m && IsInstanceValid(m) && MovieDialog.IsViewShown(m) && m.View.HitsShapesAt(at);
}

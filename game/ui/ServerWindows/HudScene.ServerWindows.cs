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
        (serverNoticeLine.Now as ServerNoticeController)?.Again();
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

    // ---- the notice lines -----------------------------------------------------------------------------------------------

    readonly NoticeLine serverNoticeLine = new(), restartLine = new(), ratesLine = new();
    HeldWindow spokenNotice;
    /// <summary>The ticker's pictures; the lines have no movie of their own.</summary>
    readonly DrawnLook serverNoticeLook = new(Native.ServerNoticeCanvas.Movie, Native.ServerNoticeCanvas.Ask) { NoMovie = true };

    void ServerNoticeSlot(Control ui)
    {
        ui.AddChild(serverNoticeLine.Slot = new DepthSlot { Name = "servernotice", Layer = Ms2.Ui.CommonDepth.Damage, MouseFilter = Control.MouseFilterEnum.Ignore });
        ui.AddChild(restartLine.Slot = new DepthSlot { Name = "restartnotice", Layer = Ms2.Ui.CommonDepth.Damage, MouseFilter = Control.MouseFilterEnum.Ignore });
        ui.AddChild(ratesLine.Slot = new DepthSlot { Name = "ratesnotice", Layer = Ms2.Ui.CommonDepth.Damage, MouseFilter = Control.MouseFilterEnum.Ignore });
    }

    bool TickerShown => CommunityPopup is { IsOpen: true };

    void TickServerNotice(ServerWindowState state)
    {
        if (!TickLine(serverNoticeLine, state.NoticeVisible)) return;
        if (!serverNoticeLine.Stands) LoadLine(serverNoticeLine, new ServerNoticeController
        {
            State = state, Names = ServerTextNames, Words = assets.Str, Server = ServerNameNow,
            Above = () => (TickerShown ? 1 : 0) + (restartLine.Stands ? 1 : 0) + (ratesLine.Stands ? 1 : 0),
        });
        if (serverNoticeLine.Movie is not { Released: false } || serverNoticeLine.Now is not ServerNoticeController notice || spokenNotice == state.Notice) return;
        spokenNotice = state.Notice;
        GameTts.SpeakNotice(notice.Spoken(state.Notice));
    }

    /// <summary>The line can stand, and goes on if it does; its pictures are read first.</summary>
    bool TickLine(NoticeLine line, bool shown)
    {
        if (line.Movie != null && !IsInstanceValid(line.Movie)) line.Movie = null;
        if (!shown) { UnloadLine(line); return false; }
        if (!line.Stands) return BoardArtRead(serverNoticeLook);
        if (line.Movie.Released) return false;
        line.Now.Tick();
        return true;
    }

    void LoadLine(NoticeLine line, NoticeLineController c)
    {
        if (line.Slot == null || !IsInstanceValid(line.Slot) || BoardArt(serverNoticeLook) is not { } art) return;
        line.Now = c;
        var m = new MovieDialog(assets, c, NewModel(), ScreenMode.PixelSize(GetWindow()), native: NativeServerNotice.NewHost(c)) { PlacedByOwner = true };
        if (c.Native is { } part)
            m.View.AddNative(part.Root, () => new Native.ServerNoticeCanvas(part, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(serverNoticeLook, what);
                UnloadServerNotice();
            }));
        line.Movie = m;
        line.Slot.AddChild(m);
    }

    void UnloadServerNotice()
    {
        UnloadLine(serverNoticeLine);
        UnloadLine(restartLine);
        UnloadLine(ratesLine);
    }

    static void UnloadLine(NoticeLine line)
    {
        if (line.Movie is not { } m) return;
        line.Movie = null;
        line.Now.Gone();
        line.Box = default;
        line.Drawn = default;
        if (!IsInstanceValid(m)) return;
        m.Host.Unload();
        m.GetParent()?.RemoveChild(m);
        m.QueueFree();
    }

    /// <summary>On a phone the lines stand where the ticker does, or under it while that shows a line: first the restart's, which stays, then the rates'.</summary>
    void PlaceServerNotice()
    {
        // each button of the ring by itself, as the upper icons see them; under a window there is nothing to keep off
        System.Span<RectD> ring = stackalloc RectD[(int)TouchButton.Cancel];
        int n = 0;
        if (touchPlaced && !PhoneWindows.Covers)
            for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
                if (touchLayout.Radius(b) is > 0 and var r) ring[n++] = new(touchLayout.X(b) - r, touchLayout.Y(b) - r, 2 * r, 2 * r);
        RectD first = TickerBoxNow, above = first;
        foreach (var line in (System.ReadOnlySpan<NoticeLine>)[restartLine, ratesLine, serverNoticeLine])
        {
            PlaceLine(line, first, above, ring[..n]);
            if (line.Box.IsEmpty) continue;
            if (first.IsEmpty) first = line.Box;
            above = line.Box;
        }
    }

    void PlaceLine(NoticeLine line, RectD first, RectD above, System.ReadOnlySpan<RectD> buttons)
    {
        line.Box = default;
        line.Drawn = default;
        if (line.Movie is not { Released: false } m || line.Now?.Native is not { } part || m.Host?.Entity is not AsDisplayObject at) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            part.Reach = 0;
            m.FitTo(null);
            return;
        }
        var place = TickerPlaceOn(m);
        part.Reach = place.Reach;
        var panel = NativeServerNotice.Panel;
        var box = line.Box = place.Box(PhoneUi.ScreenOf(GetWindow()), panel.W, panel.H, first, above, buttons);
        float x = (float)box.X, y = (float)(box.Y + (place.Reach - panel.H) / 2 * place.Scale);
        line.Drawn = new(x, y, (float)panel.W * place.Scale, (float)panel.H * place.Scale);
        m.FitTo(new FitPlace(place.Scale, x - (float)at.x * place.Scale, y - (float)at.y * place.Scale));
    }

    /// <summary>The ticker's box on a phone; empty while it shows nothing.</summary>
    RectD TickerBoxNow => CommunityPopup is { IsOpen: true, Native: not null } ? tickerBox : default;
    /// <summary>What a finger hits of the lines on a phone, in pixels.</summary>
    RectD ServerLinesBox => restartLine.Box.Union(ratesLine.Box).Union(serverNoticeLine.Box);

    /// <summary>A line on a phone lies over the place, with what is seen of it.</summary>
    bool UnderServerLines(Rect2 r) => Under(restartLine, r) || Under(ratesLine, r) || Under(serverNoticeLine, r);
    static bool Under(NoticeLine line, Rect2 r) => line.Drawn.Size.X > 0f && line.Drawn.Intersects(r);

    /// <summary>The place, or the one right below the lines that lie over it: they stand one under the other.</summary>
    Rect2 BelowServerLines(Rect2 r, float gap)
    {
        foreach (var line in (System.ReadOnlySpan<NoticeLine>)[restartLine, ratesLine, serverNoticeLine])
            if (Under(line, r)) r.Position = r.Position with { Y = Mathf.Ceil(line.Drawn.End.Y + gap) };
        return r;
    }

    bool ServerNoticeAt(Vector2 at) => LineAt(serverNoticeLine, at) || LineAt(restartLine, at) || LineAt(ratesLine, at);
    static bool LineAt(NoticeLine line, Vector2 at) => line.Movie is { } m && IsInstanceValid(m) && MovieDialog.IsViewShown(m) && m.View.HitsShapesAt(at);
}

/// <summary>One of the server's lines on the HUD: its place in the layers, and while it stands its dialog.</summary>
sealed class NoticeLine
{
    public DepthSlot Slot;
    public MovieDialog Movie;
    public NoticeLineController Now;
    /// <summary>What a finger hits of it on a phone, in pixels.</summary>
    public RectD Box;
    /// <summary>What is seen of it on a phone, in pixels.</summary>
    public Rect2 Drawn;
    public bool Stands => Movie != null;
}

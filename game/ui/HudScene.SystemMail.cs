using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UISystemMailNotifyDialog (0x4edc, movie uisystemmailnotifydialog), the user condition event's reward mail popup, as
/// <see cref="SystemMailNotifyDialogController"/>. The session keeps the controller (the C++ object lives for the run and takes the
/// UserConditionEvent packet with no movie); the HUD gives it its hooks, opens it on NotifyCompleteMyPC (FUN_1412a5e60) while a mail is
/// pending, makes a movie on each open and runs its 500 ms tick (vfunc_72) each frame.
/// </summary>
public partial class HudScene
{
    MovieDialog systemMailMovie;
    Action unwatchSystemMail;

    bool SystemMailOpen => systemMailMovie != null && Ms2Godot.Net.LiveSession.Instance?.SystemMailNotify is { IsClosed: false };

    void WatchSystemMail()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (live == null || unwatchSystemMail != null) return;
        var c = live.SystemMailNotify;
        c.BoundModel = hudModel;
        c.Coming = () => mailNoteArt.Start(assets, page: false);
        c.NowMs = () => Time.GetTicksMsec();
        c.JobGroup = () => hudModel.HasLocalPlayer ? LocalJobs().JobGroupId : null;
        c.PlaySound = key => FieldAudio.Instance?.PlayUi(key);
        c.DialogOpen = () => SystemMailOpen;
        c.Open = OpenSystemMail;
        c.ChatCommand = text => live.SendChat(new Ms2.Net.Packets.UserChatRequest(0, text, "", 0));
        c.SubScene = () => MovieLayerHost.Layers.InFieldSubScene ? SystemMailNotifyDialogController.GameSubScene : 0;
        void OnUnloaded()
        {
            if (systemMailMovie == null) return;
            systemMailMovie.Host.Unload();
            systemMailMovie.QueueFree();
            systemMailMovie = null;
        }
        c.Unloaded += OnUnloaded;
        live.OwnPcCreated += c.OnOwnPcCreated;
        unwatchSystemMail = () =>
        {
            if (systemMailMovie != null) c.CloseAtSceneLeave();      // CloseClosableDialogs: flag 2 is not set
            c.Unloaded -= OnUnloaded;
            live.OwnPcCreated -= c.OnOwnPcCreated;
            c.Open = null;
            c.Coming = null;
            c.DialogOpen = () => false;
        };
        if (c.HasPendingMail) c.Coming();
        if (live.SelfObjectId >= 0) c.OnOwnPcCreated();     // the own PC came before this HUD
        live.Ontime.Flush();                                // an on-time event that came before this HUD
    }

    /// <summary>FUN_141924680 (uidialog.cpp:445): the movie made when it is not up.</summary>
    void OpenSystemMail()
    {
        if (SystemMailOpen || Ms2Godot.Net.LiveSession.Instance?.SystemMailNotify is not { } c) return;
        var m = NewSystemMailView(c);
        systemMailMovie = m;
        GD.Print($"system mail: load={m.Loaded} shown={c.Shown} pending={c.Pending}");
        uiRoot.AddChild(m);
    }

    readonly Native.DrawnArt mailNoteArt = new(Native.MailNoteCanvas.Movie, Native.MailNoteCanvas.Ask);

    MovieDialog NewSystemMailView(SystemMailNotifyDialogController c)
    {
        c.Native = null;
        var size = ScreenMode.PixelSize(GetWindow());
        if (mailNoteArt.Take(assets) is not { } art) return new MovieDialog(assets, c, hudModel, size);
        var host = new MailNoteHost(c, PhoneUi.Chosen(GetWindow()) ? MailRoom() : null);
        var m = new MovieDialog(assets, c, hudModel, size, native: host);
        m.View.ShowNative(new Native.MailNoteCanvas(host, assets, art, m.View.ResolveImage, what =>
        {
            mailNoteArt.Refuse(what);
            ShowSystemMailAnew();
        }));
        return m;
    }

    MailNoteRoom MailRoom()
    {
        var screen = PhoneUi.ScreenOf(GetWindow());
        var (left, right, over, _) = FreeAbove(screen, DungeonLobbyOpen ? phoneLobbyBottom : 0f);
        return MailRoomIn(screen, left, right, over);
    }

    /// <summary>On a phone the note hangs between what stands at the upper edge, as large as its button has to be for a finger.</summary>
    internal static MailNoteRoom MailRoomIn(Ms2.Ui.Phone.PhoneScreen screen, float left, float right, float over)
    {
        var metrics = new Ms2.Ui.Phone.PhoneMetrics(screen, 0);
        const double units = MailNoteWindow.ButtonWide + 8 + MailNoteWindow.EventWide;
        double least = (double)metrics.Tap / MailNoteWindow.ButtonWide, scale = metrics.Button / MailNoteWindow.ButtonTall * Math.Clamp(Settings.TextSize / 100.0, 1, 2);
        // it grows with the text as far as there is room
        scale = Math.Max(least, Math.Min(scale, (right - left - 2 * metrics.Gap) / units));
        return new MailNoteRoom(scale, (left + right) / 2.0, Math.Max(screen.Top, over) + metrics.Gap, metrics.Foot);
    }

    /// <summary>The note that is up opens once more, drawn the way that is chosen now and on the screen as it is now.</summary>
    void ShowSystemMailAnew()
    {
        if (!SystemMailOpen || !IsInsideTree()) return;
        var c = Ms2Godot.Net.LiveSession.Instance.SystemMailNotify;
        bool open = !c.IsOnTime && c.EventOpen;
        var old = systemMailMovie;
        systemMailMovie = null;
        old.Host.Unload();
        old.QueueFree();
        OpenSystemMail();
        if (open) c.ShowClick();      // it opens with the button alone after the first time
    }

    /// <summary>"Original windows" was switched: a note that is up changes at once.</summary>
    void ShowSystemMailAsChosen()
    {
        if (SystemMailOpen && (Ms2Godot.Net.LiveSession.Instance.SystemMailNotify.Native != null) == OptionArt.MovieChosen) ShowSystemMailAnew();
    }

    /// <summary>Scripted runs: the popup's state, for the log.</summary>
    public string SystemMailText()
    {
        var c = Ms2Godot.Net.LiveSession.Instance?.SystemMailNotify;
        return $"system mail open={SystemMailOpen} shown={c?.Shown} pending={c?.Pending} noticed={c?.Noticed} slot={c?.SlotKey} "
            + $"hideAt={c?.HideAt} url={(string.IsNullOrEmpty(c?.Url) ? "" : "set")}";
    }
}

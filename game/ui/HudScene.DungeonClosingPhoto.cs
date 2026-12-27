using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>
/// The dungeon closing photo, UIDungeonClosingPhotoDialog (0x4f19, movie uidungeonclosingphotodialog; uidungeonclosingphotodialog.cpp). The
/// RoomDungeon closing photo packet (KMS mode 10, GMS2 0x0B) reaches OnClosingPhotoPacket (@0x140e0eb40, :377), which
/// <see cref="DungeonClosingPhotoWindow"/> carries out; the photo opens now or after the 2000 ms banner. Each member's clip asks for its
/// render target by the entry's index ("img://&lt;movie&gt;:avatar/&lt;w&gt;/&lt;h&gt;/&lt;index&gt;"); the host answers with a view of a copy
/// of that character, made from its look on the field.
/// </summary>
public partial class HudScene
{
    DungeonClosingPhotoDialogController closingPhoto;
    MovieDialog closingPhotoMovie;
    /// <summary>The entries' render targets (m_avatar's views): one copy of each member, only while the photo is up.</summary>
    readonly Dictionary<int, AvatarView> closingPhotoViews = new();
    DungeonClosingPhotoWindow closingPhotoWindow;

    bool ClosingPhotoOpen => closingPhoto != null && !closingPhoto.IsClosed;

    DungeonClosingPhotoWindow ClosingPhotoWindow() => closingPhotoWindow ??= NewClosingPhotoWindow();

    DungeonClosingPhotoWindow NewClosingPhotoWindow()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        return new DungeonClosingPhotoWindow
        {
            Tables = hudModel.Tables,
            ShownName = name => hudModel.ShownName(name),
            NowMs = () => (long)Time.GetTicksMsec(),
            HasLocalPlayer = () => hudModel.HasLocalPlayer,
            FindPlayer = uid => live?.LookOfCharacter(uid) is { } look ? new ClosingActor(look.CharacterId, look.Name, look.Job, look) : null,
            PlayWinPose = PlayClosingPhotoWinPose,
            LocalCharacterId = () => live?.Me?.User?.CharacterId ?? 0,
            FieldId = () => live?.WorldFieldId ?? 0,       // WorldService::GetFieldId: 0 from a GameToGame on (uidungeonclosingphotodialog.cpp:224)
            Open = OpenClosingPhoto,
            IsOpen = () => ClosingPhotoOpen,
            CloseWindow = CloseClosingPhoto,
            CloseWindowAtOnce = CloseClosingPhotoAtOnce,
            OpenReward = () => RewardWindow().OnOpenRequested(),
            Refused = () => RewardWindow().OnPhotoRefused(),
            MassivePanel = (type, text, ms) =>
            {
                MassiveEventPane();
                if (massiveEvent == null) return false;
                massiveEvent.SetPanel(type, text, ms);
                return true;
            },
            SystemSound = key => FieldAudio.Instance?.PlayUi(key),
            SystemNotice = text => SystemNoticeText(text),
            Buddies = CommunityBook(),
        };
    }

    /// <summary>OnClosingPhotoPacket (@0x140e0eb40, :377).</summary>
    void OnDungeonClosingPhoto(byte result, IReadOnlyList<ClosingPhotoEntry> members)
    {
        dungeonModel ??= NewModel(hudModel);
        ClosingPhotoWindow().Tables = dungeonModel.Tables;
        ClosingPhotoWindow().OnClosingPhotoPacket(result, members);
    }

    /// <summary>FUN_141924680 (uidialog.cpp:445): the photo opens unless there is no local player.</summary>
    bool OpenClosingPhoto()
    {
        if (ClosingPhotoOpen) return true;
        if (!hudModel.HasLocalPlayer) return false;
        if (GuideRefusesOpen("DungeonClosingPhotoDialog")) return false;
        dungeonModel ??= NewModel(hudModel);
        var c = new DungeonClosingPhotoDialogController { Window = ClosingPhotoWindow() };
        var m = NewClosingPhotoView(c);
        if (!m.Loaded)
        {
            // no movie, so no close timer either: an open photo would hold the result window back until the field is left
            GD.PushWarning("dungeon closing photo: the movie did not load");
            m.Host.Unload();
            m.QueueFree();
            return false;
        }
        c.Unloaded += () =>
        {
            FreeClosingPhotoViews();
            if (closingPhoto != c || closingPhotoMovie is not { } shown) return;
            closingPhotoMovie = null;
            shown.Host.Unload();
            shown.QueueFree();
        };
        closingPhoto = c; closingPhotoMovie = m;
        GD.Print($"dungeon closing photo: {c.Window.Entries.Count} members load={m.Loaded}");
        uiRoot.AddChild(m);
        return true;
    }

    /// <summary>The photo drawn by the engine, or by its movie (the option "Original windows").</summary>
    MovieDialog NewClosingPhotoView(DungeonClosingPhotoDialogController c)
    {
        var art = ClosingPhotoView.Art.Finish(assets);
        var host = art == null ? null : NewClosingPhotoHost(c);
        var m = new MovieDialog(assets, c, dungeonModel ??= NewModel(hudModel), ScreenMode.PixelSize(GetWindow()), native: host);
        if (m.View is not { } v) return m;
        // each member's loadRenderTarget asks for "img://<movie>:avatar/<w>/<h>/<index>": the copy of that character in its own view
        string avatar = "img://" + m.Host.Id + ":avatar/";
        v.ImageLookup = url => url.StartsWith(avatar, StringComparison.OrdinalIgnoreCase) ? ClosingPhotoPicture(c, url) : null;
        if (host == null) return m;
        OnPhoneStage(m, ClosingPhotoView.Laid);
        v.ShowNative(new Native.ClosingPhotoCanvas(host, i => v.ResolveImage(FormattableString.Invariant(
            $"{avatar}{Native.ClosingPhotoCanvas.PictureWidth(host.Window.Layout)}/{Native.ClosingPhotoCanvas.AvatarHeight}/{i}")), assets, art, v.ResolveImage, what =>
        {
            ClosingPhotoView.Art.Refuse(what);
            if (closingPhotoMovie == m && IsInsideTree()) ClosingPhotoView.Show();
        }));
        return m;
    }

    /// <summary>A phone's photo is the same with letters that can be read and buttons a finger hits, by the size of the screen.</summary>
    ClosingPhotoHost NewClosingPhotoHost(DungeonClosingPhotoDialogController c)
    {
        var metrics = ClosingPhotoView.Laid = ClosingPhotoMetrics();
        if (metrics == null) return new(c);
        double unit = 1 / PhoneStageScale(metrics.Screen);
        return new(c, metrics.Small * unit, metrics.Tap * unit);
    }

    /// <summary>The pixels to a unit of the stage with which a whole picture of 1920x1080 units (the photo, the result) fills a phone's
    /// screen: a small screen with many pixels has the client's own stage in pixels, where the picture would be a small one in the middle.</summary>
    static double PhoneStageScale(PhoneScreen screen) => Math.Min(screen.Width / ClosingPhotoLayout.Width, screen.Height / ClosingPhotoLayout.Height);

    static void OnPhoneStage(MovieDialog m, PhoneMetrics laid)
    {
        if (laid == null) return;
        m.PlacedByOwner = true;
        m.SetStageScale((float)PhoneStageScale(laid.Screen));
    }

    /// <summary>The window was made for another screen: another phone's, or a phone's and there is none now, or the other way round.</summary>
    internal static bool OtherSizes(PhoneMetrics laid, PhoneMetrics now) => now == null || laid == null ? now != laid : !now.Same(laid);

    PhoneMetrics ClosingPhotoMetrics() => PhoneUi.Chosen(GetWindow()) ? PhoneUi.MetricsFor(GetWindow(), (int)ClosingPhotoLayout.Width) : null;

    Texture2D ClosingPhotoPicture(DungeonClosingPhotoDialogController c, string url)
    {
        if (c.IsClosed || EntryIndexOf(url) is not { } idx || idx < 0 || idx >= c.Window.Entries.Count) return null;
        if (AvatarView.SizeOf(url) is not { } size) return null;
        // a phone's cards say how wide the picture is, and with their count they change
        if (closingPhotoViews.TryGetValue(idx, out var view) && view.Size != size)
        {
            view.QueueFree();
            closingPhotoViews.Remove(idx);
            view = null;
        }
        if (view == null)
        {
            var e = c.Window.Entries[idx];
            // the look of the packet's time, as the client's copy: the member can have left the field since, and a view without a look is the own character
            if (e.Avatar == null || e.Actor?.Look is not Ms2Godot.Net.CharacterLook look) return null;
            view = AvatarView.Create(assets.Packs, Settings.NifXml, size, e.Avatar, other: look);
            if (view == null) return null;
            closingPhotoViews[idx] = view;
            AddChild(view);
            c.Window.AvatarReady(e);       // vfunc_25: the entry's pose
        }
        return view.Image;
    }

    /// <summary>The photo in the list of the windows that follow the option and the screen.</summary>
    sealed class PhotoView : PlainView
    {
        public HudScene Hud;
        public readonly MailPictures Art = new(Native.ClosingPhotoCanvas.Movie, Native.ClosingPhotoCanvas.Ask);
        /// <summary>The phone's sizes the photo was made for, null for a PC's.</summary>
        public PhoneMetrics Laid;

        public override PhonePlainWindow Phone => null;
        public override void Prepare() => Art.Prepare(Hud.assets);

        public override void Show()
        {
            if (Hud.ClosingPhotoOpen && Hud.closingPhotoMovie != null && (Art.Finish(Hud.assets) != null) != (Hud.closingPhoto.Native != null)) Replace();
        }

        public override void Relayout(PhoneScreen? now)
        {
            if (!Hud.ClosingPhotoOpen || Hud.closingPhotoMovie == null || Hud.closingPhoto.Native == null) return;
            if (OtherSizes(Laid, Hud.ClosingPhotoMetrics())) Replace();
        }

        void Replace() => Hud.closingPhotoMovie = Hud.closingPhotoMovie.ReplacedBy(() => Hud.NewClosingPhotoView(Hud.closingPhoto));
    }

    PhotoView closingPhotoView;
    PhotoView ClosingPhotoView => closingPhotoView ??= new() { Hud = this };

    /// <summary>The entry's copy takes the win pose (weapons held and the battle face, whatever the member's own combat state).</summary>
    void PlayClosingPhotoWinPose(ClosingEntry e)
    {
        var entries = closingPhotoWindow?.Entries;
        if (entries == null) return;
        for (int i = 0; i < entries.Count; i++)
            if (entries[i] == e && closingPhotoViews.TryGetValue(i, out var view)) { view.PlayWinPose(); return; }
    }

    /// <summary>The entry index of an "img://&lt;movie&gt;:avatar/&lt;w&gt;/&lt;h&gt;/&lt;index&gt;" url (the clip's loadRenderTarget argument).</summary>
    public static int? EntryIndexOf(string url)
    {
        int i = url.IndexOf(":avatar/", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        var parts = url[(i + 8)..].Split('/');
        return parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) ? idx : null;
    }

    void FreeClosingPhotoViews()
    {
        foreach (var v in closingPhotoViews.Values) v.QueueFree();
        closingPhotoViews.Clear();
    }

    /// <summary>The timer's close, vfunc_67 (vfunc_72 :243): UIDialog's close with its tween; the movie's OnEndClose unloads it, and the
    /// controller's Unloaded (<see cref="OpenClosingPhoto"/>) frees the views and the movie. The movie is not unloaded here: that cut
    /// the tween and left the controller closing (vfunc_55 0) with no movie to end it. A movie that has not loaded closes at once.</summary>
    void CloseClosingPhoto()
    {
        if (!ClosingPhotoOpen) return;
        if (closingPhotoMovie is { Loaded: false }) closingPhoto.CloseAtOnce();
        else closingPhoto.Close();
    }

    /// <summary>The scene leave and the field unload: CloseClosableDialogs' vfunc_68 (uiservice.cpp:1496-1510), the close at once; the
    /// controller's Unloaded frees the views and the movie.</summary>
    void CloseClosingPhotoAtOnce()
    {
        if (ClosingPhotoOpen) closingPhoto.CloseAtOnce();
    }

    /// <summary>vfunc_72 (@0x140e0e090), per frame, also while the photo is closed.</summary>
    void TickClosingPhoto() => closingPhotoWindow?.Tick();

    /// <summary>Scripted runs: the state of the photo, for the log.</summary>
    public string ClosingPhotoText() => closingPhotoWindow == null ? "none"
        : $"{(ClosingPhotoOpen ? "open" : "closed")} members={closingPhotoWindow.Entries.Count} shown={closingPhoto?.Shown} load={closingPhotoMovie?.Loaded} views={closingPhotoViews.Count} pending={closingPhotoWindow.OpenOrPending} field={closingPhotoWindow.PacketField}";
}

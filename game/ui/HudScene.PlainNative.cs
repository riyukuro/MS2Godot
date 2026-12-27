using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The dungeon windows that the engine draws, on the desktop and for fingers, and when the movie's window opens instead: with
/// the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    /// <summary>One of these windows, whatever it shows.</summary>
    abstract class PlainView
    {
        public abstract void Prepare();
        /// <summary>The open window in the form that is chosen now.</summary>
        public abstract void Show();
        /// <summary>Another screen: a page for fingers is laid out for it, unless it is already.</summary>
        public abstract void Relayout(PhoneScreen? now = null);
        /// <summary>The page for fingers while it is open.</summary>
        public abstract PhonePlainWindow Phone { get; }
    }

    /// <summary>The window of a controller of type <typeparamref name="C"/>: how its two forms are made, and where the scene keeps it.</summary>
    sealed class PlainView<C, TModel> : PlainView where C : UiController, IPlainOwner<TModel> where TModel : PlainModel, new()
    {
        public HudScene Hud;
        public MailPictures Art;
        public Func<C, Native.NativeWindowArt, NativeWindowHost> Desktop;
        public Func<NativeWindowHost, Native.NativeWindowArt, Func<string, Texture2D>, Action<string>, Native.NativeWindowCanvas> Draws;
        public Func<PhoneKit, PhonePlainWindow<TModel>> Page;
        public Func<UiModel> Model;
        /// <summary>The open window's controller and movie; null while it is closed.</summary>
        public Func<(C Controller, MovieDialog Movie)> Open;
        public Action<MovieDialog> Keep;
        bool phoneBroken;           // the page lacked a picture: the desktop's window opens instead

        bool PhoneChosen => !phoneBroken && PhoneUi.Chosen(Hud.GetWindow());
        public override void Prepare() { if (!PhoneChosen) Art.Prepare(Hud.assets); }

        public MovieDialog New(C c)
        {
            c.Native = null;
            if (NewPhone(c) is { } phone) return phone;
            var art = Art.Finish(Hud.assets);
            var native = art == null ? null : Desktop(c, art);
            var m = new MovieDialog(Hud.assets, c, Model(), ScreenMode.PixelSize(Hud.GetWindow()), native: native);
            if (m.View != null && native != null)
                m.View.ShowNative(Draws(native, art, m.View.ResolveImage, what => { Art.Refuse(what); Again(m); }));
            return m;
        }

        MovieDialog NewPhone(C c)
        {
            if (!PhoneChosen || PhoneUi.For(Hud.assets, Hud.GetWindow(), PhonePlainWindow.LayoutWidth) is not { } set) return null;
            var host = PhonePlainHost.Over(c, Page(set.Kit()));
            var m = new MovieDialog(Hud.assets, c, Model(), ScreenMode.PixelSize(Hud.GetWindow()), native: host);
            m.View?.ShowNative(new Native.PhonePlainCanvas(c.Movie, host, Hud.assets, set, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"{c.Movie}: the desktop's window opens, the phone's lacks a picture ({what})");
                phoneBroken = true;
                Again(m);
            }));
            return m;
        }

        void Again(MovieDialog m) { if (Open().Movie == m && Hud.IsInsideTree()) Replace(); }

        public override PhonePlainWindow Phone =>
            Open() is { Movie: { } m } && IsInstanceValid(m) && m.View?.Native is Native.PhonePlainCanvas c ? c.Window : null;

        public override void Relayout(PhoneScreen? now)
        {
            if (Phone is { } page && now?.Layout != page.M.Screen.Layout) Replace();
        }

        public override void Show()
        {
            if (Open() is { Controller: { } c, Movie: not null } && (PhoneChosen || Art.Finish(Hud.assets) != null) != (c.Native != null)) Replace();
        }

        void Replace()
        {
            var (c, m) = Open();
            Keep(m.ReplacedBy(() => New(c)));
        }
    }

    /// <summary>A part of the display that only shows something, drawn by the engine or by its movie. A phone shows the same part, larger
    /// and in a place of its own.</summary>
    sealed class PartView<C, TPart> : PlainView where C : UiController where TPart : NativeShownPart
    {
        public HudScene Hud;
        public MailPictures Art;
        public Func<C, NativePartHost> Host;
        public Func<C, TPart> Part;
        public Func<TPart, Native.NativeWindowArt, Func<string, Texture2D>, Action<string>, Native.NativeWindowCanvas> Draws;
        public Func<UiModel> Model;
        public Func<(C Controller, MovieDialog Movie)> Open;
        public Action<MovieDialog> Keep;
        /// <summary>Between the part's frame and its drawing.</summary>
        public Action Ticked;

        public override PhonePlainWindow Phone => null;
        public override void Relayout(PhoneScreen? now) { }
        public override void Prepare() => Art.Prepare(Hud.assets);

        public MovieDialog New(C c)
        {
            var art = Art.Finish(Hud.assets);
            var m = new MovieDialog(Hud.assets, c, Model(), ScreenMode.PixelSize(Hud.GetWindow()), native: art == null ? null : Host(c)) { PlacedByOwner = art != null };
            if (m.View == null) return m;
            m.View.Ticked = Ticked;
            if (art != null && Part(c) is { } part)
                m.View.AddNative(part.Root, () => Draws(part, art, m.View.ResolveImage, what =>
                {
                    Art.Refuse(what);
                    if (Hud.IsInsideTree()) Show();
                }));
            return m;
        }

        public override void Show()
        {
            var (c, m) = Open();
            if (c != null && m != null && (Art.Finish(Hud.assets) != null) != (c.PartHost != null)) Keep(m.ReplacedBy(() => New(c)));
        }
    }

    PlainView[] plainViews;
    PlainView[] PlainViews => plainViews ??= [.. new PlainView[] { BossRewardView, LobbyView, PopupRewardView, FinderView, RoomView, ClockView, TriggerClockView, GaugeView, ClosingPhotoView, RewardView, SettingPickView, SelectPickView, SearchView }, .. FieldRewardsThere ? new PlainView[] { FieldRewardsView } : []];

    void PreparePlainArts() { foreach (var v in PlainViews) v.Prepare(); }
    void ShowPlainWindows() { foreach (var v in PlainViews) v.Show(); }
    void RelayoutPhonePlain(PhoneScreen? now = null) { foreach (var v in PlainViews) v.Relayout(now); }
    bool PhonePlainOpen
    {
        get
        {
            foreach (var v in PlainViews) if (v.Phone != null) return true;
            return false;
        }
    }

    PlainView<DungeonPopupRewardController, PopupRewardModel> popupRewardView;
    PlainView<DungeonPopupRewardController, PopupRewardModel> PopupRewardView => popupRewardView ??= new()
    {
        Hud = this, Model = () => dungeonModel ??= NewModel(hudModel), Art = new(Native.PopupRewardCanvas.Movie, Native.PopupRewardCanvas.Ask),
        Desktop = static (c, art) => new PopupRewardWindowHost(c, Native.PopupRewardCanvas.PlacesOf(art.Pictures)), Page = static kit => new PhonePopupRewardWindow(kit),
        Draws = (host, art, image, missing) => new Native.PopupRewardCanvas((PopupRewardWindowHost)host, assets, art, image, missing),
        Open = () => (dungeonPopupReward, dungeonPopupRewardMovie), Keep = m => dungeonPopupRewardMovie = m,
    };

    PlainView<DungeonRoomDialogController, RoomModel> roomView;
    PlainView<DungeonRoomDialogController, RoomModel> RoomView => roomView ??= new()
    {
        Hud = this, Model = () => dungeonModel ??= NewModel(hudModel), Art = new(Native.RoomCanvas.Movie, Native.RoomCanvas.Ask),
        Desktop = static (c, _) => new RoomWindowHost(c), Page = static kit => new PhoneRoomWindow(kit),
        Draws = (host, art, image, missing) => new Native.RoomCanvas((RoomWindowHost)host, assets, art, image, missing),
        Open = () => (dungeonRoom, dungeonRoomMovie), Keep = m => dungeonRoomMovie = m,
    };

    PlainView<DungeonControlCenterController, FinderModel> finderView;
    PlainView<DungeonControlCenterController, FinderModel> FinderView => finderView ??= new()
    {
        Hud = this, Model = () => dungeonModel ??= NewModel(hudModel), Art = new(Native.FinderCanvas.Movie, Native.FinderCanvas.Ask),
        Desktop = static (c, art) => new FinderWindowHost(c, info: Native.FinderCanvas.HasInfo(art.Pictures)), Page = static kit => new PhoneFinderWindow(kit),
        Draws = (host, art, image, missing) => new Native.FinderCanvas((FinderWindowHost)host, assets, art, image, missing),
        Open = () => (dungeonControlCenter, dungeonControlCenterMovie), Keep = m => dungeonControlCenterMovie = m,
    };

    PlainView<BossRewardPreviewDialogController, BossRewardModel> bossRewardView;
    PlainView<BossRewardPreviewDialogController, BossRewardModel> BossRewardView => bossRewardView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(Native.BossRewardCanvas.Movie, Native.BossRewardCanvas.Ask),
        Desktop = static (c, _) => new BossRewardWindowHost(c), Page = static kit => new PhoneBossRewardWindow(kit),
        Draws = (host, art, image, missing) => new Native.BossRewardCanvas((BossRewardWindowHost)host, assets, art, image, missing),
        Open = () => (bossRewardPreview, bossRewardPreviewMovie), Keep = m => bossRewardPreviewMovie = m,
    };

    PartView<DungeonLobbyController, NativeLobbyTitle> lobbyView;
    PartView<DungeonLobbyController, NativeLobbyTitle> LobbyView => lobbyView ??= new()
    {
        Hud = this, Model = () => dungeonModel, Art = new(Native.DungeonLobbyCanvas.Movie, Native.DungeonLobbyCanvas.Ask),
        Host = NativeLobbyTitle.NewHost, Part = static c => c.Title, Ticked = TickPhoneLobby,
        Draws = (part, art, image, missing) => new Native.DungeonLobbyCanvas(part, assets, art, image, missing),
        Open = () => (dungeonLobby, dungeonLobbyMovie), Keep = m => dungeonLobbyMovie = m,
    };
}

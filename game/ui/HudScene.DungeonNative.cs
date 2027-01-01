using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The dungeon windows that the engine draws, on the desktop and for fingers, and when the movie's window opens instead: with
/// the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    /// <summary>One of these windows: a row of <see cref="ProgressLooks"/> over a controller of type <typeparamref name="C"/>.</summary>
    sealed class PlainLook<C, TModel>(string movie, Action<Native.NativePictures> ask) : ProgressLook(movie, ask) where C : UiController, IPlainOwner<TModel> where TModel : PlainModel, new()
    {
        public Func<C, Native.NativeWindowArt, NativeWindowHost> Desktop;
        public Func<NativeWindowHost, Native.NativeWindowArt, Func<string, Texture2D>, Action<string>, Native.NativeWindowCanvas> Draws;
        public Func<PhoneKit, PhonePlainWindow<TModel>> Pages;
    }

    /// <summary>The row of a window, with where the scene keeps it while it is open.</summary>
    PlainLook<C, TModel> Row<C, TModel>(PlainLook<C, TModel> look, Func<(C Controller, MovieDialog Movie)> open, Action<MovieDialog> keep)
        where C : UiController, IPlainOwner<TModel> where TModel : PlainModel, new()
    {
        look.Shown = () => open().Movie;
        look.IsNative = () => open().Controller?.Native != null;
        look.Again = () => { var (c, m) = open(); keep(m.ReplacedBy(() => NewPlainView(look, c))); };
        return look;
    }

    MovieDialog NewPlainView<C, TModel>(PlainLook<C, TModel> look, C c) where C : UiController, IPlainOwner<TModel> where TModel : PlainModel, new()
    {
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(look, c, PhonePlainWindow.LayoutWidth,
            () => { var h = look.Desktop(c, look.Art); return (h, (art, image, missing) => look.Draws(h, art, image, missing)); },
            kit => { var page = look.Pages(kit); return (PhonePlainHost.Over(c, page), page); });
    }

    /// <summary>A part of the display that has no page of its own on a phone, whatever it shows: it follows the option and the screen.</summary>
    abstract class DisplayPart
    {
        public abstract void Prepare();
        /// <summary>The open part in the form that is chosen now.</summary>
        public abstract void Show();
        /// <summary>Another screen: a part with sizes for fingers is laid out for it, unless it is already.</summary>
        public virtual void Relayout() { }
    }

    DisplayPart[] displayParts;
    DisplayPart[] DisplayParts => displayParts ??= [LobbyView, ClockView, TriggerClockView, GaugeView, ClosingPhotoView, RewardView, FloatView, StormBarView, KillLogView, FlagGaugeView, PrizeMoneyView];
    void RelayoutDisplayParts() { foreach (var v in DisplayParts) v.Relayout(); }

    /// <summary>A part of the display that only shows something, drawn by the engine or by its movie. A phone shows the same part, larger
    /// and in a place of its own.</summary>
    sealed class PartView<C, TPart> : DisplayPart where C : UiController where TPart : NativeShownPart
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
        /// <summary>The controller is about to be shown in the other form: what it shows stays.</summary>
        public Action<C> Switches;
        /// <summary>A short game that the movie began is played to its end there: another form would begin it anew.</summary>
        public bool PlaysOut;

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
            if (c == null || m == null || PlaysOut && c.PartHost == null) return;
            if ((Art.Finish(Hud.assets) != null) == (c.PartHost != null)) return;
            Switches?.Invoke(c);
            Keep(Hud.OtherForm(m, () => New(c)));
        }
    }

    PlainLook<DungeonPopupRewardController, PopupRewardModel> popupRewardLook;
    PlainLook<DungeonPopupRewardController, PopupRewardModel> PopupRewardLook() => popupRewardLook ??= Row(new PlainLook<DungeonPopupRewardController, PopupRewardModel>(Native.PopupRewardCanvas.Movie, Native.PopupRewardCanvas.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, art) => new PopupRewardWindowHost(c, Native.PopupRewardCanvas.PlacesOf(art.Pictures)), Pages = static kit => new PhonePopupRewardWindow(kit),
        Draws = (host, art, image, missing) => new Native.PopupRewardCanvas((PopupRewardWindowHost)host, assets, art, image, missing),
    }, () => (dungeonPopupReward, dungeonPopupRewardMovie), m => dungeonPopupRewardMovie = m);

    PlainLook<DungeonRoomDialogController, RoomModel> roomLook;
    PlainLook<DungeonRoomDialogController, RoomModel> RoomLook() => roomLook ??= Row(new PlainLook<DungeonRoomDialogController, RoomModel>(Native.RoomCanvas.Movie, Native.RoomCanvas.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, _) => new RoomWindowHost(c), Pages = static kit => new PhoneRoomWindow(kit),
        Draws = (host, art, image, missing) => new Native.RoomCanvas((RoomWindowHost)host, assets, art, image, missing),
    }, () => (dungeonRoom, dungeonRoomMovie), m => dungeonRoomMovie = m);

    PlainLook<DungeonControlCenterController, FinderModel> finderLook;
    PlainLook<DungeonControlCenterController, FinderModel> FinderLook() => finderLook ??= Row(new PlainLook<DungeonControlCenterController, FinderModel>(Native.FinderCanvas.Movie, Native.FinderCanvas.Ask)
    {
        Model = () => dungeonModel ??= NewModel(hudModel),
        Desktop = static (c, art) => new FinderWindowHost(c, info: Native.FinderCanvas.HasInfo(art.Pictures)), Pages = static kit => new PhoneFinderWindow(kit),
        Draws = (host, art, image, missing) => new Native.FinderCanvas((FinderWindowHost)host, assets, art, image, missing),
    }, () => (dungeonControlCenter, dungeonControlCenterMovie), m => dungeonControlCenterMovie = m);

    PlainLook<BossRewardPreviewDialogController, BossRewardModel> bossRewardLook;
    PlainLook<BossRewardPreviewDialogController, BossRewardModel> BossRewardLook() => bossRewardLook ??= Row(new PlainLook<BossRewardPreviewDialogController, BossRewardModel>(Native.BossRewardCanvas.Movie, Native.BossRewardCanvas.Ask)
    {
        Desktop = static (c, _) => new BossRewardWindowHost(c), Pages = static kit => new PhoneBossRewardWindow(kit),
        Draws = (host, art, image, missing) => new Native.BossRewardCanvas((BossRewardWindowHost)host, assets, art, image, missing),
    }, () => (bossRewardPreview, bossRewardPreviewMovie), m => bossRewardPreviewMovie = m);

    PartView<DungeonLobbyController, NativeLobbyTitle> lobbyView;
    PartView<DungeonLobbyController, NativeLobbyTitle> LobbyView => lobbyView ??= new()
    {
        Hud = this, Model = () => dungeonModel, Art = new(Native.DungeonLobbyCanvas.Movie, Native.DungeonLobbyCanvas.Ask),
        Host = NativeLobbyTitle.NewHost, Part = static c => c.Title, Ticked = TickPhoneLobby,
        Draws = (part, art, image, missing) => new Native.DungeonLobbyCanvas(part, assets, art, image, missing),
        Open = () => (dungeonLobby, dungeonLobbyMovie), Keep = m => dungeonLobbyMovie = m,
    };
}

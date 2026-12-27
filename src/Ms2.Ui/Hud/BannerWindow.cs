using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

public enum BannerSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Picture }

/// <summary>The picture beside the list of servers and the box that ends the game (UIBannerAdvertisingDialog), whoever draws it.</summary>
public sealed class BannerView : WindowView
{
    /// <summary>Empty until the picture is there: nothing shows before.</summary>
    public string Picture { get; private set; } = "";
    public Action Changed = static () => { };
    public void Press() => Tell("OnClickImage");
    public void Take(string path) { if (path != Picture) { Picture = path; Changed(); } }
}

/// <summary>Its places are those of uibanneradvertisingdialog.gfx, in the lower right corner of the screen.</summary>
public sealed class BannerWindow : PlacedWindow
{
    public const double Rim = 7, PictureWide = 384, PictureHigh = 150, FrameHigh = 166, Margin = 20;

    static readonly PressSounds sounds = PressSounds.Of((BannerSpot.None, "nothing"), (BannerSpot.Body, "its frame"), (BannerSpot.Bar, "it has no bar"));

    public readonly BannerView View;
    /// <summary>How much larger than on a PC it is, and what a phone's screen has at its right and lower edge that nothing may stand on.</summary>
    public readonly double Scale, Right, Bottom;

    public BannerWindow(BannerView view, double scale = 1, double right = 0, double bottom = 0)
    {
        (View, Scale, Right, Bottom) = (view, scale, right, bottom);
        view.Changed = () => { Relay(PlacedMarks.States | PlacedMarks.Content); Moved(); };
    }

    /// <summary>On a phone it takes up to a quarter of the screen's height and a third of its width.</summary>
    public static double PhoneScale(double w, double h) => Math.Max(1, Math.Min(w / 3 / (PictureWide + 2 * Rim), h / 4 / FrameHigh));

    /// <summary>The picture came: the banner takes the mouse now.</summary>
    public Action Moved = static () => { };
    public override double Width => PictureWide + 2 * Rim;
    public override double Height => FrameHigh;
    public override double BarHeight => 0;
    public bool Shows => View.Picture.Length > 0;
    /// <summary>The movie's frame counts a pixel less than it fills when it is put into the corner.</summary>
    public (double X, double Y) On(double stageW, double stageH) =>
        (stageW - Right - (Width - 1 + Margin) * Scale, stageH - Bottom - (Height - 1 + Margin) * Scale);

    protected override void Lay(PlaceList into)
    {
        if (Shows) into.Add((int)BannerSpot.Picture, 0, Rim, Rim, PictureWide, PictureHigh);
    }

    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;
    protected override void Click(PlaceHit hit, bool shift) { if (hit.Part == (int)BannerSpot.Picture) View.Press(); }
}

/// <summary>The stage side of <see cref="BannerWindow"/>. It takes no mouse before there is a picture.</summary>
public sealed class BannerHost : PlacedWindowHost
{
    public readonly BannerWindow Window;

    public BannerHost(BannerAdvertisingDialogController controller, double scale = 1, double right = 0, double bottom = 0)
        : this(controller, new BannerWindow(new BannerView(), scale, right, bottom)) { }

    BannerHost(BannerAdvertisingDialogController controller, BannerWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.Moved = Resize;
        controller.Native = window.View;
        controller.NativePlace = Put;
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        e.scaleX = e.scaleY = Window.Scale;
        Put(Player.StageW, Player.StageH);
    }

    void Put(double w, double h) { if (Entity != null) (Entity.x, Entity.y) = Window.On(w, h); }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => Window.Shows ? (Window.Width, Window.Height, 0, 0) : default;
    /// <summary>It stands beside the list or the box the player is in.</summary>
    protected override bool PadEntersByItself => false;
}

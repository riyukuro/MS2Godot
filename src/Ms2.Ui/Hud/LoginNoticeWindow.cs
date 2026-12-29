using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the notice at the character list.</summary>
public enum LoginNoticeSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Create }

/// <summary>The notice at the character list drawn by the engine (the places of the movie uiloginnotice).</summary>
public sealed class LoginNoticeWindow : PlacedWindow
{
    public const double PictureWidth = 872, PictureHeight = 530, CreateX = 328, CreateY = 437, CreateWidth = 218, CreateHeight = 69, CloseX = 823, CloseY = 13, CloseSize = 38;

    static readonly PressSounds sounds = PressSounds.Of(
        (LoginNoticeSpot.None, "nothing"), (LoginNoticeSpot.Body, "the picture"), (LoginNoticeSpot.Bar, "there is no title bar to drag"),
        (LoginNoticeSpot.Up, "there is no list"), (LoginNoticeSpot.Down, "there is no list"), (LoginNoticeSpot.Thumb, "there is no list"), (LoginNoticeSpot.Track, "there is no list"));
    public static PressSounds PartSounds => sounds;

    public LoginNoticeView View { get; }
    public LoginNoticeWindow(LoginNoticeView view) : base(0) => View = view;

    public override double Width => PictureWidth;
    public override double Height => PictureHeight;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Add((int)LoginNoticeSpot.Create, 0, CreateX, CreateY, CreateWidth, CreateHeight);
        into.Add((int)LoginNoticeSpot.Close, 0, CloseX, CloseY, CloseSize, CloseSize, pad: false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if (hit.Part == (int)LoginNoticeSpot.Create) View.Create();
    }

    public override (int Part, int Index) PadFirst => ((int)LoginNoticeSpot.Create, 0);
    public override string PadWord(PlaceHit hit) => CreateWord;
    public const string CreateWord = "$s_charselect_create_char";
    readonly object page = new();
    public override object PadPage => page;
}

public sealed class LoginNoticeWindowHost : PlacedWindowHost
{
    public readonly LoginNoticeWindow Window;
    public LoginNoticeWindowHost(LoginNoticeController controller) : this(controller, new LoginNoticeWindow(new LoginNoticeView())) { }
    LoginNoticeWindowHost(LoginNoticeController controller, LoginNoticeWindow window) : base(controller.Movie, window)
    {
        Window = window;
        window.View.CentredSize = (window.Width, window.Height);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.CloseAsked = window.View.Leave;
        controller.Native = window.View;
    }
}

/// <summary>The notice on a phone: the picture as large as the screen lets it be, with its button and the way out at finger size.</summary>
public sealed class PhoneLoginNoticeWindow : PhoneWindow
{
    public const int LayoutWidth = 2200;
    const string Picture = "uiloginnotice#UILoginNotice", CloseIcon = "close";
    public static readonly string[] Pictures = [Picture, CloseIcon];

    /// <summary>The page and its host, joined to the notice's controller.</summary>
    public static (PhoneWindowHost Host, PhoneWindow Page) For(LoginNoticeController controller, PhoneKit kit)
    {
        var page = new PhoneLoginNoticeWindow(kit, new LoginNoticeView());
        return (new PhoneLoginNoticeHost(controller, page), page);
    }

    public readonly LoginNoticeView View;
    public Func<string, string> Translate = static k => k;
    readonly PhoneArea card;

    public PhoneLoginNoticeWindow(PhoneKit kit, LoginNoticeView view) : base(kit)
    {
        View = view;
        double by = Math.Min((M.SafeBottom - M.SafeTop) / LoginNoticeWindow.PictureHeight, (M.SafeRight - M.SafeLeft) / LoginNoticeWindow.PictureWidth);
        int wide = (int)(by * LoginNoticeWindow.PictureWidth), high = (int)(by * LoginNoticeWindow.PictureHeight);
        card = AddArea("notice", 0, 0);
        card.Look = PhoneLook.None;
        card.Box = new PhoneRect(M.SafeLeft + (M.SafeRight - M.SafeLeft - wide) / 2, M.SafeTop + (M.SafeBottom - M.SafeTop - high) / 2, wide, high);
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => card.Box;
    protected override void AskClose() => View.Leave();
    public void Closed() => Rest();

    protected override void Build(PhoneArea area)
    {
        if (area != card) return;
        var b = card.Box;
        var picture = new PhonePart { Name = "picture", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = b };
        picture.Icons.Add(new PhoneIcon(Picture, b, PhoneKit.White));
        card.Parts.Add(picture);
        int side = M.Button, wide = M.S(760), high = M.Hit(168);
        card.Parts.Add(Kit.Button("close", new PhoneRect(b.Right - side - M.Gap, b.Y + M.Gap, side, side), null, View.Leave, icon: CloseIcon, iconHeight: M.S(56), row: "head"));
        double foot = (LoginNoticeWindow.CreateY + LoginNoticeWindow.CreateHeight) / LoginNoticeWindow.PictureHeight;
        card.Parts.Add(Kit.Button("create", new PhoneRect(b.X + (b.W - wide) / 2, b.Y + (int)(foot * b.H) - high, wide, high), Translate(LoginNoticeWindow.CreateWord), View.Create, PhoneLook.Yellow, size: M.S(56), row: "foot"));
    }
}

sealed class PhoneLoginNoticeHost : PhoneWindowHost
{
    readonly LoginNoticeController controller;
    readonly PhoneLoginNoticeWindow page;
    public PhoneLoginNoticeHost(LoginNoticeController controller, PhoneLoginNoticeWindow page) : base(controller.Movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.controller, this.page) = (controller, page);
        page.View.Opening = Build;
        page.View.Report = (name, args) => Send(name, args);
        page.Translate = Localize;
        controller.Native = page.View;
    }
    protected override void Built(Ms2.Avm2.Flash.AsMovieClip e) => page.MarkAll();
    public override void Release()
    {
        if (controller.Native == page.View) controller.Native = null;
        page.Closed();
    }
}

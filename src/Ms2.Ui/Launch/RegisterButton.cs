using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Launch;

/// <summary>The login screen's button that opens the window for a new account, on a PC: in the free lower right corner, as far from the
/// edges as the buttons at the left are, on their lower line, and smaller than the Login button. In pixels of the screen.</summary>
public sealed class RegisterButton(Action press) : IDrawn
{
    public const double Wide = 186, High = 42;
    const double Edge = 18, Under = 12;

    public ServerBox Box { get; private set; }
    /// <summary>The pixels of a unit of its picture.</summary>
    public double Scale { get; private set; } = 1;

    /// <param name="movies">How many pixels a unit of the login screen's movies has: the form and the other buttons are drawn at that size.</param>
    public void Fit(double width, double height, double movies)
    {
        // the edges of the buttons at the left (SceneTitleWindow)
        double shrunk = Math.Min(1, height / movies / 1080);
        Scale = Math.Min(Math.Max(1, 1.25 * movies), LoginWindow.LoginWide * movies / Wide);
        Box = new ServerBox(width - Math.Round(Edge * shrunk) * movies - Wide * Scale, height - Math.Round(Under * shrunk) * movies - High * Scale, Wide * Scale, High * Scale);
        MarkAll();
    }

    public Action Changed { get; set; }
    public bool Dirty { get; private set; }
    public void MarkAll() { if (Dirty) return; Dirty = true; Changed?.Invoke(); }
    public void Drawn() => Dirty = false;

    public Action<string> Sound = UiSound.PlayName;
    bool over, down;
    public string State => !over ? "up" : down ? "down" : "over";

    void Now(bool isOver, bool isDown)
    {
        if ((over, down) == (isOver, isDown)) return;
        (over, down) = (isOver, isDown);
        MarkAll();
    }
    public void MouseMove(double x, double y) => Now(Box.Has(x, y), down);
    public void MouseGone() => Now(false, down);
    public void MouseDown(double x, double y) { Now(Box.Has(x, y), Box.Has(x, y)); if (down) Sound(UiSound.ButtonClick); }
    public void MouseUp(double x, double y)
    {
        bool pressed = down && Box.Has(x, y);
        Now(Box.Has(x, y), false);
        if (pressed) press();
    }
}

/// <summary>The same button on a phone: beside the login form, as high as its rows and on the lower line of the buttons at the left, its words in two lines where
/// there is little room.</summary>
public sealed class RegisterPhoneButton : PhoneWindow
{
    readonly PhoneArea area;
    readonly string text;
    readonly Action press;

    public RegisterPhoneButton(PhoneKit kit, string text, Action press) : base(kit, dims: false)
    {
        (this.text, this.press) = (text, press);
        area = AddArea("button", 0, 0);
        area.Look = PhoneLook.None;
        area.Box = BoxFor(M);
    }

    /// <summary>Between the form and the screen's safe edge; not wider than the form's own button.</summary>
    public static PhoneRect BoxFor(PhoneMetrics m)
    {
        double scale = Math.Max(1, m.Foot / SceneTitleWindow.ButtonHigh);
        int edge = (int)Math.Round(18 * scale), under = (int)Math.Round(12 * scale), from = m.Screen.Width - PhoneLoginWindow.FormLeft(m) + 2 * m.Gap, to = m.SafeRight - edge;
        int wide = Math.Min(to - from, m.S(460));
        return new PhoneRect(to - wide, m.SafeBottom - under - m.Foot, wide, m.Foot);
    }

    public PhoneRect Box => area.Box;
    protected override bool Framed => false;
    protected override PhoneRect Covers => area.Box;
    protected override void AskClose() { }
    protected override void Build(PhoneArea a) => a.Parts.Add(Kit.Button("create account", a.Box, text, press, size: M.Big));
}

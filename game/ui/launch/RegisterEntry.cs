using Godot;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui.Launch;

/// <summary>The picture of <see cref="RegisterButton"/>.</summary>
sealed partial class RegisterButtonCanvas : NativeWindowCanvas
{
    public const string Movie = LoginCanvas.Movie;
    const string Symbol = "export_btn_type_a_186";
    static readonly StringName NodeName = "RegisterButtonCanvas";
    readonly RegisterButton button;
    readonly string text;
    Part face;

    public RegisterButtonCanvas(RegisterButton button, string text, UiAssets assets, NativeWindowArt art, Action<string> missing) : base(Movie, null, button, assets, art, null, missing)
    {
        (this.button, this.text) = (button, text);
        Name = NodeName;
    }

    public static void Ask(NativePictures p) => Rests(p, Symbol);

    protected override void Make() => face = NewPart(Symbol, 0, Draw);

    void Draw(Part p)
    {
        DrawPicture(p.Layer, pics.Part(Symbol, "face", static (n, _) => n == null, p.Frame, Transform2D.Identity), Vector2.Zero);
        if (pics.Get(Symbol, p.Frame).Texts is not [var t, ..]) return;
        t = t with { Rect = new Rect2(6, p.State == "down" ? 1 : 0, (float)RegisterButton.Wide - 12, (float)RegisterButton.High), Start = Vector2.Zero };
        DrawTextWithin(p.Layer, t, text, Vector2.Zero, t.Rect.Size.X - 4, null, true);
    }

    protected override void Fill()
    {
        button.Drawn();
        Show(face, button.State);
    }
}

/// <summary>The button on the login screen that opens the window for a new account, over the form's own movie or drawing. It lies over the
/// whole screen, and takes the mouse and fingers only where the button is.</summary>
sealed partial class RegisterEntry : Control
{
    sealed class Host(RegisterPhoneButton button) : PhoneWindowHost(LoginCanvas.Movie, button, 1, 1)
    {
        public override void Release() { }
    }

    sealed partial class Drawing(Host host, UiAssets assets, PhoneSet set, Action<string> missing) : PhoneCanvas(LoginCanvas.Movie, host, assets, set.Art, set.Ink, _ => null, missing);

    internal RegisterButton Button { get; }
    internal RegisterPhoneButton Phone { get; }
    readonly NativeWindowCanvas canvas;
    readonly Func<bool> free;

    /// <param name="free">Nothing else is over the login screen: the options are a movie, which gets only what no Control took.</param>
    public RegisterEntry(string text, UiAssets assets, NativeWindowArt art, PhoneSet phone, Action press, Func<bool> free, Action<string> missing)
    {
        this.free = free;
        Name = "RegisterEntry";
        SetAnchorsPreset(LayoutPreset.FullRect);
        if (phone != null) canvas = new Drawing(new Host(Phone = new RegisterPhoneButton(phone.Kit(), text, press)), assets, phone, missing);
        else canvas = new RegisterButtonCanvas(Button = new RegisterButton(press), text, assets, art, missing);
    }

    public override void _Ready()
    {
        AddChild(canvas);
        MouseExited += () => Button?.MouseGone();
        Fit();
    }

    public override void _ExitTree() => StreamerModeBadge.StandOn(this, 0);

    /// <summary>Where the button is on the screen.</summary>
    internal Rect2 Box => Phone != null ? PhonePainter.R(Phone.Box) : new Rect2((float)Button.Box.X, (float)Button.Box.Y, (float)Button.Box.W, (float)Button.Box.H);

    public void Fit()
    {
        var screen = ScreenMode.PixelSize(GetWindow());
        Button?.Fit(screen.X, screen.Y, UiScale.For(screen));
        StreamerModeBadge.StandOn(this, screen.Y - Box.Position.Y);
        if (Button == null) return;
        (canvas.Position, canvas.Scale) = (new Vector2((float)Button.Box.X, (float)Button.Box.Y), new Vector2((float)Button.Scale, (float)Button.Scale));
        canvas.TextChanged();
    }

    public override bool _HasPoint(Vector2 point) => free() && Box.HasPoint(point);

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        var at = mouse.Position;
        if (e is InputEventMouseMotion) { Button?.MouseMove(at.X, at.Y); Phone?.MouseMove(at.X, at.Y); }
        else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (b.Pressed) { Button?.MouseDown(at.X, at.Y); Phone?.MouseDown(at.X, at.Y); }
            else { Button?.MouseUp(at.X, at.Y); Phone?.MouseUp(at.X, at.Y, false); }
        }
        else return;
        if (Phone is { Counting: true }) Phone.Wake();
        if (IsInsideTree()) AcceptEvent();
    }
}

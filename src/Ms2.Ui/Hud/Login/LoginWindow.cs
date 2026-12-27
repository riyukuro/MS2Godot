namespace Ms2.Ui.Hud;

public enum LoginSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Id, Password, Login, Lock, Help, LocaleName }

/// <summary>
/// The login form with a mouse: where its parts stand (login_popup_2 of uilogindialog.gfx, whose left upper corner is the window's) and
/// what they do. The rules are <see cref="LoginView"/>'s.
/// </summary>
public sealed class LoginWindow : PlacedWindow
{
    public const double W = 426, H = 220;
    /// <summary>The ground a line is written on, and the line itself in it (m_inputID, m_inputPW).</summary>
    public const double LineX = 141, IdY = 22, PasswordY = 62, IdWide = 230, PasswordWide = 261.95, LineHigh = 24.1;
    public const double LoginX = 79, LoginY = 134, LoginWide = 268, LoginHigh = 70;
    public const double BoxX = 58, BoxY = 107, BoxWide = 300, BoxHigh = 26;

    static readonly PressSounds sounds = PressSounds.Of(
        (LoginSpot.None, "nothing"), (LoginSpot.Body, "the panel"), (LoginSpot.Bar, "the form has no bar"),
        (LoginSpot.Id, "a line to write in"), (LoginSpot.Password, "a line to write in"), (LoginSpot.Help, "it does nothing in the client"));

    public readonly LoginView View;
    NativeTextField id, password;

    public LoginWindow(LoginView view)
    {
        View = view;
        view.Changed = what =>
        {
            if ((what & LoginMarks.Boxes) != 0) Relay(PlacedMarks.States | PlacedMarks.Content);
            if ((what & LoginMarks.Lines) != 0) Mark(PlacedMarks.Own);
            if ((what & LoginMarks.Pose) != 0) Posed();
        };
    }

    /// <summary>The host puts the window where <see cref="LoginView.Scale"/> and <see cref="LoginView.Alpha"/> have it.</summary>
    public Action Posed = static () => { };

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    // ---- the two lines

    public NativeTextField Id => id;
    public NativeTextField Password => password;

    /// <summary>The host made the lines.</summary>
    public void Take(NativeTextField name, NativeTextField secret)
    {
        (id, password) = (name, secret);
        View.Take(name, secret);
        Follow(name);
        Follow(secret);
    }

    protected override NativeTextField FieldOf(int part) => (LoginSpot)part switch { LoginSpot.Id => id, LoginSpot.Password => password, _ => null };
    protected override double FieldStart(int part) => LineX;
    protected override NativeTextField Typing => id is { Focused: true } ? id : password is { Focused: true } ? password : null;
    /// <summary>The line the caret blinks in.</summary>
    public NativeTextField Written => Typing;

    // ---- the places

    protected override void Lay(PlaceList into)
    {
        Add(LoginSpot.Id, 131, 9, 240, 45);
        Add(LoginSpot.Password, 131, 54, 285, 45);
        Add(LoginSpot.LocaleName, BoxX, BoxY, BoxWide, BoxHigh);
        Add(LoginSpot.Login, LoginX, LoginY, LoginWide, LoginHigh);
        Add(LoginSpot.Lock, 375, 16, 34, 34);
        Add(LoginSpot.Help, 355, 136, 44, 48, false);
        void Add(LoginSpot part, double x, double y, double w, double h, bool pad = true) => into.Add((int)part, 0, x, y, w, h, pad: pad);
    }

    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to) => PlacedMarks.States;

    protected override void Click(PlaceHit hit, bool shift)
    {
        if (!View.Usable) return;
        switch ((LoginSpot)hit.Part)
        {
            case LoginSpot.Id: Write(id); break;
            case LoginSpot.Password: Write(password); break;
            case LoginSpot.Login: View.Connect(); break;
            case LoginSpot.Lock: View.ToggleSaveId(); break;
            case LoginSpot.LocaleName: View.ToggleLocaleName(); break;
        }
    }

    // the pad and a finger press a line without the mouse having been down in it
    static void Write(NativeTextField line)
    {
        line.Focus(true);
        line.AskKeyboard();
    }

    public override (int Part, int Index) PadFirst => ((int)LoginSpot.Id, 0);
    public override string PadWord(PlaceHit hit) => (LoginSpot)hit.Part is LoginSpot.Id or LoginSpot.Password ? "type" : base.PadWord(hit);

    protected override bool Runs => View.Moves;
    protected override void Run(double dt) => View.Advance(dt);
}

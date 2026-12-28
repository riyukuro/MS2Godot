using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The login form for a finger, in place of uilogindialog: a card at the lower edge with the two lines, the box that keeps the name and
/// the button. The keyboard comes up only for a line that was tapped, and the card then stands above it. The rules are
/// <see cref="LoginView"/>'s, as with a mouse. The help button does nothing in the client and has no place here.
/// </summary>
public sealed class PhoneLoginWindow : PhoneWindow
{
    public const int LayoutWidth = PhonePartySearchWindow.LayoutWidth;
    const string BoxOff = "uimaillistdialog#export_checkbox@up:all", BoxOn = "uimaillistdialog#export_checkbox@selected_up:all";
    /// <summary>The pictures it needs.</summary>
    public static readonly string[] Pictures = [BoxOff, BoxOn];

    public readonly LoginView View = new() { FocusOnShow = false };
    readonly PhoneArea card;
    public PhoneArea Card => card;
    public Func<string, string> Translate = static k => k;
    /// <summary>The lines are elsewhere.</summary>
    public Action Moved = static () => { };
    /// <summary>The host shows the form as faint as <see cref="LoginView.Alpha"/> says.</summary>
    public Action Posed = static () => { };

    public PhoneLoginWindow(PhoneKit kit) : base(kit, dims: false)
    {
        card = AddArea("card", 0, 0);
        card.Hidden = true;
        View.Changed = what =>
        {
            if ((what & LoginMarks.Pose) != 0) { if (card.Hidden != View.Gone) Place(); Posed(); }
            if ((what & (LoginMarks.Boxes | LoginMarks.Lines)) != 0) Mark(card);
        };
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => card.Hidden ? default : card.Box;
    /// <summary>The login screen has no window behind this one.</summary>
    protected override void AskClose() { }

    /// <summary>The words that wait for the translator.</summary>
    public void Start() => Place();
    public void Closed() => Rest();

    protected override bool LeaveSearch()
    {
        var line = View.Id is { Focused: true } ? View.Id : View.Password is { Focused: true } ? View.Password : null;
        line?.Focus(false);
        return line != null;
    }

    public override void Advance(double dt)
    {
        View.Advance(dt);
        base.Advance(dt);
    }
    public override bool Counting => View.Moves || base.Counting;

    // ---- where it stands

    int keyboard;
    /// <summary>The pixels at the screen's bottom that the phone's keyboard covers.</summary>
    public int Keyboard
    {
        get => keyboard;
        set
        {
            if (keyboard == value) return;
            keyboard = value;
            Place();
        }
    }

    int Edge => 2 * M.Gap;
    static int HighOf(PhoneMetrics m) => 3 * m.Foot + 6 * m.Gap;
    static int WideOf(PhoneMetrics m) => Math.Min(m.S(1500), m.SafeRight - m.SafeLeft);
    static int BottomOf(PhoneMetrics m) => Math.Min(m.SafeBottom, m.Screen.Height - m.Gap);
    /// <summary>Where the card begins while no keyboard is up.</summary>
    public static int FormTop(PhoneMetrics m) => Math.Max(m.SafeTop, BottomOf(m) - HighOf(m));

    /// <summary>The card's left edge.</summary>
    public static int FormLeft(PhoneMetrics m) => (m.Screen.Width - WideOf(m)) / 2;

    void Place()
    {
        var before = Touched;
        int wide = WideOf(M), high = HighOf(M);
        int bottom = Math.Min(BottomOf(M), keyboard > 0 ? M.Screen.Height - keyboard - M.Gap : int.MaxValue);
        card.Box = new PhoneRect(FormLeft(M), Math.Max(M.SafeTop, bottom - high), wide, high);
        card.Hidden = View.Gone;
        MarkAll();
        if (Touched != before) TouchedChanged?.Invoke();
        Moved();
    }

    public int LineSize => M.S(46);
    string T(string key) => PhoneMarkup.Text(Translate(key));
    const string IdKey = "$s_login_msg_id", PasswordKey = "$s_login_msg_pwd";

    int Names => Math.Min(card.Box.W / 3, (int)Math.Ceiling(Math.Max(Kit.Width(T(IdKey), M.S(42)), Kit.Width(T(PasswordKey), M.S(42))))) + 2 * M.Gap;
    PhoneRect Row(int i) => new(card.Box.X + Edge, card.Box.Y + Edge + i * (M.Foot + M.Gap), card.Box.W - 2 * Edge, M.Foot);
    PhoneRect Line(int i) => Row(i) is var r ? new PhoneRect(r.X + Names, r.Y, r.W - Names, r.H) : default;
    static PhoneRect Inner(PhoneRect b, int side) => new(b.X + side, b.Y, b.W - 2 * side, b.H);
    /// <summary>Where the name and the password are written.</summary>
    public PhoneRect IdBox => Inner(Line(0), 2 * M.Gap);
    public PhoneRect PasswordBox => Inner(Line(1), 2 * M.Gap);

    protected override void Build(PhoneArea a)
    {
        if (a != card) return;
        a.Parts.Clear();
        if (a.Hidden) return;
        // the words stand on it, not on the picture behind
        a.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = card.Box });
        Field("id", IdKey, 0, View.Id, IdBox, View.NameHidden);
        Field("password", PasswordKey, 1, View.Password, PasswordBox, true);
        var row = Row(2);
        int half = (row.W - M.Gap) / 2;
        a.Parts.Add(Kit.Button("save name", row with { W = half }, T("$s_ms2godot_login_save_name"), View.ToggleSaveId, PhoneLook.Cell, size: M.Big, icon: View.SaveId ? BoxOn : BoxOff, iconHeight: M.S(56)));
        a.Parts.Add(Kit.Button("log in", row with { X = row.Right - half, W = half }, T("$s_login_msg_login"), View.Connect, PhoneLook.Yellow, size: M.Big));

        void Field(string name, string key, int i, ITextLine line, PhoneRect t, bool secret)
        {
            var row = Row(i);
            a.Parts.Add(Kit.Text(name + " label", T(key), M.S(42), PhoneKit.Gold, row.X + M.Gap, row.Y + row.H / 2, width: Names - 2 * M.Gap));
            bool writes = line is { Focused: true };
            var field = new PhonePart { Name = name, Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = Line(i), Chosen = writes, Press = () => { if (View.Usable) line?.Focus(true); } };
            // a text being written is drawn by its field; of a password, or a name that is hidden, there are only its stars here too
            if (!writes && line?.Text is { Length: > 0 } text)
            {
                field.Label = Kit.Cut(secret ? new string('*', text.Length) : text, LineSize, t.W);
                field.LabelSize = LineSize;
                field.Texts.Add(new PhoneText(field.Label, LineSize, PhoneKit.White, t.X + Kit.Written(field.Label, LineSize) - Kit.Written("H", LineSize), t.Y + t.H / 2));
            }
            a.Parts.Add(field);
        }
    }
}

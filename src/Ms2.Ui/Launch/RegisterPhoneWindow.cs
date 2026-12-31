using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Launch;

/// <summary>
/// The window that makes an account (<see cref="RegisterForm"/>) as a page for fingers: one column of the three fields with their rules, the
/// note, and one button over the page's whole width at its end. While the phone's keyboard is up the page has no title and ends above the
/// keyboard, and its fields move so that the one being written stays in sight with its rule.
/// </summary>
public sealed class RegisterPhoneWindow : PhoneWindow
{
    public const int LayoutWidth = PhoneLoginWindow.LayoutWidth;
    /// <summary>The smallest height of what is tapped here, in the phone's own units of 1/160 inch.</summary>
    const double LeastHigh = 48;
    /// <summary>The names of the fields' parts, in the order of <see cref="RegisterField"/>.</summary>
    static readonly string[] Names = { "id", "password", "again" };

    public readonly RegisterForm Form;
    readonly RegisterFocus focus = new();
    readonly PhoneArea page;
    public PhoneArea Page => page;

    /// <summary>The fields stand elsewhere, or can be written in or not.</summary>
    public Action FieldsChanged;
    /// <summary>The keys go into a field (0 to 2), whose text is chosen with true; -1: into none.</summary>
    public Action<int, bool> FieldWanted;

    public RegisterPhoneWindow(RegisterForm form, PhoneKit kit) : base(kit)
    {
        Form = form;
        page = AddArea("page", Inside.X, Inside.W, list: true);
        TitleBack = AskClose;
        SetTitle(form.Text(RegisterText.Title), "back");
        form.Changed = Followed;
    }

    void Followed()
    {
        if (focus.After(Form) is { } to)
        {
            bool choose = focus.TakeChoice();
            Go(to == AccountSpot.Cancel && Form.Done ? AccountSpot.Send : to, choose);
        }
        Mark(page);
        FieldsChanged?.Invoke();
    }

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
            page.Box = keyboard > 0 ? new PhoneRect(Inside.X, M.SafeTop, Inside.W, Math.Max(1, M.Screen.Height - keyboard - M.SafeTop)) : new PhoneRect(Inside.X, Inside.Y, Inside.W, Inside.H);
            MarkAll();
            Settle();
            FieldsChanged?.Invoke();
        }
    }

    protected override bool Framed => keyboard <= 0;

    int written = -1;
    /// <summary>The field being written, -1 for none.</summary>
    public int Written
    {
        get => written;
        set
        {
            if (written == value) return;
            written = value;
            if (value >= 0) Focus = AccountSpot.Id + value;
            Mark(page);
        }
    }

    bool shows;
    /// <summary>Both passwords can be read.</summary>
    public bool Shows => shows;

    bool streaming;
    /// <summary>Streamer mode: nothing can be read, so there is no eye.</summary>
    public bool Streaming
    {
        get => streaming;
        set
        {
            if (streaming == value) return;
            streaming = value;
            shows = false;
            Mark(page);
            FieldsChanged?.Invoke();
        }
    }

    /// <summary>The app goes behind another one, whose list of apps has its picture.</summary>
    public void HidePasswords() { if (shows) ToggleShown(); }

    public int High => Math.Max(M.Foot, (int)Math.Ceiling(LeastHigh * M.Screen.Dpi / 160));
    public int LineSize => M.Text(46);
    public PhoneRect View => page.List.View;

    readonly PhoneRect[] fields = new PhoneRect[3];
    /// <summary>Where the text of a field is written, from the corner of <see cref="View"/>.</summary>
    public PhoneRect TextOf(int field) => fields[field] is var b ? new PhoneRect(b.X, b.Y - page.List.Scroll.Offset, b.W, b.H) : default;

    protected override void Rolled(PhoneArea area) => FieldsChanged?.Invoke();

    string T(string key) => Form.Text(key);

    protected override void Build(PhoneArea a)
    {
        int g = M.Gap, high = High, wide = Math.Min(M.S(1700), a.Box.W - 4 * g), left = a.Box.X + (a.Box.W - wide) / 2;
        var list = a.List;
        list.Clear();
        // over the picture of the login screen the words get a ground of their own
        if (!Framed) a.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(0, 0, M.Screen.Width, a.Box.Bottom) });

        // from the page's end up: the button, the note, and what is left is the fields'
        var foot = new PhoneRect(left, a.Box.Bottom - (Framed ? 2 : 1) * g - high, wide, high);
        int labels = Math.Min(wide * 3 / 8, (int)Math.Ceiling(Math.Max(Kit.Width(T(RegisterText.Again), M.Text(42)), Kit.Width(T(RegisterText.Password), M.Text(42))))) + 2 * g;
        int mark = M.S(64), fieldLeft = labels, fieldWide = wide - labels - mark - g, small = M.Text(34), step = PhoneKit.LinePitch(small), top = a.Box.Y + (Framed ? g : M.Rim);
        var rules = new[] { RuleLines(Form.IdRule, RegisterField.Id), RuleLines(Form.PasswordRule, RegisterField.Password), new List<PhoneRun[]>() };
        List<PhoneRun[]> RuleLines(string s, RegisterField f) => Kit.Wrap(new[] { new PhoneRun(s, Form.TooLong(f) ? PhoneKit.Bad : PhoneKit.Quiet) }, small, fieldWide + mark);
        int most = 0;
        foreach (var r in rules) most = Math.Max(most, r.Count);
        int said = M.Text(40), pitch = PhoneKit.LinePitch(said), least = high + g + most * step;
        // two lines are kept for the note, so nothing moves when one comes; beside a keyboard on a small screen what the field leaves
        int noteHigh = Math.Clamp(foot.Y - 2 * g - top - least, PhoneKit.LinePitch(M.Least), 2 * pitch);
        var note = new PhoneRect(left, foot.Y - g - noteHigh, wide, noteHigh);
        if (Form.Note.Length > 0) Say(note, said);
        a.Parts.Add(Kit.Button("send", foot, T(Form.Done ? LaunchText.Ok : RegisterText.Send), Form.Done ? AskClose : Submit, PhoneLook.Yellow, Form.Done || Form.Ready ? null : Form.Busy ? "" : Lacks(), M.S(56)));
        a.Parts[^1].Chosen = Focus == AccountSpot.Send && KeysUsed;

        int y = 0;
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            var box = new PhoneRect(fieldLeft, y, fieldWide, high);
            list.Parts.Add(Kit.Text(Names[i] + " label", T(i == 0 ? RegisterText.Id : i == 1 ? RegisterText.Password : RegisterText.Again), M.Text(42), PhoneKit.OnCell, 0, y + high / 2, width: labels - 2 * g));
            bool open = !Form.Busy && !Form.Done;
            list.Parts.Add(new PhonePart { Name = Names[i], Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = box, Chosen = written == i, Press = open ? () => FieldWanted?.Invoke(n, false) : null });
            int eye = i == 1 && !Form.Done && !streaming ? high : 0;
            if (eye > 0)
            {
                var show = Kit.Button("show", new PhoneRect(box.Right - eye, y, eye, high), null, ToggleShown, shows ? PhoneLook.CellOn : PhoneLook.None, icon: "eye", iconHeight: M.S(48));
                if (!shows) show.Icons[0] = show.Icons[0] with { Color = PhoneKit.InField };       // on the field's own dark ground
                list.Parts.Add(show);
            }
            fields[i] = new PhoneRect(box.X + 2 * M.TextMargin, y, box.W - 4 * M.TextMargin - eye, high);
            if (Form.Marked(RegisterField.Id + i))
            {
                int s = M.S(52);
                var tick = new PhonePart { Name = Names[i] + " good", Kind = PhoneKind.Picture, Box = new PhoneRect(box.Right + g + (mark - s) / 2, y + (high - s) / 2, s, s) };
                tick.Icons.Add(new PhoneIcon(Tick, tick.Box));
                list.Parts.Add(tick);
            }
            y += high;
            if (rules[i].Count > 0) y += g;      // the frame of a chosen field takes half of it
            for (int l = 0; l < rules[i].Count; l++, y += step) list.Parts.Add(Kit.Line(Names[i] + " rule " + l, rules[i][l], small, box.X, y, step));
            blocks[i] = (box.Y, y);
            if (i < 2) y += g + M.Rim;
        }
        var view = new PhoneRect(left, top, wide + g, note.Y - g - top);
        // what fits stands in the middle of its room
        if (y < view.H) view = new PhoneRect(view.X, view.Y + (view.H - y) / 2, view.W, y);
        list.Rim = M.Rim;
        (list.View, list.Content, list.Row) = (view, y, 0);
        list.Sized();
        if (written >= 0) Keep(written);

        void Say(PhoneRect room, int size)
        {
            uint color = Form.Busy ? PhoneKit.White : Form.Done ? PhoneKit.Good : PhoneKit.Bad;
            List<PhoneRun[]> lines;
            for (; ; size--)
            {
                lines = Kit.Wrap(new[] { new PhoneRun(Form.Note, color) }, size, room.W);
                if (lines.Count * PhoneKit.LinePitch(size) <= room.H || size <= M.Least) break;
            }
            int p = PhoneKit.LinePitch(size), at = room.Y + Math.Max(0, room.H - lines.Count * p) / 2;
            for (int i = 0; i < lines.Count && (i + 1) * p <= Math.Max(p, room.H); i++)
                a.Parts.Add(Kit.Text("note " + i, string.Concat(lines[i].Select(static r => r.Text)), size, color, room.X + room.W / 2, at + i * p + p / 2, PhoneAlign.Middle));
        }
    }

    /// <summary>The client's own tick, the picture of a chosen box without the box.</summary>
    public const string Tick = "component_v1#export_check";
    public static readonly string[] Pictures = [Tick];

    readonly (int Top, int Bottom)[] blocks = new (int, int)[3];
    /// <summary>The field with its rule is in sight.</summary>
    void Keep(int field)
    {
        var (from, to) = blocks[field];
        int view = page.List.View.H, at = page.List.Scroll.Offset;
        if (to > at + view) at = to - view;
        if (from < at) at = from;
        page.List.Scroll.Jump(at);
    }

    /// <summary>What a tap on the button says while something is missing.</summary>
    string Lacks() => !Form.Good(RegisterField.Id) ? T(RegisterText.Id) + ": " + Form.IdRule : !Form.Good(RegisterField.Password) ? T(RegisterText.Password) + ": " + Form.PasswordRule : T(RegisterText.NotTheSame);

    void ToggleShown()
    {
        shows = !shows;
        Mark(page);
        FieldsChanged?.Invoke();
    }

    void Submit() { focus.Sent(); Form.Submit(); }

    // ---- the keys and the pad

    public AccountSpot Focus { get; private set; } = AccountSpot.None;
    public bool KeysUsed { get; private set; }

    void Go(AccountSpot to, bool choose = false)
    {
        Focus = to;
        Mark(page);
        FieldWanted?.Invoke(RegisterWindow.IsField(to) ? to - AccountSpot.Id : -1, choose);
    }

    /// <summary>From field to field and to the button, round again.</summary>
    public void Step(int by)
    {
        KeysUsed = true;
        const int n = 4;
        int at = Focus is AccountSpot.None or AccountSpot.Cancel ? by > 0 ? -1 : 0 : Focus - AccountSpot.Id;
        for (int i = 1; i <= n; i++)
        {
            var to = AccountSpot.Id + ((at + by * i) % n + n) % n;
            if (to == AccountSpot.Send && Form.Done || RegisterFocus.Enabled(Form, to)) { Go(to); return; }
        }
    }

    /// <summary>Enter, and the keyboard's own: from field to field, and the last one sends.</summary>
    public void Enter()
    {
        if (Focus is AccountSpot.Id or AccountSpot.Password) { Go(Focus + 1); return; }
        if (!Form.Done && (Focus is not (AccountSpot.Again or AccountSpot.Send) || Form.Busy)) return;
        Click?.Invoke();
        if (Form.Done) AskClose(); else Submit();
    }
}

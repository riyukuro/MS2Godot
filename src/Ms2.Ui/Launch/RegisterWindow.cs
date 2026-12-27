using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

/// <summary>A part of the window that makes an account. The three fields come first, in the order of <see cref="RegisterField"/>.</summary>
public enum AccountSpot { None, Id, Password, Again, Send, Cancel }

/// <summary>
/// The desktop's window that makes an account (<see cref="RegisterForm"/>), over the login window: where its parts stand, in the units of
/// the client's movies, and what the mouse, the keys and the pad do to them. The game draws it and lays the text fields over it.
/// </summary>
public sealed class RegisterWindow : IDrawn
{
    public const double Width = 560, Side = 22, TitleY = 10, TitleHeight = 34, FieldX = 172, MarkSize = 22, MarkGap = 8, FieldWidth = Width - Side - MarkSize - MarkGap - FieldX,
        FieldHeight = 30, RuleGap = 3, RuleHeight = 18, FirstY = 56, ButtonWidth = 106, ButtonHeight = 42, ButtonGap = 8;
    const double Step = FieldHeight + RuleGap + RuleHeight + 9;
    /// <summary>Two lines of a note are kept free, so nothing moves when one comes.</summary>
    public const double NoteY = FirstY + 2 * Step + FieldHeight + 10, NoteHeight = 46, ButtonY = NoteY + NoteHeight + 8, Height = ButtonY + ButtonHeight + 16;

    public readonly RegisterForm Form;
    readonly RegisterFocus focus = new();

    /// <summary>The login window is to come back: the player is done or gave up.</summary>
    public Action CloseAsked;
    /// <inheritdoc cref="RegisterFocus.TakeChoice"/>
    public bool TakeChoice() => focus.TakeChoice();
    /// <summary>The text fields take the keys, lose them, or can be written in or not.</summary>
    public Action FieldsChanged;

    public RegisterWindow(RegisterForm form)
    {
        Form = form;
        form.Changed = Followed;
        Focus = form.Done || form.Busy ? AccountSpot.Cancel : AccountSpot.Id;
    }

    // ---- what is drawn again

    public Action Changed { get; set; }
    public bool Dirty { get; private set; }
    public void MarkAll() => Mark();
    void Mark()
    {
        if (Dirty) return;
        Dirty = true;
        Changed?.Invoke();
    }
    public void Drawn() => Dirty = false;

    void Followed()
    {
        if (focus.After(Form) is { } to)
        {
            Focus = to;
            FieldsChanged?.Invoke();
        }
        Mark();
    }

    // ---- the places

    /// <summary>The buttons that show: with the account made there is only the one that closes the window.</summary>
    public ServerBox BoxOf(AccountSpot part)
    {
        double left = (Width - (Form.Done ? ButtonWidth : 2 * ButtonWidth + ButtonGap)) / 2;
        return part switch
        {
            AccountSpot.Id or AccountSpot.Password or AccountSpot.Again => new(FieldX, FirstY + (part - AccountSpot.Id) * Step, FieldWidth, FieldHeight),
            AccountSpot.Send when !Form.Done => new(left, ButtonY, ButtonWidth, ButtonHeight),
            AccountSpot.Cancel => new(Form.Done ? left : left + ButtonWidth + ButtonGap, ButtonY, ButtonWidth, ButtonHeight),
            _ => default,
        };
    }

    public bool Enabled(AccountSpot part) => RegisterFocus.Enabled(Form, part);

    static readonly AccountSpot[] Order = { AccountSpot.Id, AccountSpot.Password, AccountSpot.Again, AccountSpot.Send, AccountSpot.Cancel };

    public AccountSpot At(double x, double y)
    {
        foreach (var p in Order) if (BoxOf(p).Has(x, y)) return Enabled(p) ? p : AccountSpot.None;
        return AccountSpot.None;
    }

    // ---- the mouse

    public AccountSpot Hover { get; private set; }
    public AccountSpot Pressed { get; private set; }
    public Action<string> Sound = UiSound.PlayName;

    public void MouseMove(double x, double y)
    {
        var now = At(x, y);
        if (now == Hover) return;
        Hover = now;
        Mark();
    }

    public void MouseGone() { if (Hover == default) return; Hover = default; Mark(); }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        Pressed = Hover;
        KeysUsed = false;
        Mark();
        if (IsField(Pressed)) { Go(Pressed); FieldsChanged?.Invoke(); }
        else if (Pressed != AccountSpot.None) Sound(UiSound.ButtonClick);
    }

    public void MouseUp(double x, double y)
    {
        var was = Pressed;
        Pressed = default;
        MouseMove(x, y);
        Mark();
        if (was == AccountSpot.None || IsField(was) || At(x, y) != was) return;
        Go(was);
        Do(was);
    }

    // ---- the keys and the pad

    public static bool IsField(AccountSpot part) => part is AccountSpot.Id or AccountSpot.Password or AccountSpot.Again;

    /// <summary>Where the keys stand; on a button it shows once one of them is used.</summary>
    public AccountSpot Focus { get; private set; }
    public bool KeysUsed { get; private set; }

    void Used() { if (!KeysUsed) { KeysUsed = true; Mark(); } }

    void Go(AccountSpot part)
    {
        if (part == Focus) return;
        Focus = part;
        Mark();
        FieldsChanged?.Invoke();
    }

    /// <summary>A text field took the keys by itself (a press on it).</summary>
    public void Took(AccountSpot field) { if (Focus != field) { Focus = field; Mark(); } }

    /// <summary>To the next part that can be used, round again after the last one.</summary>
    public void Tab(int by)
    {
        Used();
        int at = Array.IndexOf(Order, Focus), n = Order.Length;
        for (int i = 1; i <= n; i++)
            if (Order[((at + by * i) % n + n) % n] is var to && Enabled(to)) { Go(to); return; }
    }

    /// <summary>The fields and the row of buttons stand one over the other; the two buttons side by side.</summary>
    public void Arrow(int dx, int dy)
    {
        Used();
        bool button = !IsField(Focus);
        if (dx != 0)
        {
            var beside = dx < 0 ? AccountSpot.Send : AccountSpot.Cancel;
            if (button && Enabled(beside)) Go(beside);
            return;
        }
        if (dy > 0 && !button) Tab(1);
        else if (dy < 0) { var to = button ? AccountSpot.Again : Focus - 1; if (to != AccountSpot.None && Enabled(to)) Go(to); }
    }

    /// <summary>Enter, a pad's A: from field to field, and the last one sends.</summary>
    public void Enter()
    {
        Used();
        if (Focus is AccountSpot.Id or AccountSpot.Password) { Go(Focus + 1); return; }
        if (!Enabled(Focus)) return;
        Sound(UiSound.ButtonClick);
        Do(Focus == AccountSpot.Again ? AccountSpot.Send : Focus);
    }

    public void Escape() => CloseAsked?.Invoke();

    void Do(AccountSpot part)
    {
        if (part == AccountSpot.Send) { focus.Sent(); Form.Submit(); }
        else if (part == AccountSpot.Cancel) CloseAsked?.Invoke();
    }
}

/// <summary>Where the keys go when what the form says changes, with a mouse and on a phone.</summary>
public sealed class RegisterFocus
{
    RegisterField wrong;
    bool busy, done;

    public static bool Enabled(RegisterForm form, AccountSpot part) => part switch
    {
        AccountSpot.None => false,
        AccountSpot.Cancel => true,
        AccountSpot.Send => form.Ready,
        _ => !form.Busy && !form.Done,
    };

    /// <summary>The next word about a field is a new one, even about the same field.</summary>
    public void Sent() => wrong = RegisterField.None;

    /// <summary>The part the keys go to, null = they stay: the field that is wrong, whose text is then chosen (<see cref="TakeChoice"/>); while
    /// nothing can be written the button that is left; and after an answer about no field the one that sends again.</summary>
    public AccountSpot? After(RegisterForm form)
    {
        var (wasWrong, wasBusy, wasDone) = (wrong, busy, done);
        (wrong, busy, done) = (form.Wrong, form.Busy, form.Done);
        chooses = false;
        if (busy && !wasBusy || done && !wasDone) return AccountSpot.Cancel;
        if (wrong != RegisterField.None && (wrong != wasWrong || wasBusy && !busy)) { chooses = true; return AccountSpot.Id + (wrong - RegisterField.Id); }
        return wasBusy && !busy ? AccountSpot.Send : null;
    }

    bool chooses;
    /// <summary>Told once: what stands in the field the keys went to is chosen, so that the next letters take its place.</summary>
    public bool TakeChoice() { bool was = chooses; chooses = false; return was; }
}

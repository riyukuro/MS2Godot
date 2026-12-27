namespace Ms2.Ui.Hud;

[Flags]
public enum LoginMarks { None = 0, Boxes = 1, Lines = 2, Pose = 4 }

/// <summary>
/// The login form as the client drives it (UILoginDialog, ms2/client/ms2/uilogindialog.cpp), whoever draws it: a name, a password, the
/// lock that keeps the name (OnSaveID), the box of the locale name (OnChkLocaleName) and the button (OnConnect). It holds no copy of the
/// password: that stands in its line only, as it stood in the movie's.
/// </summary>
public sealed class LoginView : WindowView
{
    /// <summary>The longest name and password the movie's fields take.</summary>
    public const int IdLength = 32, PasswordLength = 16;

    public ITextLine Id { get; private set; }
    public ITextLine Password { get; private set; }
    public bool SaveId { get; private set; }
    public bool LocaleName { get; private set; } = true;

    /// <summary>What is to be drawn again.</summary>
    public Action<LoginMarks> Changed = static _ => { };
    /// <summary>The form stands where the player looks for a name first; off on a phone, whose keyboard opens only on a tap.</summary>
    public bool FocusOnShow = true;

    /// <summary>The stage has this size; the host puts the form where it belongs on it.</summary>
    public Action<double, double> Placing = static (_, _) => { };
    /// <summary>A message box stands over the screen: the keys come to the form once it is gone.</summary>
    public Func<bool> BoxUp = static () => !MessageBoxQueue.IsIdle;

    /// <summary>The host made the two lines.</summary>
    public void Take(ITextLine id, ITextLine password)
    {
        (Id, Password) = (id, password);
        foreach (var line in new[] { id, password })
        {
            line.Changed += () => Changed(LoginMarks.Lines);
            line.FocusChanged += on => { if (on) (back, waits) = (line, false); Changed(LoginMarks.Lines); };
        }
    }

    /// <summary>initData (uilogindialog.cpp:263-279): the kept name, the lock closed when there is one, the locale name chosen. The
    /// timeline of the movie opens on its "popup". The kept name is chosen whole, so another one is typed over it;
    /// what was written in this form before (<paramref name="written"/>) is not.</summary>
    public void Fill(string id, string password, bool saveId, bool written = false)
    {
        Id.SetText(id);
        Password.SetText(password);
        (SaveId, LocaleName) = (saveId, true);
        Changed(LoginMarks.Boxes | LoginMarks.Lines);
        Popup(!written);
    }

    /// <summary>The name goes from the screen (streamer mode).</summary>
    public void ForgetName()
    {
        Id.SetText("");
        Changed(LoginMarks.Lines);
    }

    /// <summary>Ours: the name is written in stars, as the password is.</summary>
    public bool NameHidden => Id is { Secret: true };
    public void HideName(bool on)
    {
        if (NameHidden == on) return;
        Id.Secret = on;
        Changed(LoginMarks.Lines);
    }

    // ---- what the player does

    /// <summary>Nothing of the form can be used while it goes or is gone.</summary>
    public bool Usable => motion != Motion.Popdown && !Gone;

    public void ToggleSaveId()
    {
        if (!Usable) return;
        SaveId = !SaveId;
        Changed(LoginMarks.Boxes);
        Tell("OnSaveID", SaveId);
    }

    public void ToggleLocaleName()
    {
        if (!Usable) return;
        LocaleName = !LocaleName;
        Changed(LoginMarks.Boxes);
        Tell("OnChkLocaleName", LocaleName);
    }

    public void SelectLocaleName() { LocaleName = true; Changed(LoginMarks.Boxes); }

    /// <summary>The button: one login a press, whatever is written, as in the client: a game without a server asks for neither name nor
    /// password, and what a server says of an empty one is the server's to say. The controller answers with <see cref="Popdown"/>, and
    /// from then on the form takes no second press until it is shown again.</summary>
    public void Connect() { if (Usable) Tell("OnConnect"); }

    /// <summary>Enter (vfunc_13, uilogindialog.cpp:310-327) is the button once there is a name, and goes to the name until then.</summary>
    public void Enter()
    {
        if (!Usable) return;
        if (Id.Text.Length == 0) Id.Focus(true); else Connect();
    }

    /// <summary>Tab goes from one line to the other.</summary>
    public void Tab()
    {
        if (!Usable) return;
        if (Id.Focused) Password.Focus(true); else Id.Focus(true);
    }

    // ---- coming and going

    // login_dialog's frames 1-8 ("popup") and 10-35 ("popdown") at the movie's 60 fps: the form grows over its size and back about its
    // middle, and goes by fading alone
    static readonly double[] popup = { 0.8, 0.901, 0.979, 1.035, 1.069, 1.08, 1.04, 1 };
    const double Fps = 60, PopdownFrames = 24, LongestStep = 0.05;
    enum Motion { None, Popup, Popdown }
    Motion motion;
    double frame;
    ITextLine back;   // the line that was written last: it has the keys again when the form comes back
    bool waits;       // for the box over the screen to go, then for the keys
    bool chooses;     // the line's whole text with them

    /// <summary>It counts the frames.</summary>
    public bool Moves => motion != Motion.None || waits;
    /// <summary>The popdown ran to its end: the form is not to be seen until the next popup.</summary>
    public bool Gone { get; private set; }
    public double Scale { get; private set; } = 1;
    public double Alpha { get; private set; } = 1;

    /// <summary>ShowConnectFailure's failConnect and popup (uilogindialog.cpp:500-507): the form is back with what was written. Ours: the
    /// line that was written last has the keys again, its text chosen, so that the right password is typed over the wrong one. While the
    /// refusal's box is up no key goes to the form behind it.</summary>
    public void Popup(bool choose = true)
    {
        (motion, frame, Gone) = (Motion.Popup, 0, false);
        (Scale, Alpha) = (popup[0], 1);
        Changed(LoginMarks.Pose);
        if (!FocusOnShow) return;
        (waits, chooses) = (true, choose);
        TakeKeys();
    }

    void TakeKeys()
    {
        if (!waits || BoxUp()) return;
        var line = back ?? Id;
        waits = false;
        line.Focus(true);
        if (chooses) line.SelectAll();
    }

    public void Popdown()
    {
        if (!Usable) return;
        (motion, frame) = (Motion.Popdown, 0);
        (Scale, Alpha) = (1, 1);
        Leave();    // no key goes into a form that is not there
        Changed(LoginMarks.Pose);
    }

    /// <summary>The keys leave the form: it goes, or a window stands over it.</summary>
    public void Leave()
    {
        waits = false;
        if (Id.Focused) Id.Focus(false);
        if (Password.Focused) Password.Focus(false);
    }

    /// <summary>Ours: the window over the form is gone, and a line has the keys.</summary>
    public void TakeLine(bool password) { if (Usable) (password ? Password : Id).Focus(true); }

    /// <summary>Ours: an account was made. Its name stands in the form; the password is the player's to type.</summary>
    public void TakeMade(string id)
    {
        Id.SetText(id);
        Password.SetText("");
        back = null;
        Changed(LoginMarks.Lines);
    }

    /// <summary>Lets <paramref name="dt"/> seconds of the motion pass. The frame that built the form is long and does not skip it.</summary>
    public void Advance(double dt)
    {
        TakeKeys();
        if (motion == Motion.None) return;
        frame += Math.Min(dt, LongestStep) * Fps;
        bool ends = false;
        if (motion == Motion.Popup)
        {
            int at = (int)frame;
            ends = at >= popup.Length - 1;
            Scale = ends ? 1 : popup[at] + (popup[at + 1] - popup[at]) * (frame - at);
            if (ends) motion = Motion.None;
        }
        else
        {
            ends = frame >= PopdownFrames;
            Alpha = ends ? 0 : 1 - frame / PopdownFrames;
            if (ends) (motion, Gone) = (Motion.None, true);
        }
        Changed(LoginMarks.Pose);
        if (Gone && ends) Tell("OnEndPopdown");
    }
}

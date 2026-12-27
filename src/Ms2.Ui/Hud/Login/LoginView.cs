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

    /// <summary>The host made the two lines.</summary>
    public void Take(ITextLine id, ITextLine password)
    {
        (Id, Password) = (id, password);
        foreach (var line in new[] { id, password })
        {
            line.Changed += () => Changed(LoginMarks.Lines);
            line.FocusChanged += on => { if (on) back = line; Changed(LoginMarks.Lines); };
        }
    }

    /// <summary>initData (uilogindialog.cpp:263-279): the kept name, the lock closed when there is one, the locale name chosen. The
    /// timeline of the movie opens on its "popup".</summary>
    public void Fill(string id, string password, bool saveId)
    {
        Id.SetText(id);
        Password.SetText(password);
        (SaveId, LocaleName) = (saveId, true);
        Changed(LoginMarks.Boxes | LoginMarks.Lines);
        Popup();
    }

    /// <summary>The name goes from the screen (streamer mode).</summary>
    public void ForgetName()
    {
        Id.SetText("");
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

    /// <summary>The button: one login a press. With a name or a password missing nothing is sent, as in the movie; the line that is
    /// empty gets the keys, so the player sees what is missing. The controller answers with <see cref="Popdown"/>, and from then on the
    /// form takes no second press until it is shown again.</summary>
    public void Connect()
    {
        if (!Usable) return;
        if (Id.Text.Length == 0) { Id.Focus(true); return; }
        if (Password.Text.Length == 0) { Password.Focus(true); return; }
        Tell("OnConnect");
    }

    /// <summary>Enter (vfunc_13, uilogindialog.cpp:310-327): logs in once both are written, else goes to the line that is empty.</summary>
    public void Enter() => Connect();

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

    public bool Moves => motion != Motion.None;
    /// <summary>The popdown ran to its end: the form is not to be seen until the next popup.</summary>
    public bool Gone { get; private set; }
    public double Scale { get; private set; } = 1;
    public double Alpha { get; private set; } = 1;

    /// <summary>ShowConnectFailure's failConnect and popup (uilogindialog.cpp:500-507): the form is back with what was written.</summary>
    public void Popup()
    {
        (motion, frame, Gone) = (Motion.Popup, 0, false);
        (Scale, Alpha) = (popup[0], 1);
        Changed(LoginMarks.Pose);
        if (FocusOnShow) (back ?? Id).Focus(true);
    }

    public void Popdown()
    {
        if (!Usable) return;
        (motion, frame) = (Motion.Popdown, 0);
        (Scale, Alpha) = (1, 1);
        // no key goes into a form that is not there
        if (Id.Focused) Id.Focus(false);
        if (Password.Focused) Password.Focus(false);
        Changed(LoginMarks.Pose);
    }

    /// <summary>Lets <paramref name="dt"/> seconds of the motion pass. The frame that built the form is long and does not skip it.</summary>
    public void Advance(double dt)
    {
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

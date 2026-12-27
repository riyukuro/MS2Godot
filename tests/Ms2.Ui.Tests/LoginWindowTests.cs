using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The login form drawn by the engine, with a mouse and for a finger, over the real controller: what it sends, once a press,
/// and what stays written.</summary>
public class LoginWindowTests
{
    /// <summary>A form on its stage. No movie is read.</summary>
    sealed class Form
    {
        public readonly LoginDialogController C = new();
        public readonly LoginWindowHost Pc;
        public readonly PhoneLoginHost Page;
        public int Connects, Ended;
        double now;
        public readonly List<bool> Saved = new();
        public Player P => Pc?.Player ?? Page.Player;
        public LoginView V => C.Native;

        public Form(bool phone = false, string saved = "", LoginDialogController.Input? kept = null, double w = 1920, double h = 1080, PhoneScreen? on = null, double text = 1)
        {
            (C.SavedId, C.Kept) = (saved, kept);
            C.Connect += () => { Connects++; C.Popdown(); };   // as SceneLoginController.HideForConnect
            C.EndPopdown += () => Ended++;
            C.SaveIdChanged += Saved.Add;
            if (phone) Page = new PhoneLoginHost(C, new PhoneLoginWindow(new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, PhoneLoginWindow.LayoutWidth, text), new PhonePartsTests.Letters()))) { Window = { Clock = () => now } };
            else Pc = new LoginWindowHost(C);
            (P.StageW, P.StageH) = (w, h);
            P.Translate = k => k.TrimStart('$');
            Assert.That(new UiHost(P, C, new UiModel(null)).Load(), Is.True);
            Run(0.5);
        }

        public void Run(double s)
        {
            for (double t = 0; t < s; t += 1 / 60.0) { P.Tick(); if (Pc != null) Pc.Advance(1 / 60.0); else Page.Advance(1 / 60.0); }
        }

        public void Type(string s) { foreach (var ch in s) { P.Key(0, ch, true, true); P.Key(0, 0, false, true); } }

        public void Press(LoginSpot part)
        {
            var b = Pc.Window.PlaceOf(new((int)part)).Value;
            Pc.Window.MouseDown(b.X + b.Width / 2, b.Y + b.Height / 2);
            Pc.Window.MouseUp(b.X + b.Width / 2, b.Y + b.Height / 2, false);
        }

        public PhonePart Part(string name) { Page.Window.Settle(); return Page.Window.Card.Find(name); }
        public void Tap(string name)
        {
            var b = Part(name).Box;
            Page.Window.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Page.Window.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
            now += 1;   // two taps, not a double one
        }

        public void Id() { if (Pc != null) Press(LoginSpot.Id); else Tap("id"); }
        public void Password() { if (Pc != null) Press(LoginSpot.Password); else Tap("password"); }
        public void Login() { if (Pc != null) Press(LoginSpot.Login); else Tap("log in"); }
        public void Lock() { if (Pc != null) Press(LoginSpot.Lock); else Tap("save name"); }
    }

    [Test]
    public void OnePressLogsInOnceAndTheFormGoes([Values] bool phone)
    {
        var f = new Form(phone);
        f.Id(); f.Type("someone");
        f.Password(); f.Type("secret");
        Assert.That((f.C.Id, f.C.Password), Is.EqualTo(("someone", "secret")));
        bool Found() => f.Pc.Look(f.Pc.Entity.x + LoginWindow.LoginX + 20, f.Pc.Entity.y + LoginWindow.LoginY + 20) != default;
        if (!phone) Assert.That(Found(), Is.True, "the button is under the mouse");
        f.Login(); f.Login(); f.C.EnterKey();
        Assert.That(f.Connects, Is.EqualTo(1), "a second press while the form goes sends nothing");
        if (!phone) Assert.That(Found(), Is.False, "a form that goes takes no mouse and no finger");
        Assert.That(f.V.Id.Focused || f.V.Password.Focused, Is.False, "no key goes into a form that is not there");
        f.Run(0.6);
        Assert.That((f.Ended, f.V.Gone), Is.EqualTo((1, true)));
        f.C.EnterKey();
        if (phone) Assert.That(f.Part("log in"), Is.Null); else f.Login();
        Assert.That(f.Connects, Is.EqualTo(1), "nor when it is gone");
    }

    /// <summary>The window for a new account stands over the form: no key goes into it, and an account that was made leaves its name.</summary>
    [Test]
    public void AWindowOverTheFormTakesTheKeysAndLeavesTheNameOfANewAccount([Values] bool phone)
    {
        var f = new Form(phone);
        f.Id(); f.Type("half");
        f.Password(); f.Type("abc");
        f.V.Leave();
        f.Type("x");
        Assert.That((f.C.Id, f.C.Password, f.V.Id.Focused || f.V.Password.Focused), Is.EqualTo(("half", "abc", false)));
        f.V.TakeLine(true);
        f.Type("d");
        Assert.That(f.C.Password, Is.EqualTo("abcd"), "the window was closed: on with it");
        f.V.Leave();
        f.C.TakeMade("player");
        f.V.TakeLine(true);
        Assert.That((f.C.Id, f.C.Password, f.V.Password.Focused, f.Connects), Is.EqualTo(("player", "", true, 0)), "the password is the player's to type");
    }

    /// <summary>In streamer mode the name of a new account is in the form, but in stars, also after the form was built again; it can be read
    /// once it was taken away and another one is written.</summary>
    [Test]
    public void TheNameOfANewAccountIsHiddenOnAStream([Values] bool phone, [Values] bool rebuilt)
    {
        var f = new Form(phone, saved: "someone");
        f.C.TakeMade("player", hidden: true);
        if (rebuilt) f = new Form(!phone, saved: "someone", kept: f.C.Typed());
        f.C.FollowHiddenId();
        Assert.That((f.C.Id, f.C.IdHidden, f.V.Id.Secret, f.V.Password.Secret), Is.EqualTo(("player", true, true, true)));
        if (f.Page != null) Assert.That(f.Part("id").Label, Is.EqualTo("******"));
        f.Password(); f.Type("pw");
        Assert.That(f.C.InPassword, Is.True);
        f.Id();
        Assert.That(f.C.InPassword, Is.False);
        f.V.Id.SetText("");
        f.C.FollowHiddenId();
        f.Type("other");
        Assert.That((f.C.Id, f.C.IdHidden, f.V.Id.Secret, f.V.Password.Secret), Is.EqualTo(("other", false, false, true)));
        f.C.TakeMade("third", hidden: true);
        f.C.TakeMade("fourth");
        Assert.That(f.V.Id.Secret, Is.False, "the mode is off");
    }

    /// <summary>A press on the other line ends the writing in the first: a letter that is still put together there stays there.</summary>
    [Test]
    public void ThePressOnTheOtherLineEndsTheWritingInTheFirst()
    {
        var f = new Form();
        var ended = new List<NativeTextField>();
        f.Pc.Window.FinishTyping = ended.Add;
        f.Id(); f.Type("some");
        f.Id();
        Assert.That(ended, Is.Empty, "a press in the line that is written goes on in it");
        f.Password();
        Assert.That(ended, Is.EqualTo(new[] { f.Pc.Window.Id }));
        Assert.That(f.V.Password.Focused, Is.True);
    }

    /// <summary>What reads the form after its window is gone finds none, and no password in it.</summary>
    [Test]
    public void AReleasedFormIsNotTheControllers([Values] bool phone)
    {
        var f = new Form(phone);
        f.Password(); f.Type("secret");
        if (phone) f.Page.Release(); else f.Pc.Release();
        Assert.That(f.C.Native, Is.Null);
    }

    /// <summary>The mouse drawn over a line from its end to its begin chooses all of it: each line counts from its own begin.</summary>
    [Test]
    public void TheMouseChoosesWhatItIsDrawnOver([Values] bool secret)
    {
        var f = new Form();
        if (secret) f.Password(); else f.Id();
        (secret ? f.Pc.Window.Password : f.Pc.Window.Id).Pens = static t => Enumerable.Range(0, t.Length + 1).Select(static i => i * 8.0).ToArray();
        f.Type("someone");
        var (win, line) = (f.Pc.Window, secret ? f.Pc.Window.Password : f.Pc.Window.Id);
        line.Update(new ImeComposition());
        double y = (secret ? LoginWindow.PasswordY : LoginWindow.IdY) + 12;
        win.MouseDown(LoginWindow.LineX + LoginWindow.IdWide - 2, y);
        win.MouseMove(LoginWindow.LineX + 1, y);
        win.MouseUp(LoginWindow.LineX + 1, y, false);
        Assert.That((line.Field.selectionBeginIndex, line.Field.selectionEndIndex), Is.EqualTo((0, 7)));
    }

    [Test]
    public void ARefusalBringsTheFormBackWithWhatWasWritten([Values] bool phone)
    {
        var f = new Form(phone);
        f.Id(); f.Type("someone");
        f.Password(); f.Type("wrong");
        f.Login();
        f.Run(0.6);
        f.C.ShowConnectFailure();
        f.Run(0.5);
        Assert.That((f.C.Id, f.C.Password, f.V.Usable, f.V.Alpha, f.V.Scale), Is.EqualTo(("someone", "wrong", true, 1.0, 1.0)));
        Assert.That(f.V.Password.Focused, Is.EqualTo(!phone), "the keys are where they were; a phone's keyboard waits for a tap");
        f.Login();
        Assert.That(f.Connects, Is.EqualTo(2));
        // and a refusal while the form still goes
        f.Run(0.1);
        f.C.ShowConnectFailure();
        f.Run(0.5);
        f.Login();
        Assert.That(f.Connects, Is.EqualTo(3));
    }

    /// <summary>The game without a server asks for no name, and a server may know an account without a password.</summary>
    [Test]
    public void APasswordIsNotAskedForAsInTheClient([Values] bool phone, [Values] bool enter)
    {
        var f = new Form(phone);
        Assert.That(f.V.Id.Focused, Is.EqualTo(!phone), "on a phone the keyboard opens on a tap only");
        if (enter)
        {
            f.C.EnterKey();
            Assert.That((f.Connects, f.V.Id.Focused), Is.EqualTo((0, true)), "Enter goes to the name first");
            f.Type("someone");
            f.C.EnterKey();
        }
        else f.Login();
        Assert.That((f.Connects, f.V.Id.Focused, f.V.Password.Focused), Is.EqualTo((1, false, false)), "and the button opens no keyboard");
    }

    /// <summary>The keys wait for the refusal's box; then the wrong password is chosen, and the right one is typed over it.</summary>
    [Test]
    public void TheKeysComeBackWhenTheBoxIsGone()
    {
        var f = new Form();
        bool box = false;
        f.V.BoxUp = () => box;
        f.Type("someone");
        f.C.TabKey(); f.Type("wrong");
        f.Login();
        f.Run(0.6);
        box = true;
        f.C.ShowConnectFailure();
        f.Run(1);
        f.Type("ignored");
        Assert.That((f.V.Id.Focused || f.V.Password.Focused, f.C.Id, f.C.Password), Is.EqualTo((false, "someone", "wrong")), "what is typed at the box");
        box = false;
        f.Run(0.1);
        Assert.That((f.V.Password.Focused, f.V.Moves), Is.EqualTo((true, false)));
        f.Type("right");
        Assert.That((f.C.Id, f.C.Password), Is.EqualTo(("someone", "right")));
    }

    /// <summary>A login that starts while a box holds the keys back, and one whose line the player chose at the box, end the wait.</summary>
    [Test]
    public void TheWaitForTheBoxEnds([Values] bool login)
    {
        var f = new Form();
        bool box = true;
        f.V.BoxUp = () => box;
        f.C.ShowConnectFailure();
        f.V.Id.Focus(false);
        f.Run(0.5);
        if (login) f.Login(); else f.Password();
        box = false;
        f.Run(1);
        Assert.That((f.V.Moves, f.V.Id.Focused, f.V.Password.Focused), Is.EqualTo((false, false, !login)));
    }

    [Test]
    public void AKeptNameIsTypedOverAndAWrittenOneIsNot()
    {
        var f = new Form(saved: "someone");
        f.Type("other");
        Assert.That(f.C.Id, Is.EqualTo("other"));
        var g = new Form(kept: new LoginDialogController.Input("some", "", false));
        g.Type("one");
        Assert.That(g.C.Id, Is.EqualTo("someone"));
    }

    [Test]
    public void TabGoesBetweenTheLinesAndTheyTakeWhatTheMovieTakes()
    {
        var f = new Form();
        f.Type(new string('a', 40));
        f.C.TabKey();
        Assert.That(f.V.Password.Focused, Is.True);
        f.Type(new string('b', 40));
        Assert.That((f.C.Id.Length, f.C.Password.Length), Is.EqualTo((32, 16)));
        f.C.TabKey();
        Assert.That(f.V.Id.Focused, Is.True);
    }

    [Test]
    public void ThePasswordIsMaskedInBothForms([Values] bool phone)
    {
        var f = new Form(phone);
        var (id, pw) = ((AsTextField)f.C.Host.Child("m_inputID"), (AsTextField)f.C.Host.Child("m_inputPW"));
        Assert.That((id.displayAsPassword, pw.displayAsPassword), Is.EqualTo((false, true)));
        if (!phone) return;
        f.Password(); f.Type("secret");
        f.Id();
        Assert.That(f.Part("password").Label, Is.EqualTo("******"), "the line that is not being written shows its stars");
        Assert.That(f.Page.Window.Card.Parts.SelectMany(p => p.Texts).Any(t => t.Text.Contains("secret")), Is.False);
    }

    [Test]
    public void TheLockKeepsTheNameAndTheKeptInputComesBack([Values] bool phone)
    {
        var f = new Form(phone, saved: "someone");
        Assert.That((f.C.Id, f.C.SaveId, f.V.SaveId, f.V.LocaleName), Is.EqualTo(("someone", true, true, true)));
        f.Lock();
        Assert.That((f.V.SaveId, f.C.SaveId, f.Saved[^1]), Is.EqualTo((false, false, false)));
        f.Password(); f.Type("pw");
        var typed = f.C.Typed();
        var g = new Form(!phone, saved: "someone", kept: typed);
        Assert.That((g.C.Id, g.C.Password, g.C.SaveId, g.V.SaveId, g.C.Kept), Is.EqualTo(("someone", "pw", false, false, (LoginDialogController.Input?)null)));
    }

    [TestCase(1280, 720, 469.6 - 43.5, 518 - 19)]
    [TestCase(1837, 1034, 748.1 - 43.5, 821 - 19)]
    [TestCase(1869, 1052, 764.1 - 43.5, 838 - 19)]
    [TestCase(1920, 1080, 789.6 - 43.5, 865 - 19)]
    [TestCase(1920, 1200, 789.6 - 43.5, 985 - 19)]
    [TestCase(2560, 1080, 1109.6 - 43.5, 865 - 19)]
    public void ItStandsWhereTheMovieStands(double w, double h, double x, double y)
    {
        var f = new Form(w: w, h: h);
        Assert.That((f.Pc.Entity.x, f.Pc.Entity.y, f.Pc.Entity.scaleX), Is.EqualTo((x, y, 1.0)).Using<(double, double, double)>(
            (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.06 && Math.Abs(a.Item2 - b.Item2) < 0.06 && a.Item3 == b.Item3));
        Assert.That(x > 0 && y > 0 && x + LoginWindow.W < w && y + LoginWindow.H < h, Is.True);
    }

    /// <summary>At rest the form asks for no frame, so it costs none.</summary>
    [Test]
    public void AtRestItAsksForNothing([Values] bool phone)
    {
        var f = new Form(phone);
        f.Run(1);
        if (phone) { f.Page.Window.Settle(); Assert.That(f.Page.Window.Counting, Is.False); return; }
        f.Pc.Window.TakeMarks();
        for (int i = 0; i < 20; i++) f.Pc.Window.Advance(1 / 60.0);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 500; i++) f.Pc.Window.Advance(1 / 60.0); }), Is.Zero);
        Assert.That(f.Pc.Window.TakeMarks() & ~PlacedMarks.Own, Is.EqualTo((PlacedMarks)0));
    }

    [Test]
    public void ThePadReachesEveryPart()
    {
        var f = new Form();
        var pad = PadWalk.On(f.Pc);
        PadWalk.ReachesAll(pad);
        PadWalk.CostsNothing(pad);
        f.Press(LoginSpot.Help);
        Assert.That(f.Connects, Is.Zero);
    }

    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 440), new(1280, 720, 267), new(1440, 3120, 512) };

    [Test]
    public void ThePhonesPartsFitAFingerAndStandAboveTheKeyboard([ValueSource(nameof(Screens))] PhoneScreen s, [Values(1, 1.5)] double text)
    {
        var f = new Form(true, on: s, text: text);
        var w = f.Page.Window;
        foreach (var keyboard in new[] { 0, s.Height * 9 / 20 })
        {
            w.Keyboard = keyboard;
            w.Settle();
            var parts = w.Card.Parts;
            foreach (var p in parts)
            {
                Assert.That(w.Card.Box.Has(p.Box) && p.Box.X >= 0 && p.Box.Right <= s.Width, Is.True, p.Name);
                if (p.Tap != null) Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(w.M.Tap), p.Name);
                foreach (var t in p.Texts) Assert.That(t.X, Is.InRange(p.Box.X - 1, p.Box.Right), $"{p.Name}: {t.Text}");
            }
            Assert.That((parts[0].Kind, parts[0].Look, parts[0].Box), Is.EqualTo((PhoneKind.Panel, PhoneLook.Card, w.Card.Box)), "the words stand on a card, not on the picture behind");
            for (int i = 1; i < parts.Count; i++) for (int k = i + 1; k < parts.Count; k++)
                Assert.That(parts[i].Box.Meets(parts[k].Box), Is.False, $"{parts[i].Name} over {parts[k].Name}");
            Assert.That(w.PasswordBox.Bottom, Is.LessThanOrEqualTo(s.Height - keyboard), "what is written is seen");
        }
    }
}

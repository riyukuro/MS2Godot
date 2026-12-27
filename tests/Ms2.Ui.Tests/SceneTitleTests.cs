using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The login screen's logo, marks and buttons drawn by the engine: the same places, the same buttons and the same timing as the
/// movie has under the same controller, and what each button sends.</summary>
[DataFixture]
public class SceneTitleTests
{
    sealed class Screen
    {
        public readonly SceneLoginController C = new() { Region = 1, IsFeatureEnabled = static id => id == 0xd8 };
        public readonly SceneTitleHost Native;
        public readonly Player P;
        public readonly List<string> Sent = new();

        public Screen(double w, double h, MovieSource movies = null, SceneTitleRoom? room = null)
        {
            C.GameExit += () => Sent.Add("exit");
            C.GameOption += () => Sent.Add("option");
            C.Prev += () => Sent.Add("prev");
            C.EndPopdown += () => Sent.Add("gone");
            if (movies == null) P = (Native = new SceneTitleHost(C, room)).Player;
            else (_, P) = movies.Open(C.Movie, r => r.Budget = 20_000_000);
            (P.StageW, P.StageH, P.Translate) = (w, h, static k => k);
            C.Enter();
            C.BackgroundLoaded();
            Assert.That(new UiHost(P, C, new UiModel(null)).Load(), Is.True);
            C.SceneShown();
        }

        public void Frames(int n) { for (int i = 0; i < n; i++) { C.Tick(); P.Tick(); Native?.Advance(1 / 60.0); } }

        AsContainer Entity => (AsContainer)C.Host.Entity;
        AsDisplayObject Child(string name) => C.Host.Get(Entity, name) as AsDisplayObject;
        AsContainer Corner
        {
            get
            {
                for (int i = 0; i < Entity.numChildren; i++) if (Entity.getChildAt(i) is AsContainer c && c.getChildByName("m_option") != null) return c;
                return null;
            }
        }

        /// <summary>Where a thing stands and how much of it is seen, in the movie or in the window.</summary>
        public (double X, double Y, double Alpha) Of(string what)
        {
            double seen = Entity.alpha;
            if (Native is { } n)
            {
                var (win, view) = (n.Window, n.Window.View);
                return what switch
                {
                    "logo" => (win.Logo.X, win.Logo.Y, seen),
                    "marks" => (win.Marks.X, win.Marks.Y, seen),
                    "rights" => (win.CopyRight.X, win.CopyRight.Y, seen),
                    _ => win.PlaceOf(new((int)Enum.Parse<SceneTitleSpot>(what, true))) is { } p ? (p.X, p.Y, seen * view.ButtonsAlpha) : (-1, -1, 0),
                };
            }
            if (what is "logo" or "marks" or "rights")
            {
                var o = Child(what switch { "logo" => "m_titleParent", "marks" => "m_grade", _ => "m_copyRight" });
                return (o.x, o.y, seen);
            }
            return Corner is { } corner && corner.getChildByName("m_" + what) is { visible: true } b ? (corner.x + b.x * corner.scaleX, corner.y + b.y * corner.scaleY, seen * corner.alpha) : (-1, -1, 0);
        }
    }

    static readonly string[] things = ["logo", "marks", "rights", "exit", "option", "prev"];

    [Test, GameData]
    public void ItStandsAndMovesAsTheMovie([Values("1920x1080", "1922x1082", "1837x1034", "1280x720", "1920x1200", "2560x1080", "2560x1440", "3840x2160")] string size)
    {
        var at = size.Split('x').Select(double.Parse).ToArray();
        var movie = new Screen(at[0], at[1], TestData.Movies(TestData.Packs(DataSets.Dir())));
        var own = new Screen(at[0], at[1]);
        Step("come in", 10, 20, 40);
        movie.C.ShowTitle(); own.C.ShowTitle();
        Step("shown again", 5);
        movie.C.HideMovie(); own.C.HideMovie();
        Step("go", 5, 5, 15);
        movie.C.ShowTitle(); own.C.ShowTitle();
        Step("shown while gone", 10);
        movie.C.FailConnect(); own.C.FailConnect();
        Step("refused", 0, 5, 5, 20);
        movie.C.FailConnect(); own.C.FailConnect();
        Step("refused again", 5);
        Assert.That(own.Sent, Is.EqualTo(movie.Sent));

        void Step(string when, params int[] frames)
        {
            foreach (int n in frames)
            {
                movie.Frames(n); own.Frames(n);
                foreach (string what in things)
                {
                    var (a, b) = (movie.Of(what), own.Of(what));
                    Assert.That((b.X, b.Y), Is.EqualTo((a.X, a.Y)).Within(0.06), $"{what}, {when} +{n}");
                    Assert.That(b.Alpha, Is.EqualTo(a.Alpha).Within(0.09), $"{what} seen, {when} +{n}");
                }
            }
        }
    }

    static void Press(Screen s, SceneTitleSpot spot)
    {
        if (s.Native.Window.PlaceOf(new((int)spot)) is not { } b) return;
        s.Native.Window.MouseDown(b.X + b.Width / 2, b.Y + b.Height / 2);
        s.Native.Window.MouseUp(b.X + b.Width / 2, b.Y + b.Height / 2, false);
    }

    [Test]
    public void EachButtonSendsItsOwnAndNoneWhileTheTitleGoes()
    {
        var s = new Screen(1920, 1080);
        s.Frames(60);
        s.C.FailConnect();      // the quit button is there from the first refusal on
        foreach (var spot in new[] { SceneTitleSpot.Exit, SceneTitleSpot.Option, SceneTitleSpot.Prev }) Press(s, spot);
        Assert.That(s.Sent, Is.EqualTo(new[] { "exit", "option", "prev" }));
        s.Sent.Clear();
        var option = s.Native.Window.PlaceOf(new((int)SceneTitleSpot.Option)).Value;
        bool Found() => s.Native.Look(option.X + 20, option.Y + 20) != default;
        Assert.That(Found(), Is.True, "the button is under the mouse");
        s.C.HideMovie();
        Assert.That(Found(), Is.False, "a title that goes takes no mouse and no finger");
        Press(s, SceneTitleSpot.Option);
        s.Frames(30);
        Press(s, SceneTitleSpot.Option);
        Assert.That(s.Sent, Is.EqualTo(new[] { "gone" }));
        Assert.That(s.Native.Window.Taken.Width, Is.Zero, "what cannot be seen takes no mouse");
    }

    /// <summary>The movie's own fault: refused while it still fades, it stays as faint as it was then.</summary>
    [Test]
    public void ARefusalDuringTheFadeBringsAllOfItBack()
    {
        var s = new Screen(1920, 1080);
        s.Frames(60);
        s.C.HideMovie();
        s.Frames(8);
        s.C.FailConnect();
        s.Frames(30);
        Assert.That((s.Native.Window.View.Alpha, s.Sent.Count), Is.EqualTo((1.0, 0)));
    }

    /// <summary>A login may fail before the picture's own event has shown the title: it comes then.</summary>
    [Test]
    public void ARefusalBeforeTheTitleShowsIt()
    {
        var view = new SceneTitleView();
        view.FailConnect(true, true, false);
        Assert.That((view.Shown, view.Exit, view.Option, view.Prev, view.Usable), Is.EqualTo((true, true, true, false, true)));
        for (int i = 0; i < 60; i++) view.Advance(1 / 60.0);
        Assert.That(view.ButtonsAlpha, Is.EqualTo(1));
    }

    /// <summary>The frame that built the screen is long: the title, the form and the note of a mail do not skip their coming in for it.</summary>
    [Test]
    public void ALongFrameSkipsNothing()
    {
        var title = new SceneTitleView();
        title.Show(true, true, true, false);
        title.Advance(3);
        Assert.That((title.Frame, title.ButtonsAlpha), Is.EqualTo((3.0, 0.1)).Within(0.001));
        var form = new LoginView { FocusOnShow = false };
        form.Popup();
        form.Advance(3);
        Assert.That((form.Moves, form.Scale), Is.EqualTo((true, 1.035)));
        var note = new MailNoteView();
        note.Open(false);
        note.Advance(3);
        Assert.That(note.Frame, Is.EqualTo(3).Within(0.001));
        // a second press on its button while it goes does not begin that again
        note.Close();
        for (int i = 0; i < 4; i++) note.Advance(0.05);
        note.Close();
        note.Advance(0.05);
        Assert.That(note.Shows, Is.False);
    }

    [Test]
    public void AtRestNothingRuns()
    {
        var s = new Screen(1920, 1080);
        Assert.That(s.Native.Running, Is.True);
        s.Frames(130);
        Assert.That(s.Native.Running, Is.False);
    }

    /// <summary>On a phone every button is as large as a finger needs, on the screen, clear of its cut-outs and of the form, and the logo
    /// stays over the form.</summary>
    [Test]
    public void OnAPhoneAllOfItFits([Values("3120x1440", "2400x1080", "1280x720", "1920x1080")] string size, [Values(1, 2)] double text)
    {
        var at = size.Split('x').Select(int.Parse).ToArray();
        double dpi = at[1] / (68 / 25.4);
        var m = new PhoneMetrics(new PhoneScreen(at[0], at[1], dpi, at[0] / 24, 0, 0, at[1] / 40), PhoneLoginWindow.LayoutWidth, text);
        double scale = Math.Max(1, m.Foot / SceneTitleWindow.ButtonHigh);
        var form = PhoneLoginWindow.FormTop(m);
        var s = new Screen(at[0], at[1], room: new SceneTitleRoom(scale, m.SafeLeft, m.SafeTop, at[0] - m.SafeRight, at[1] - m.SafeBottom, form, PhoneLoginWindow.FormLeft(m)));
        s.Frames(60);
        s.C.FailConnect();
        var win = s.Native.Window;
        double formLeft = PhoneLoginWindow.FormLeft(m);
        Assert.That(win.Places.Count, Is.EqualTo(3), "the exit, the options and the way back");
        for (int i = 0; i < win.Places.Count; i++)
        {
            var p = win.Places[i];
            Assert.That(Math.Min(p.Width, p.Height) * scale / dpi * 25.4, Is.GreaterThanOrEqualTo(PhoneMetrics.TapMm - 0.2), "a finger's size");
            Assert.That(p.X * scale, Is.GreaterThanOrEqualTo(m.SafeLeft));
            Assert.That(p.Bottom * scale, Is.LessThanOrEqualTo(m.SafeBottom));
            Assert.That(p.Right * scale, Is.LessThanOrEqualTo(formLeft), "beside the form");
            var t = win.Taken;
            Assert.That(p.X >= t.X - 0.01 && p.Y >= t.Y - 0.01 && p.Right <= t.X + t.Width + 0.01 && p.Bottom <= t.Y + t.Height + 0.01, Is.True, "the screen takes the finger on it");
        }
        var logo = win.Logo;
        Assert.That(logo.Y * scale, Is.GreaterThanOrEqualTo(m.SafeTop));
        Assert.That((logo.Y + SceneTitleWindow.LogoHigh * logo.Scale) * scale, Is.LessThanOrEqualTo(form), "the logo over the form");
        Assert.That(logo.Scale * scale * SceneTitleWindow.LogoHigh / dpi * 25.4, Is.GreaterThan(15), "a logo that can be seen");
        Assert.That(win.Marks.X * scale, Is.LessThanOrEqualTo(m.SafeRight));

        win.FormAt = form;
        Assert.That(win.LogoShows, Is.True, "over the form at the lower edge");
        s.Frames(130);
        win.TakeMarks();
        win.FormAt = m.SafeTop;
        Assert.That(win.LogoShows, Is.False, "the form over a keyboard stands in its place");
        Assert.That(win.TakeMarks(), Is.EqualTo(PlacedMarks.Own), "drawn at once");
        win.FormAt = form;
        Assert.That(win.LogoShows, Is.True, "the keyboard went");
    }

    /// <summary>A small screen with a wide cut-out has no room for two of a finger's size beside the form: they stand over each other.</summary>
    [Test]
    public void ButtonsThatDoNotFitBesideTheFormStandOverEachOther()
    {
        var m = new PhoneMetrics(new PhoneScreen(1280, 720, 312, 110), PhoneLoginWindow.LayoutWidth);
        double scale = m.Foot / SceneTitleWindow.ButtonHigh;
        var s = new Screen(1280, 720, room: new SceneTitleRoom(scale, m.SafeLeft, m.SafeTop, 1280 - m.SafeRight, 720 - m.SafeBottom, PhoneLoginWindow.FormTop(m), PhoneLoginWindow.FormLeft(m)));
        s.Frames(60);
        s.C.FailConnect();
        var win = s.Native.Window;
        Assert.That(win.Places.Count, Is.EqualTo(3));
        var taken = win.Taken;
        for (int i = 0; i < 3; i++)
        {
            var p = win.Places[i];
            Assert.That(p.Right * scale, Is.LessThanOrEqualTo(PhoneLoginWindow.FormLeft(m)));
            Assert.That((p.X, p.Bottom), Is.EqualTo((win.Places[0].X, win.Places[0].Bottom - i * SceneTitleWindow.ButtonHigh)));
            Assert.That(p.X >= taken.X && p.Y >= taken.Y && p.Right <= taken.X + taken.Width && p.Bottom <= taken.Y + taken.Height, Is.True, "the screen takes the finger on it");
        }
    }
}

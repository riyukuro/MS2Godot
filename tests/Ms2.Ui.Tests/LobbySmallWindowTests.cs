using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The notice at the character list and the film of the creation as the engine draws them, on the desktop and on a phone, over the
/// real controllers (needs MS2_DATA).</summary>
[NonParallelizable]
[DataFixture]
public class LobbySmallWindowTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static GameTables Tables => tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    // ---- the notice

    static WindowHand<PhoneLoginNoticeWindow, PhoneLoginNoticeHost> Notice(LoginNoticeController c, bool phone, PhoneScreen? screen = null, double text = 1) =>
        new(c, new UiModel(Tables), phone,
            () => { var h = new LoginNoticeWindowHost(c); return (h, h.Window); },
            kit => { var (h, p) = PhoneLoginNoticeWindow.For(c, kit); return ((PhoneLoginNoticeWindow)p, (PhoneLoginNoticeHost)h); },
            screen, text, PhoneLoginNoticeWindow.LayoutWidth);

    [Test]
    [GameData]
    public void TheNoticeTakesOnePressAndIsGone([Values] bool phone, [Values("create", "close", "escape")] string way)
    {
        var told = new List<string>();
        var c = new LoginNoticeController();
        c.OpenDialog += id => told.Add("open " + id.ToString("x"));
        c.Unloaded += () => told.Add("gone");
        int sent = 0;
        c.Send = _ => sent++;
        var hand = Notice(c, phone);
        var view = c.Native;
        hand.Run(0.5);
        Assert.That(sent, Is.EqualTo(1), "the server hears once that it was shown");
        if (way == "escape") c.EscapeKey();
        else if (phone) hand.Tap(way);
        else hand.Click(way == "create" ? LoginNoticeSpot.Create : LoginNoticeSpot.Close);
        // whatever is pressed while it fades is one press too many
        view.Create();
        view.Leave();
        hand.Run(1);
        Assert.That(string.Join(", ", told), Is.EqualTo(way == "create" ? "open 4eea, gone" : "gone"));
    }

    [Test]
    [GameData]
    public void TheNoticeFitsEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        var hand = Notice(new LoginNoticeController(), true, BoardHand.Screens[screen], text);
        hand.PartsFit("open");
        hand.RestsForNothing();
    }

    [Test]
    [GameData]
    public void AGamepadReachesTheNoticesButton()
    {
        var hand = Notice(new LoginNoticeController(), false);
        hand.PadReachesAll();
        hand.RestsForNothing();
    }

    // ---- the film

    const string Path = "Common/Customize_Intro.usm";

    static WindowHand<PhoneGuideMovieWindow, PhoneGuideMovieHost> Film(GuideMovieDialogController c, bool phone, PhoneScreen? screen = null, double text = 1) =>
        new(c, new UiModel(Tables), phone,
            () => { var h = new GuideMovieWindowHost(c); return (h, h.Window); },
            kit => { var (h, p) = PhoneGuideMovieWindow.For(c, kit); return ((PhoneGuideMovieWindow)p, (PhoneGuideMovieHost)h); },
            screen, text, PhoneGuideMovieWindow.LayoutWidth);

    [Test]
    [GameData]
    public void TheFilmPlaysAndIsLeftOnce([Values] bool phone, [Values] bool escape)
    {
        int gone = 0;
        var c = new GuideMovieDialogController { MoviePath = () => Path };
        c.Unloaded += () => gone++;
        var hand = Film(c, phone);
        var view = c.Native;
        hand.Run(0.5);
        Assert.That((c.Path, view.Film, ModalDialogController.IsModalDialogShown), Is.EqualTo((Path, Path, true)));
        if (phone) Assert.That(hand.Page.Film?.Movie, Is.EqualTo(Path));
        if (escape) c.EscapeKey();
        else if (phone) hand.Tap("close");
        else hand.Click(GuideMovieSpot.Close);
        view.Leave();
        hand.Run(1);
        Assert.That((gone, ModalDialogController.IsModalDialogShown), Is.EqualTo((1, false)), "the keys are the scene's again");
    }

    [Test]
    [GameData]
    public void AMissingFilmStillHasItsWayOut([Values] bool phone)
    {
        var c = new GuideMovieDialogController { MoviePath = () => null };
        var hand = Film(c, phone);
        hand.Run(0.5);
        Assert.That(c.Native.Film, Is.Empty);
        if (phone) hand.Tap("close");
        else hand.Click(GuideMovieSpot.Close);
        hand.Run(1);
        Assert.That(c.IsClosed || c.Host?.Entity == null, Is.True);
    }

    [Test]
    public void ACaptionWithoutItsTextShowsNothing()
    {
        var view = new GuideMovieView();
        int told = 0;
        view.Captioned = () => told++;
        view.Say("one");
        view.Say("one");
        Assert.That((told, view.Words(k => "Text of " + k), view.Words(k => k), view.Words(_ => null)), Is.EqualTo((1, "Text of one", "", "")));
        view.Say(null);
        Assert.That((told, view.Caption, view.Words(k => "Text of " + k)), Is.EqualTo((2, "", "")));
    }

    [Test]
    [GameData]
    public void TheCaptionStandsInTheFilmOnEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 2)] double text)
    {
        var c = new GuideMovieDialogController { MoviePath = () => Path };
        var hand = Film(c, true, BoardHand.Screens[screen], text);
        hand.Page.Translate = _ => "Change the look of your character until it is just as you want it to be, then give it a name.";
        hand.Run(0.5);
        PhonePart[] Lines() => hand.Page.Areas.First(a => a.Name == "caption").Parts.Where(p => p.Kind == PhoneKind.Text).ToArray();
        Assert.That(Lines(), Is.Empty);
        c.Native.Say("one");
        hand.Run(0.1);
        var (_, film, _) = hand.Page.Film.Value;
        Assert.That(Lines(), Is.Not.Empty);
        foreach (var p in Lines())
            Assert.That(p.Box.X >= film.X && p.Box.Right <= film.Right && p.Box.Y >= film.Y && p.Box.Bottom <= film.Bottom, Is.True, $"{p.Box} in {film}");
        c.Native.Say("");
        hand.Run(0.1);
        Assert.That(Lines(), Is.Empty);
        hand.Tap("close");
    }

    [TestCase(1280, 720)]
    [TestCase(1920, 1080)]
    [TestCase(2560, 1440)]
    [TestCase(3440, 1440)]
    [TestCase(3840, 2160)]
    [TestCase(1024, 768)]
    public void TheFilmStandsWholeInTheMiddleOfEveryStage(int wide, int high)
    {
        double r = GuideMovieWindow.Scale(wide, high);
        var window = new GuideMovieWindow(new GuideMovieView());
        window.View.SetStage(wide / r, high / r);
        var (x, y) = window.Corner;
        Assert.That(x >= 0 && y >= 0 && (x + GuideMovieWindow.FrameWidth) * r <= wide && (y + GuideMovieWindow.FrameHeight) * r <= high, Is.True, $"{x} {y} at {r}");
        Assert.That(x, Is.EqualTo((window.Width - GuideMovieWindow.FrameWidth) / 2).Within(1));
        Assert.That(y, Is.EqualTo((window.Height - GuideMovieWindow.FrameHeight) / 2).Within(1));
        Assert.That(window.HitTest(3, 3).Part, Is.Not.Zero, "a press beside the film does not reach what is under it");
    }

    [Test]
    [GameData]
    public void TheFilmFitsEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 2)] double text)
    {
        var hand = Film(new GuideMovieDialogController { MoviePath = () => Path }, true, BoardHand.Screens[screen], text);
        hand.PartsFit("open");
        var (area, box, _) = hand.Page.Film.Value;
        Assert.That(area.Box.Has(box), Is.True);
        Assert.That(box.W / (double)box.H, Is.EqualTo(16 / 9.0).Within(0.01));
        hand.RestsForNothing();
    }

    [Test]
    [GameData]
    public void AGamepadReachesTheFilmsWayOut()
    {
        var hand = Film(new GuideMovieDialogController { MoviePath = () => Path }, false);
        hand.PadReachesAll();
    }
}

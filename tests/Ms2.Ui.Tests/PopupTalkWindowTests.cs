using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The small npc talk drawn by the engine: its parts, its presses, and that <see cref="PopupNpcTalkController"/> runs it as it
/// runs the movie.</summary>
[DataFixture]
public class PopupTalkWindowTests
{
    static (PopupTalkWindow Window, List<string> Sent) New(string end = "End")
    {
        var sent = new List<string>();
        var w = new PopupTalkWindow { Report = sent.Add };
        w.SetLine(new PopupTalkLine("face", "Npc", "words", end, "Next"));
        return (w, sent);
    }

    static void Click(PopupTalkWindow w, double x, double y) { w.MouseDown(x, y); w.MouseUp(x, y, false); }

    [Test]
    public void AClickOnAButtonIsReportedOnceAndOneBesideItIsNot()
    {
        var (w, sent) = New();
        Click(w, PopupTalkWindow.NextX + 1, PopupTalkWindow.ButtonY + 1);
        Click(w, PopupTalkWindow.EndX + 1, PopupTalkWindow.ButtonY + 1);
        Assert.That(sent, Is.EqualTo(new[] { "onClickNext", "onClickEnd" }));
        Click(w, 300, 40);
        Click(w, PopupTalkWindow.NextX + 1, PopupTalkWindow.ButtonY - 1);
        Assert.That(sent, Has.Count.EqualTo(2), "the picture beside the buttons");
    }

    [Test]
    public void APressLetGoElsewhereIsNoClick()
    {
        var (w, sent) = New();
        w.MouseDown(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        w.MouseUp(PopupTalkWindow.EndX + 5, PopupTalkWindow.ButtonY + 5, false);
        w.MouseDown(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        w.MouseGone();
        w.MouseUp(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5, false);
        Assert.That(sent, Is.Empty);
    }

    [Test]
    public void AButtonThatChangedUnderAHeldMouseIsNotPressed()
    {
        var (w, sent) = New();
        w.MouseDown(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        w.SetLine(new PopupTalkLine("face", "Npc", "the last words", null, "Complete"));
        w.MouseUp(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5, false);
        Assert.That(sent, Is.Empty, "the player pressed Next, not Complete");
    }

    [Test]
    public void TheLastLineHasNoEndButton()
    {
        var (w, sent) = New(end: null);
        Assert.That(w.HitTest(PopupTalkWindow.EndX + 5, PopupTalkWindow.ButtonY + 5), Is.EqualTo(PopupTalkSpot.Panel));
        Click(w, PopupTalkWindow.EndX + 5, PopupTalkWindow.ButtonY + 5);
        w.Press(PopupTalkSpot.End);
        Assert.That(sent, Is.Empty);
    }

    [Test]
    public void OnlyTheButtonsSoundAndLightUp()
    {
        var (w, _) = New();
        Assert.That(w.PressSound(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5), Is.EqualTo(UiSound.ButtonClick));
        Assert.That(w.PressSound(20, 20), Is.Null);
        Assert.That(w.LookOf(PopupTalkSpot.Next), Is.EqualTo("up"));
        w.MouseMove(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        Assert.That(w.LookOf(PopupTalkSpot.Next), Is.EqualTo("over"));
        w.MouseDown(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        Assert.That(w.LookOf(PopupTalkSpot.Next), Is.EqualTo("down"));
        Assert.That(w.LookOf(PopupTalkSpot.End), Is.EqualTo("up"));
    }

    [Test]
    public void NothingIsDrawnAgainWhileNothingChanges()
    {
        var (w, _) = New();
        w.Drawn();
        int asked = 0;
        w.Changed = () => asked++;
        w.MouseMove(300, 40); w.Drawn(); asked = 0;
        for (int i = 0; i < 10; i++) { w.MouseMove(300 + i, 40); w.Advance(0.016); }
        Assert.That((asked, w.Dirty, w.Counting), Is.EqualTo((0, false, false)));
        w.MouseMove(PopupTalkWindow.NextX + 5, PopupTalkWindow.ButtonY + 5);
        Assert.That((asked, w.Dirty, w.LineChanged), Is.EqualTo((1, true, false)), "a button lights up: the line is not drawn again");
    }

    [Test]
    public void WithFingersTheButtonsAreLargerAndClearOfTheTextAndEachOther()
    {
        var (w, sent) = New();
        w.Fingers = true;
        var (end, next) = (w.Box(PopupTalkSpot.End), w.Box(PopupTalkSpot.Next));
        Assert.That((end.W, end.H), Is.EqualTo((PopupTalkWindow.ButtonWidth * 1.6, PopupTalkWindow.ButtonHeight * 1.6)));
        Assert.That(end.Y, Is.GreaterThanOrEqualTo(162), "the text field ends at 162");
        Assert.That((next.X - end.X - end.W, PopupTalkWindow.Width - next.X - next.W), Is.EqualTo((8d, 12d)));
        Assert.That(end.X, Is.GreaterThan(157), "clear of the portrait");
        Assert.That(w.ShownHeight, Is.EqualTo(next.Y + next.H));
        Click(w, next.X + 1, next.Y + next.H - 1);
        Click(w, end.X + 1, end.Y + 1);
        Assert.That(sent, Is.EqualTo(new[] { "onClickNext", "onClickEnd" }));
        w.SetLine(new PopupTalkLine("", "", "Words", "End (Esc)", "Next[Space]") { EndKey = "Esc", NextKey = "Space" });
        Assert.That((w.LabelOf(PopupTalkSpot.End), w.LabelOf(PopupTalkSpot.Next)), Is.EqualTo(("End", "Next")), "a finger presses no key");
        w.MouseDown(next.X + 1, next.Y + 1);
        w.Fingers = false;
        Assert.That((w.LabelOf(PopupTalkSpot.End), w.LabelOf(PopupTalkSpot.Next)), Is.EqualTo(("End (Esc)", "Next[Space]")));
        w.MouseUp(next.X + 1, next.Y + 1, false);
        Assert.That(sent, Has.Count.EqualTo(2), "the button went away under the finger");
    }

    // ---- with the controller, on the data's own talks

    const int Wildflower = 92000010, Second = 92000020, Field = 2000147;
    sealed record Tables(PackSet Packs, MovieSource Movies, QuestTable Quests, Ms2.Formats.World.QuestScriptTable Scripts);
    static readonly PerDataSet<Tables> tables = new();
    static Tables T()
    {
        if (tables.Value != null) return tables.Value;
        var packs = TestData.Packs(DataSets.Dir());
        return tables.Value = new(packs, TestData.Movies(packs), QuestTable.Load(packs, new[] { "en" }, "KR", _ => true),
            new Ms2.Formats.World.QuestScriptTable(packs, (e, c, k) => FeatureElements.Collect(packs, e, c, k)));
    }

    static PopupNpcTalkController Controller(QuestRecord record = null) => new()
    {
        FindQuestTalk = (q, step) => T().Scripts.Find(q, step) is { Contents.Count: > 0 } s ? s.Contents.Select(x => new PopupNpcTalkController.Line(x.Text, x.SpeakerIllust)).ToList() : null,
        QuestOf = T().Quests.Quest, RecordOf = q => record, FieldId = () => Field, NpcName = id => "Npc",
    };

    static (UiHost Host, Player Player, PopupTalkHost Shell) Load(PopupNpcTalkController c)
    {
        var shell = new PopupTalkHost(c);
        var p = shell.Player;
        (p.StageW, p.StageH) = (1920, 1080);
        var model = new UiModel(GameTables.Shared(T().Packs, "en")) { Keys = new KeyTable(T().Packs, "en") };
        model.Keys.Apply(UiFixture.NewCharacterKeyTable());
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True);
        for (int i = 0; i < 60 && !c.Loaded; i++) p.Tick();
        Assert.That(c.Loaded, Is.True);
        return (h, p, shell);
    }

    static void Run(PopupTalkHost shell, double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) shell.Advance(1 / 60.0); }

    static void Click(PopupTalkHost shell, double x)
    {
        var (gx, gy) = shell.Entity.LocalToGlobal(x + 5, PopupTalkWindow.ButtonY + 5);
        shell.Player.Click(gx, gy);
    }

    [Test]
    [GameData]
    public void ItComesAndGoesAsTheMovieDoes()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        // the heights of the running movie, frame by frame at 60 a second
        double[] opens = [718, 704.72, 692.93, 683.2, 674.3, 666.89, 661.28, 656.77, 653.74, 652.26, 652], closes = [672.53, 688.37, 701.5, 710.81, 716.09];
        foreach (double y in opens)
        {
            Assert.That(shell.Entity.y, Is.EqualTo(y).Within(1.8));
            Assert.That(shell.Entity.alpha, Is.EqualTo((718 - y) / 66).Within(0.03));
            shell.Advance(1 / 60.0);
        }
        Assert.That((shell.Entity.y, shell.Entity.alpha, shell.Running), Is.EqualTo((652d, 1d, false)));
        Click(shell, PopupTalkWindow.EndX);
        foreach (double y in closes)
        {
            shell.Advance(1 / 60.0);
            Assert.That(shell.Entity.y, Is.EqualTo(y).Within(1.8));
        }
        Assert.That(c.IsClosed, Is.False);
        shell.Advance(1 / 60.0);
        shell.Advance(1 / 60.0);
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void ThePadReachesBothButtonsAndLeavesTheFieldAlone()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        Run(shell, 0.5);
        var focus = PadWalk.On(shell);
        PadWalk.ReachesAll(focus);
        PadWalk.CostsNothing(focus);
        Ms2.Ui.Pad.IPadWindow pad = shell;
        Assert.That((pad.TakesPad, pad.TakesAll, pad.EntersByItself), Is.EqualTo((true, false, false)));
        Assert.That(pad.FirstPlace.Kind, Is.EqualTo((int)PopupTalkSpot.Next));
    }

    [Test]
    [GameData]
    public void ItStandsWhereTheMovieStandsAndShowsEachLine()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        Run(shell, 0.5);
        Assert.That((shell.Entity.x, shell.Entity.y, shell.Entity.alpha), Is.EqualTo((661d, 652d, 1d)), "measured on the movie at 1920x1080");
        var lines = T().Scripts.Find(Wildflower, 100).Contents;
        for (int i = 0; i < lines.Count; i++)
        {
            Assert.That(shell.Window.Line.Text, Is.EqualTo(lines[i].Text));
            Assert.That(shell.Window.Portrait, Is.EqualTo($@"img://icon:Data\Resource\Image\Quest\Portrait\{lines[i].SpeakerIllust}.png"));
            Assert.That(shell.Window.Line.End == null, Is.EqualTo(i == lines.Count - 1), "Close is hidden on the last line");
            if (i < lines.Count - 1) Click(shell, PopupTalkWindow.NextX);
        }
    }

    [Test]
    [GameData]
    public void CompletingIsSentOnceHoweverOftenTheButtonIsPressed()
    {
        var c = Controller(new QuestRecord(Wildflower, 1, 0, 0, 0, true, false));
        int sent = 0;
        c.SendComplete += _ => sent++;
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        Run(shell, 0.5);
        for (int i = 0; i < 4; i++) { Click(shell, PopupTalkWindow.NextX); c.Key(PopupNpcTalkController.PopupKey.Talk); }
        Run(shell, 0.5);
        Click(shell, PopupTalkWindow.NextX);
        Assert.That(sent, Is.EqualTo(1));
        Assert.That(c.IsClosed, Is.True, "closed when its motion is over");
    }

    [Test]
    [GameData]
    public void AnotherTalkWhileItIsOpenStartsAtItsFirstLine()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        Run(shell, 0.5);
        Click(shell, PopupTalkWindow.NextX);
        c.StartQuestTalk(Second);
        Assert.That(shell.Window.Line.Text, Is.EqualTo(T().Scripts.Find(Second, 100).Contents[0].Text));
        Click(shell, PopupTalkWindow.EndX);
        Run(shell, 0.5);
        Assert.That((c.IsClosed, c.Quest), Is.EqualTo((true, 0)));
    }

    [Test]
    [GameData]
    public void ATalkThatStartsWhileTheLastOneLeavesIsNotLost()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (h, _, shell) = Load(c);
        bool gone = false;
        int opened = 0;
        c.Unloaded += () => { if (!gone) h.Unload(); gone = true; };
        c.OpenRequested += () => opened++;
        Run(shell, 0.5);
        Click(shell, PopupTalkWindow.EndX);
        Run(shell, 0.05);
        Assert.That((c.CloseRuns, gone), Is.EqualTo((true, false)));
        c.StartQuestTalk(Second);
        Assert.That((gone, opened, c.Quest), Is.EqualTo((true, 1, Second)));
        shell.Release();
        (_, _, shell) = Load(c);
        Run(shell, 0.5);
        Assert.That(shell.Window.Line.Text, Is.EqualTo(T().Scripts.Find(Second, 100).Contents[0].Text));
        Assert.That(c.IsClosed, Is.False);
    }

    [Test]
    [GameData]
    public void ALineFollowsTheStreamerMode()
    {
        var c = Controller();
        string me = "Me";
        c.ReplaceWords = s => me + s;
        c.StartQuestTalk(Wildflower);
        var (_, _, shell) = Load(c);
        Run(shell, 0.5);
        me = "";
        c.OnStreamerModeChanged();
        Assert.That(shell.Window.Line.Text, Is.EqualTo(T().Scripts.Find(Wildflower, 100).Contents[0].Text));
        Click(shell, PopupTalkWindow.EndX);
        c.OnStreamerModeChanged();
        Run(shell, 0.5);
        c.OnStreamerModeChanged();
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void TheMovieTakesOverAtTheLineTheWindowShowed()
    {
        var c = Controller();
        c.StartQuestTalk(Wildflower);
        var (h, _, shell) = Load(c);
        Run(shell, 0.5);
        Click(shell, PopupTalkWindow.NextX);
        h.Unload();
        shell.Release();
        Assert.That(c.Native, Is.Null);
        var (_, p) = T().Movies.Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        var movie = new UiHost(p, c, h.Model);
        Assert.That(movie.Load(), Is.True);
        for (int i = 0; i < 60 && Ms2.Avm2.Rt.ToString(movie.Get(movie.Child("m_script"), "text")) != T().Scripts.Find(Wildflower, 100).Contents[1].Text; i++) p.Tick();
        Assert.That(c.LineIndex, Is.EqualTo(1));
        Assert.That(Ms2.Avm2.Rt.ToString(movie.Get(movie.Child("m_script"), "text")), Is.EqualTo(T().Scripts.Find(Wildflower, 100).Contents[1].Text));
    }
}

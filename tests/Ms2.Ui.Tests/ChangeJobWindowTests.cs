using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The job advancement as the engine draws it for a mouse and as a phone's page (needs MS2_DATA).</summary>
[DataFixture]
public class ChangeJobWindowTests
{
    static readonly PerDataSet<ChangeJobTable> tables = new();
    static ChangeJobTable JobTable => tables.Value ??= ChangeJobTable.Load(ProgressData.Of.Packs, id => LobbyFeatures.IsEnabled(ProgressData.Of.Packs, FeatureTable.Names[id - 1]), ProgressData.Of.Tables);

    static (ChangeJobDialogController C, ProgressHand Hand, List<int> Begun) Open(bool phone, int job, PhoneScreen? screen = null, double text = 1)
    {
        var model = ProgressData.Of.Model(60);
        var t = model.Tables;
        var player = new SkillTooltipPlayer { Jobs = new JobSystem(t.Skills), Level = 60 };
        var c = new ChangeJobDialogController
        {
            Table = JobTable, SubJob = () => job, SkillData = id => t.Skills.GetSkillData(id), SkillName = t.SkillName,
            SkillTooltip = id => SkillTooltip.Build(t, player, id, 1, 0x10, true),
        };
        var begun = new List<int>();
        c.JobChangeNotice += begun.Add;
        return (c, new(c, model, phone, () => { var h = new ChangeJobWindowHost(c); return (h, h.Window); },
            kit => { var page = new PhoneChangeJobWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text), begun);
    }

    static IEnumerable<int> Jobs => Enumerable.Range(1, 11).Select(static n => n * 100);
    static void Press(ProgressHand hand, bool phone) { if (phone) hand.Tap("change"); else hand.Click(ChangeJobSpot.Change); }

    [GameData, Test]
    public void APageThatHasJustComeTakesNoPress()
    {
        var (c, hand, begun) = Open(true, 100);
        hand.Close();
        hand.Waits = 0;
        hand.Reopen(true);
        hand.Tap("skill 0");
        hand.Tap("change");
        Assert.That((begun.Count, hand.Page.Popup.Hidden, c.IsClosed), Is.EqualTo((0, true, false)), "the finger was on the field");
        hand.Run(0.4);
        hand.Tap("change");
        Assert.That(begun, Has.Count.EqualTo(1));
    }

    [GameData, Test]
    public void EveryJobShowsItsTextsFilmAndSkills([Values] bool phone)
    {
        foreach (int job in Jobs)
        {
            var (c, hand, _) = Open(phone, job);
            var (v, row) = (c.Native, JobTable.Get(job));
            Assert.That((v.Job, v.Name, v.Film), Is.EqualTo((row.ChangeSubJobCode, row.JobName, row.Movie)));
            Assert.That((v.Desc, v.First, v.Second), Is.EqualTo((row.Desc, row.SkillDesc1, row.SkillDesc2)));
            Assert.That(v.Skills.Select(s => s.Id), Is.EqualTo(row.Skills1.Concat(row.Skills2)), $"{job}");
            Assert.That(v.Skills.Select(s => s.Place), Is.EqualTo(Enumerable.Range(0, 8)), $"{job}");
            Assert.That(v.Skills.All(s => s.Name != "" && s.Icon != "" && v.TipOfSkill(s.Place) != null), Is.True, $"{job}");
            if (phone) for (int i = 0; i < 8; i++) Assert.That(hand.Has("skill " + i), Is.True, $"{job} skill {i}");
            else Assert.That(Enumerable.Range(0, hand.Pc.Places.Count).Count(i => hand.Pc.Places[i].Part == (int)ChangeJobSpot.Skill), Is.EqualTo(8), $"{job}");
            Assert.That(hand.Errors, Is.Empty);
        }
    }

    [GameData, Test]
    public void ASkillTheTableLacksLeavesNoGap()
    {
        var (c, _, _) = Open(false, 100);
        var row = JobTable.Get(100);
        var all = c.SkillData;
        c.SkillData = id => id == row.Skills1[1] ? null : all(id);
        c.SetData(100);
        Assert.That(c.Native.Skills.Select(s => (s.Place, s.Id)), Is.EqualTo(new[] { (0, row.Skills1[0]), (1, row.Skills1[2]), (2, row.Skills1[3]) }
            .Concat(row.Skills2.Select((id, i) => (ChangeJobView.Across + i, id)))));
    }

    [GameData, Test]
    public void TheButtonShutsTheWindowAndBeginsTheTalkOnce([Values] bool phone)
    {
        var (c, hand, begun) = Open(phone, 200);
        Press(hand, phone);
        c.OnCallback(ChangeJobView.Change, Array.Empty<object>());      // the second press of a double click
        Assert.That(begun, Is.EqualTo(new[] { JobTable.GetStartQuestId(200) }));
        hand.Run(1);
        Assert.That(c.IsClosed, Is.True);
        Assert.That(begun, Has.Count.EqualTo(1));
    }

    [GameData, Test]
    public void TheWayOutAsksNothing([Values] bool phone, [Values] bool escape)
    {
        var (c, hand, begun) = Open(phone, 200);
        if (escape) c.EscapeKey(); else if (phone) hand.Tap("close"); else hand.Click(ChangeJobSpot.Close);
        hand.Run(1);
        Assert.That(c.IsClosed, Is.True);
        Assert.That(begun, Is.Empty);
    }

    /// <summary>The movie centres its band of 1920 x 875; a screen that is smaller shows it smaller, with its way out.</summary>
    [GameData, TestCase(1920, 1080, 1.0), TestCase(3120, 1440, 1.0), TestCase(1280, 720, 0.0)]
    public void TheBandStandsInTheMiddleOfTheScreen(int w, int h, double fit)
    {
        var (c, hand, _) = Open(false, 100);
        hand.Stage(w, h);
        var (left, top) = hand.PcHost.Entity.LocalToGlobal(0, 0);
        var (right, bottom) = hand.PcHost.Entity.LocalToGlobal(ChangeJobWindow.Wide, ChangeJobWindow.High);
        Assert.That((left + right) / 2, Is.EqualTo(w / 2.0).Within(1));
        Assert.That((top + bottom) / 2, Is.EqualTo(h / 2.0).Within(1));
        Assert.That(left, Is.GreaterThanOrEqualTo(0));
        if (fit > 0) Assert.That(right - left, Is.EqualTo(ChangeJobWindow.Wide * fit).Within(0.5));
        Assert.That(hand.Reaches(ChangeJobSpot.Close, 0), Is.True);
    }

    /// <summary>The band comes in with its pictures, once: not again for the other form or for the same job.</summary>
    [GameData, Test]
    public void TheEntranceWaitsForItsPicturesAndEnds()
    {
        var (_, hand, _) = Open(false, 100);
        var w = (ChangeJobWindow)hand.Pc;
        w.Pictures = static () => (false, false);
        hand.Run(2);
        Assert.That(w.Frame, Is.EqualTo(ChangeJobWindow.First), "nobody drew it yet");
        w.Pictures = static () => (true, false);
        hand.Run(0.3);
        Assert.That(w.Frame, Is.EqualTo(ChangeJobWindow.First), "the pictures are on their way");
        hand.Run(2);
        Assert.That(w.Frame, Is.EqualTo(ChangeJobWindow.Rest), "it does not wait for ever");
        (_, hand, _) = Open(false, 100);
        w = (ChangeJobWindow)hand.Pc;
        hand.Run(0.6);
        Assert.That(w.Frame, Is.InRange(20, 45), "sixty frames a second");
    }

    [GameData, Test]
    public void TheOtherFormShowsTheSame([Values] bool phone)
    {
        var (c, hand, begun) = Open(phone, 300);
        var (name, skills) = (c.Native.Name, c.Native.Skills);
        hand.Switch(!phone);
        Assert.That(c.Native.Name, Is.EqualTo(name));
        Assert.That(c.Native.Skills, Is.EqualTo(skills));
        Press(hand, !phone);
        Assert.That(begun, Has.Count.EqualTo(1));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([Values(1, 1.5)] double text)
    {
        var fitted = new HashSet<(PhoneScreen, double)>();
        foreach (var screen in new PhoneScreen[] { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(2400, 1080, 512, Left: 145), new(1280, 720, 267, Left: 60) })
            foreach (int job in Jobs)
            {
                var (c, hand, _) = Open(true, job, screen, text);
                hand.PartsFit($"{screen} {job}");
                c.SetData(job);
                hand.PartsFit($"{screen} {job} again");
                var lines = hand.Page.Areas.First(a => a.Name == "skills").List;
                Assert.That(lines.Content, Is.EqualTo(lines.Parts.Max(p => p.Box.Bottom)), "it ends with its last card");
                foreach (var (a, b) in lines.Parts.Zip(lines.Parts.Skip(1)))
                    if (a.Kind == PhoneKind.Text && b.Kind == PhoneKind.Text && a.Name.Split(' ')[0] == b.Name.Split(' ')[0])
                        Assert.That(b.Box.Y - a.Box.Y, Is.EqualTo(Math.Max(hand.Page.M.S(60), hand.Page.M.Text(60))), $"{screen} {job}: the lines over a group stand as close as on any page");
                if (lines.Content <= lines.View.H) { fitted.Add((screen, text)); continue; }
                int gap = lines.Row - lines.Parts.First(p => p.Kind != PhoneKind.Text).Box.H;
                Assert.That((lines.View.H + gap) % lines.Row, Is.Zero);
                foreach (var p in lines.Parts)
                {
                    Assert.That((p.Box.Y / lines.Row, p.Name), Is.EqualTo(((p.Box.Bottom + gap - 1) / lines.Row, p.Name)), "a line or a card over two rows is cut where the list rests");
                    if (p.Kind != PhoneKind.Text) Assert.That((p.Box.Y % lines.Row, p.Name), Is.EqualTo((0, p.Name)), "and so is a card that begins inside one");
                }
            }
        TestContext.Out.WriteLine("no list to move on " + string.Join(", ", fitted));
        if (text == 1) Assert.That(fitted, Has.Count.GreaterThanOrEqualTo(3), "a phone shows both groups at once");
    }

    [GameData, Test]
    public void ASkillsSheetGoesBeforeThePage()
    {
        var (c, hand, begun) = Open(true, 100);
        hand.Tap("skill 5");
        Assert.That(hand.Page.PopupName, Is.Not.Null);
        Assert.That(c.EscapeKey(), Is.True);
        hand.Run(0.5);
        Assert.That((hand.Page.PopupName, c.IsClosed), Is.EqualTo(((string)null, false)), "Back is the sheet's");
        c.EscapeKey();
        Assert.That(c.IsClosed, Is.True, "and then the page's");
        Assert.That(begun, Is.Empty);
    }
}

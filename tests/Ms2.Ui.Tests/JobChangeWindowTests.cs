using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The preview of a job as the engine draws it for a mouse and as a phone's page (needs MS2_DATA).</summary>
[DataFixture]
public class JobChangeWindowTests
{
    static (JobChangeDialogController C, ProgressHand Hand) Open(bool phone, int job, PhoneScreen? screen = null, double text = 1)
    {
        var model = ProgressData.Of.Model(50);
        var t = model.Tables;
        var c = new JobChangeDialogController
        {
            Job = job, Table = t.JobPreviews, SkillData = id => t.Skills.GetSkillData(id), SkillName = t.SkillName, Common = t.Common, LowerCutGlobalY = static () => 760,
        };
        return (c, new(c, model, phone, () => { var h = new JobChangeWindowHost(c); return (h, h.Window); },
            kit => { var page = new PhoneJobChangeWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text));
    }

    static int[] Jobs => ProgressData.Of.Tables.JobPreviews.DescriptionJobs.Intersect(ProgressData.Of.Tables.JobPreviews.PreviewJobs).OrderBy(j => j).ToArray();

    [GameData, Test]
    public void APageThatHasJustComeTakesNoPress()
    {
        var (c, hand) = Open(true, Jobs[0]);
        hand.Close();
        hand.Waits = 0;
        hand.Reopen(true);
        c.Native.TipOfSkill = static _ => new Dictionary<string, object>();
        hand.Tap("skill 0");
        Assert.That(hand.Page.Popup.Hidden, Is.True, "the finger was on the talk");
        hand.Run(0.4);
        hand.Tap("skill 0");
        Assert.That(hand.Page.Popup.Hidden, Is.False);
    }

    [GameData, Test]
    public void EveryJobShowsItsTextsFilmAndSkills([Values] bool phone)
    {
        var tables = ProgressData.Of.Tables;
        foreach (int job in Jobs)
        {
            var (c, hand) = Open(phone, job);
            var (v, row) = (c.Native, tables.JobPreviews.Preview(job));
            Assert.That((v.Job, v.Difficulty), Is.EqualTo((job, row.Difficulty)), $"{job}");
            Assert.That(v.Film, Is.EqualTo(JobChangeView.FilmPath + job + ".usm"));
            Assert.That(new[] { v.Main, v.Sub, v.Specific, v.History }, Has.None.Empty, $"{job}");
            Assert.That(v.Skills.Select(s => s.Id), Is.EqualTo(row.Skills.Take(JobChangeWindow.Places).Select(s => (uint)s)), $"{job}");
            Assert.That(v.Skills.All(s => s.Name != "" && s.Icon != ""), Is.True, $"{job}");
            if (phone) Assert.That(hand.Page.Areas.First(a => a.Name == "job").Parts.Select(p => p.Name), Is.SupersetOf(new[] { "job icon", "shape", "stars" }), $"{job}");
            if (phone) for (int i = 0; i < v.Skills.Count; i++) Assert.That(hand.Has("skill " + v.Skills[i].Place), Is.True, $"{job} skill {i}");
            else Assert.That(Enumerable.Range(0, hand.Pc.Places.Count).Count(i => hand.Pc.Places[i].Part == (int)JobChangeSpot.Skill), Is.EqualTo(v.Skills.Count), $"{job}");
            Assert.That(hand.Errors, Is.Empty);
        }
    }

    [GameData, Test]
    public void AnotherJobAndTheOtherFormShowWhatIsMeant([Values] bool phone)
    {
        var jobs = Jobs;
        var (c, hand) = Open(phone, jobs[0]);
        c.Job = jobs[1];
        c.ShowDescription(jobs[1]);
        c.ShowPreview(jobs[1]);
        Assert.That((c.Native.Job, c.Native.Film), Is.EqualTo((jobs[1], JobChangeView.FilmPath + jobs[1] + ".usm")));
        var skills = c.Native.Skills;
        hand.Switch(!phone);
        Assert.That((c.Native.Job, c.Native.Film), Is.EqualTo((jobs[1], JobChangeView.FilmPath + jobs[1] + ".usm")));
        Assert.That(c.Native.Skills, Is.EqualTo(skills));
    }

    [GameData, Test]
    public void ItStandsOnTheTalksLowerPart()
    {
        var (c, hand) = Open(false, Jobs[0]);
        var (x, y) = hand.PcHost.Entity.LocalToGlobal(0, 0);
        Assert.That(x, Is.EqualTo((1920 - JobChangeWindow.Wide) / 2).Within(1));
        Assert.That(y + JobChangeWindow.High, Is.LessThanOrEqualTo(761).And.GreaterThan(500));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([Values(1, 1.5)] double text)
    {
        foreach (var screen in new PhoneScreen[] { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60) })
            foreach (int job in Jobs)
                Open(true, job, screen, text).Hand.PartsFit($"{screen} {job}");
    }

    [GameData, Test]
    public void AnotherJobLeavesNothingOfTheLast()
    {
        var (c, hand) = Open(true, Jobs[0]);
        hand.PartsFit("first");
        foreach (int job in Jobs.Append(Jobs[0]))
        {
            c.Job = job;
            c.ShowDescription(job);
            c.ShowPreview(job);
            hand.PartsFit($"{job}");
            Assert.That(hand.Page.Areas.First(a => a.Name == "job").List.Parts.Select(p => (p.Name, p.Box.Y)), Is.Unique, $"{job}: a line lies over another");
        }
    }

    [GameData, Test]
    public void ASkillsSheetGoesBeforeThePage()
    {
        var (c, hand) = Open(true, Jobs[0]);
        c.Native.TipOfSkill = static _ => new Dictionary<string, object>();
        hand.Tap("skill 0");
        Assert.That(hand.Page.PopupName, Is.Not.Null);
        Assert.That(c.EscapeKey(), Is.True, "Back is the sheet's");
        hand.Run(0.5);
        Assert.That(hand.Page.PopupName, Is.Null);
        Assert.That(c.EscapeKey(), Is.False, "and then the talk's");
    }
}

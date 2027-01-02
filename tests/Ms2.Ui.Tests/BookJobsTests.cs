using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public class BookJobsTests
{
    [Test]
    [GameData]
    public void ABookIsReadOnceHoweverOftenItIsAsked()
    {
        var model = new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en"));
        var skills = model.Tables.Skills;
        SkillBook Book(int changed) => new()
        {
            Rank = 0, JobGroup = 10,
            Skills = skills.Jobs.GetJobData(10).Skills.Select((s, i) => new BookSkill((int)s.SkillId, 1, i < changed, true, false)).ToList(),
        };
        var kept = new BookJobs();
        var book = Book(0);
        var jobs = kept.Of(model, book);
        Assert.That((jobs.JobGroupId, jobs.ChangedMainSkills()), Is.EqualTo((10, 0)));
        Assert.That(jobs.GetSkills(false, false), Is.Not.Empty);
        Assert.That(kept.Of(model, book), Is.SameAs(jobs));
        Assert.That(Alloc.Least(() => kept.Of(model, book)), Is.Zero);
        var next = kept.Of(model, Book(1000));       // the next packet's book is read, also with the same skills in it
        Assert.That(next.ChangedMainSkills(), Is.Positive);
        Assert.That(jobs.ChangedMainSkills(), Is.Zero, "the one read before is left alone");
        var none = kept.Of(model, null);
        Assert.That((none.JobGroupId, none.SubJob, none.ChangedMainSkills()), Is.EqualTo((0, 0, 0)), "no book");
        Assert.That(kept.Of(model, null), Is.SameAs(none));
    }
}

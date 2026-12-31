using Ms2.Audio;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>The sound project keeps equal arrays and wave names once and finds an event without making anything.</summary>
[DataFixture]
[NonParallelizable]
public class FevMemoryTests
{
    static readonly PerDataSet<FevProject> projects = new();

    static FevProject Data
    {
        get
        {
            string fev = Path.Combine(DataSets.Dir(), "Sound", "MS2Sound.fev");
            if (!File.Exists(fev)) Assert.Ignore($"no Sound/MS2Sound.fev under {DataSets.Var}");
            return projects.Value ??= FevProject.Load(fev);
        }
    }

    [Test]
    [GameData]
    public void OneArrayStandsForEveryEventThatHasTheSame()
    {
        var plain = Data.AllEvents.Where(e => e.DefLoops.Length == 1).ToArray();
        Assert.That(plain, Has.Length.GreaterThan(1000));
        Assert.That(plain.Select(e => e.DefLoops).Distinct(ReferenceEqualityComparer.Instance).Count(), Is.LessThanOrEqualTo(2), "one that loops, one that does not");
        var anywhere = plain.Select(e => e.DefStartDistances).Where(s => float.IsNegativeInfinity(s[0].From) && float.IsPositiveInfinity(s[0].To));
        Assert.That(anywhere.Distinct(ReferenceEqualityComparer.Instance).Count(), Is.EqualTo(1));
    }

    [Test]
    [GameData]
    public void EveryEventIsFoundByItsGroupAndName()
    {
        var project = Data;
        int shared = 0;
        foreach (var e in project.AllEvents)
        {
            Assert.That(project.FindEvent(e.Name, e.Group), Is.SameAs(e), $"{e.Group}/{e.Name}");
            var named = project.EventsNamed(e.Name);
            Assert.That(named, Does.Contain(e));
            if (named.Count > 1) shared++;
        }
        Assert.That(shared, Is.GreaterThan(0), "names that several groups have");
    }

    [Test]
    [GameData]
    public void FindingAnEventMakesNothing()
    {
        var project = Data;
        var e = project.AllEvents[project.AllEvents.Count / 2];
        project.FindEvent(e.Name, e.Group);
        Assert.That(AllocatedBytes.LeastOf(3, () => { for (int i = 0; i < 1000; i++) project.FindEvent(e.Name, e.Group); }), Is.LessThan(1000));
    }
}

using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>What the player is told to wait for after a settings import (<see cref="SettingsWaits"/>).</summary>
[TestFixture]
public class SettingsWaitsTests
{
    static SettingsWait Changed(string key, bool usable = true)
    {
        var running = SettingsWaits.Snapshot(_ => false, _ => 0);
        return SettingsWaits.OfOptions(running, k => k == key, k => k == key ? 1 : 0, _ => usable);
    }

    [Test]
    public void EveryOptionThatAppliesLaterIsReported()
    {
        int later = 0;
        var rows = ExperimentalOptionPage.Options.Select(o => (o.Key, o.Applies)).Concat(ExperimentalOptionPage.IntOptions.Select(o => (o.Key, o.Applies)));
        foreach (var o in rows)
        {
            var expected = o.Applies switch
            {
                ExperimentalOptionPage.OptionApplies.Restart => SettingsWait.Restart,
                ExperimentalOptionPage.OptionApplies.NextMap => SettingsWait.NextMap,
                _ => SettingsWait.None,
            };
            if (expected != SettingsWait.None) later++;
            Assert.That(Changed(o.Key), Is.EqualTo(expected), o.Key);
        }
        Assert.That(later, Is.GreaterThan(0));
    }

    [Test]
    public void AnUnchangedOrUnusableOptionIsNotReported()
    {
        var running = SettingsWaits.Snapshot(_ => true, _ => 1);
        Assert.That(SettingsWaits.OfOptions(running, _ => true, _ => 1, _ => true), Is.EqualTo(SettingsWait.None));
        Assert.That(Changed("path_tracing", usable: false), Is.EqualTo(SettingsWait.None));
    }

    [Test]
    public void EachWaitHasItsOwnLine()
    {
        Assert.That(SettingsWaits.Text(SettingsWait.None), Is.Empty);
        var one = new[] { SettingsWait.NextMap, SettingsWait.NextScene, SettingsWait.NextEntry, SettingsWait.Restart }.Select(SettingsWaits.Text).ToArray();
        Assert.That(one, Is.All.Not.Empty);
        Assert.That(one, Is.Unique);
        Assert.That(SettingsWaits.Text(SettingsWait.NextMap | SettingsWait.NextScene | SettingsWait.NextEntry | SettingsWait.Restart).Split('\n'), Is.EqualTo(one));
    }
}

using Ms2.Formats.Options;
using NUnit.Framework;
using static Ms2.Formats.Options.DrawTablesChoice;

namespace Ms2.Ui.Tests;

/// <summary>Which runs draw characters from the shared tables (<see cref="DrawTablesChoice"/>), and when (<see cref="CrowdSwitch"/>).</summary>
public class DrawTablesChoiceTests
{
    [TestCase(Mode.Crowds, false, true, Mode.Crowds, "on from 40 players in view")]
    [TestCase(Mode.Always, false, true, Mode.Always, "always on")]
    [TestCase(Mode.Off, false, true, Mode.Off, "off in the settings")]
    [TestCase(Mode.Crowds, true, true, Mode.Off, "off on phones and tablets")]
    [TestCase(Mode.Always, true, true, Mode.Off, "off on phones and tablets")]
    [TestCase(Mode.Crowds, false, false, Mode.Off, "off, not supported by this graphics device")]
    public void Tables_are_for_desktops_whose_card_can(Mode wanted, bool mobile, bool device, Mode mode, string why) =>
        Assert.That(Decide(wanted, mobile, device), Is.EqualTo((mode, why)));

    [TestCase("0", Mode.Off)]
    [TestCase("1", Mode.Always)]
    [TestCase("2", Mode.Crowds)]
    [TestCase("", null)]
    [TestCase(null, null)]
    public void The_variable_names_the_mode(string text, Mode? mode) => Assert.That(FromText(text), Is.EqualTo(mode));

    [Test]
    public void A_crowd_turns_the_tables_on_at_once_and_a_gap_keeps_them()
    {
        var s = new CrowdSwitch();
        Assert.That(s.Step(CrowdSwitch.From - 1, 60), Is.False);
        Assert.That(s.Step(CrowdSwitch.From, 0), Is.True);
        Assert.That(s.Step(CrowdSwitch.Until, 60), Is.True, "between the two counts nothing changes");
    }

    [Test]
    public void They_go_off_only_when_the_crowd_stays_small()
    {
        var s = new CrowdSwitch();
        s.Step(CrowdSwitch.From, 0);
        Assert.That(s.Step(0, CrowdSwitch.Calm - 1), Is.True);
        Assert.That(s.Step(CrowdSwitch.Until, 0.25), Is.True, "the camera turned back: the time starts over");
        Assert.That(s.Step(0, CrowdSwitch.Calm - 1), Is.True);
        Assert.That(s.Step(0, 1), Is.False);
        Assert.That(s.Step(CrowdSwitch.From - 1, 1), Is.False);
    }
}

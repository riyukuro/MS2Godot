using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Which runs draw characters from the shared tables (<see cref="DrawTablesChoice"/>).</summary>
public class DrawTablesChoiceTests
{
    [TestCase(true, false, true, true, "on")]
    [TestCase(false, false, true, false, "off in the settings")]
    [TestCase(true, true, true, false, "off on phones and tablets")]
    [TestCase(true, false, false, false, "off, not supported by this graphics device")]
    public void Tables_are_for_desktops_whose_card_can(bool wanted, bool mobile, bool device, bool on, string why) =>
        Assert.That(DrawTablesChoice.Decide(wanted, mobile, device), Is.EqualTo((on, why)));
}

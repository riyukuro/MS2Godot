using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The game menu's home button: UpdateContractAndHomeMenu's SetMenuEnable(0x16) (uigamemenudialog.cpp:1158-1175) from the
/// field's homeReturnable, or enabled in the home of another account (needs MS2_DATA).</summary>
public partial class GameMenuTests
{
    static string HomeTip(GameMenuController c) => (string)c.GetTooltip(new object[] { "home" })["text"];

    [Test]
    [GameData]
    public void TheHomeButtonIsDisabledWhereTheFieldIsNotHomeReturnable()
    {
        var (h, c) = Load(NewModel());
        var def = c.Table.FindByName("home");
        Assert.That(def, Is.Not.Null);
        c.HomeReturnShown = () => true;
        c.MarkDirty(); c.Update();
        string on = HomeTip(c);
        c.HomeReturnShown = () => false;
        c.MarkDirty(); c.Update();
        string off = HomeTip(c);
        Assert.That(off, Is.Not.EqualTo(on), "the disabled button's tooltip is s_returnhome_disable");
    }

    [TestCase(false, false, 5L, 7L, true, true)]
    [TestCase(false, false, 5L, 7L, false, false)]
    [TestCase(true, false, 5L, 7L, false, true)]    // another account's home: shown whatever the field says
    [TestCase(true, false, 7L, 7L, false, false)]   // the own home: the field's value
    [TestCase(true, true, 5L, 7L, false, false)]    // f330 == 1
    [TestCase(true, true, 5L, 7L, true, true)]
    public void TheHomeButtonStateFollowsTheHomeMapAndTheOwner(bool fieldIsHome, bool f330IsOne, long owner, long own, bool returnable, bool shown)
        => Assert.That(HomeOptionRows.HomeReturnShown(fieldIsHome, f330IsOne, owner, own, returnable), Is.EqualTo(shown));
}

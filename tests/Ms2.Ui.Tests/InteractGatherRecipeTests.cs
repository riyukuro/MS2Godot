using System.Collections.Generic;
using System.Xml.Linq;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CInteractGatheringObject::vfunc_7's recipe part (interactobject.cpp:1521-1530) through
/// <see cref="MasteryRecipeTable.CanGather"/>.</summary>
public class InteractGatherRecipeTests
{
    static MasteryRecipeTable Table() => new(XDocument.Parse(
        "<ms2receipe>" +
        "<receipe id='10000001' masteryType='10' requireMastery='0'/>" +
        "<receipe id='10000002' masteryType='10' requireMastery='500'/>" +
        "<receipe id='10000003' masteryType='10' requireMastery='0' requireQuest='100,200'/>" +
        "</ms2receipe>"));

    [Test]
    public void AGatheringRecipeNeedsItsMasteryAndOneOfItsQuests()
    {
        var t = Table();
        var exp = new Dictionary<int, uint>();
        var active = new HashSet<uint>();
        uint Mastery(int type) => exp.GetValueOrDefault(type);
        bool Active(uint q) => active.Contains(q);

        Assert.That(t.CanGather(10000001, Mastery, Active), Is.True, "no requirement");
        Assert.That(t.CanGather(99999999, Mastery, Active), Is.False, "a recipe the table does not hold refuses");
        Assert.That(t.CanGather(10000002, Mastery, Active), Is.False, "the mastery exp is below requireMastery");
        exp[10] = 499;
        Assert.That(t.CanGather(10000002, Mastery, Active), Is.False);
        exp[10] = 500;
        Assert.That(t.CanGather(10000002, Mastery, Active), Is.True, "the exp reaches requireMastery");
        Assert.That(t.CanGather(10000003, Mastery, Active), Is.False, "no required quest is in progress");
        active.Add(200);
        Assert.That(t.CanGather(10000003, Mastery, Active), Is.True, "one of the required quests is in progress");
    }
}

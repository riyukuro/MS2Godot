using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The ShutdownSkillItem / ShutdownFunctionItem game events (GameEventManagerCli Add, Remove, Update, Clear) as the item
/// shutdown the cast check reads (mypc.cpp:2499-2511).</summary>
[DataFixture]
[NonParallelizable]   // walks every item of GameTables.Shared, whose lazy per-item rows (ItemDataTable) are not safe across threads
public class ShutdownItemsTests
{
    static GameEventMessage Events(byte kind, params ShutdownItemEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { ShutdownItemEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void AnItemIsShutDownWhileAnyEventListsIt()
    {
        var s = new ShutdownItems();
        s.Apply(Events(0, new ShutdownItemEvent(1, true, new[] { 10, 11, 10 }), new ShutdownItemEvent(2, false, new[] { 10 })));
        Assert.That((s.IsSkillShutdown(10), s.IsSkillShutdown(11), s.IsFunctionShutdown(10), s.IsFunctionShutdown(11)), Is.EqualTo((true, true, true, false)),
            "the two kinds are separate lists");
        s.Apply(Events(1, new ShutdownItemEvent(3, true, new[] { 10 })));
        s.Apply(Events(1, new ShutdownItemEvent(3, true, new[] { 12 })));
        Assert.That(s.IsSkillShutdown(12), Is.False, "an id already held is not started again");
        s.Apply(Removed(1));
        Assert.That((s.IsSkillShutdown(10), s.IsSkillShutdown(11)), Is.EqualTo((true, false)), "event 3 still lists 10; a repeated id counts once per event");
        s.Apply(Removed(3, 99));
        Assert.That(s.IsSkillShutdown(10), Is.False);
        Assert.That(s.IsFunctionShutdown(10), Is.True, "the function list is its own");
        s.Apply(Events(3, new ShutdownItemEvent(2, false, new[] { 20 })));
        Assert.That((s.IsFunctionShutdown(10), s.IsFunctionShutdown(20)), Is.EqualTo((false, true)), "an update: the old event ends, the new one starts");
        s.Clear();
        Assert.That(s.IsFunctionShutdown(20), Is.False);
        s.Apply(Events(1, new ShutdownItemEvent(2, false, new[] { 20 })));
        Assert.That(s.IsFunctionShutdown(20), Is.True, "cleared ids start again");
    }

    /// <summary>Every item with a skill in the data: the cast of its skill refuses with 0x2f7 once an event lists the item,
    /// and goes (as far as this check reaches) before and after the event ends.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void AnEventListingAnItemRefusesTheCastOfItsSkill(string variable)
    {
        var packs = TestData.Packs(RcGap.Data(variable));
        var tables = GameTables.Shared(packs, "en");
        var s = new ShutdownItems();
        int items = 0, refused = 0, wrong = 0;
        string first = null;
        foreach (int id in ItemFunctionSweepTests.ItemIds(packs))
        {
            if (tables.Items.Get(id) is not { SkillId: > 0 } item) continue;
            if (tables.Skills.Skills.GetSkillLevelData((uint)item.SkillId, 1) is not { } level) continue;
            var skill = tables.Skills.Skills.GetSkillData((uint)item.SkillId);
            if (skill == null) continue;
            items++;
            var rec = new CastRecord { Skill = skill, Level = level, ItemUid = 4242 };
            // the earlier refusals (main type 4's held item, an emotion not learned) are met, so only the shutdown can refuse
            var w = new UseCheckWorld { ItemIdOfUid = _ => id, SkillItemShutdown = s.IsSkillShutdown, HasHeldItem = true, HeldItemSkill = item.SkillId, EmotionLearned = (_, _) => true };
            s.Clear();
            var before = SkillUseCheck.Check(rec, w, out _);
            s.Apply(Events(1, new ShutdownItemEvent(1, true, new[] { id })));
            var during = SkillUseCheck.Check(rec, w, out _);
            s.Apply(Removed(1));
            var after = SkillUseCheck.Check(rec, w, out _);
            if (during == SkillUseCheck.Result.ShutdownRefused) refused++;
            if (before == SkillUseCheck.Result.ShutdownRefused || during != SkillUseCheck.Result.ShutdownRefused || after == SkillUseCheck.Result.ShutdownRefused)
            { wrong++; first ??= $"item {id} skill {item.SkillId}: {before} / {during} / {after}"; }
        }
        TestContext.Out.WriteLine($"{variable}: item skills {items}, refused while listed {refused}");
        Assert.That(first, Is.Null);
        Assert.That(items, Is.GreaterThan(0));
    }
}

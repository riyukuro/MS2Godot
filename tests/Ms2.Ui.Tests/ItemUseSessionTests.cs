using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GetItemRequirementError (inventory.cpp:1590) reads the own player's PC bang grade (FUN_141658f30), PC::IsVip (pc.cpp:2209) and
/// WeddingManager::IsInProgress: <see cref="ItemUse.FeedPlayerStates"/> hands them over, so a PC bang, VIP or wedding item is usable
/// once the player has the state and refused (6 / 7) while it has not.
/// </summary>
[DataFixture]
public class ItemUseSessionTests
{
    static readonly PerDataSet<(GameTables Tables, List<ItemData> All)> sets = new();

    static (GameTables Tables, List<ItemData> All) Set()
    {
        if (sets.Value.Tables == null)
        {
            var packs = TestData.Packs(DataSets.Dir());
            var tables = GameTables.Shared(packs, "en");
            sets.Value = (tables, ItemSweep.All(packs, tables.Items));
        }
        return sets.Value;
    }

    static ItemUse Use(Func<int> grade, Func<long> premium, Func<bool> wedding, long now = 1000)
    {
        var use = new ItemUse { Player = new PlayerState { Gender = 2, JobGroup = 1, Level = 99 }, ServerTime = () => now };
        use.FeedPlayerStates(grade, premium, wedding);
        return use;
    }

    [Test]
    public void TheStatesAreReadOnEveryCheck()
    {
        int grade = 0; long premium = 0; bool wedding = false;
        var use = Use(() => grade, () => premium, () => wedding);
        Assert.That((use.InPcBang, use.IsVip, use.WeddingInProgress), Is.EqualTo((false, false, false)));
        grade = 1; premium = 1001; wedding = true;
        Assert.That((use.InPcBang, use.IsVip, use.WeddingInProgress), Is.EqualTo((true, true, true)), "a premium time ahead of the server time is VIP");
        premium = 1000;
        Assert.That(use.IsVip, Is.False, "IsVip needs the premium time ahead of the server time (pc.cpp:2209), not equal");
    }

    [Test]
    [GameData]
    public void EveryPcBangVipAndWeddingItemIsUsableOnlyWithItsState()
    {
        var (_, all) = Set();
        int bang = 0, vip = 0, wedding = 0, noPlayer = 0;
        var without = Use(() => 0, () => 0, () => false);
        var with = Use(() => 1, () => 5000, () => true);
        foreach (var item in all)
        {
            if (!item.PCBang && !item.Vip && !item.Wedding) continue;
            if (item.PCBang) bang++;
            if (item.Vip) vip++;
            if (item.Wedding) wedding++;
            // a player that passes the item's gender, job and level checks, so only its own gate is read
            int gender = item.GenderLimit == 2 ? 0 : item.GenderLimit;
            int job = new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 1 }.FirstOrDefault(j => item.IsJobAllowed(j));
            if (job == 0) { noPlayer++; continue; }
            foreach (var u in new[] { without, with }) u.Player = new PlayerState { Gender = gender, JobGroup = job, Level = Math.Max(item.LevelLimit, 1) };
            Assert.That(without.RequirementError(item, 0), Is.EqualTo(item.PCBang ? 6 : 7), $"item {item.Id} without the state");
            Assert.That(with.RequirementError(item, 0), Is.EqualTo(0), $"item {item.Id} with the state");
        }
        TestContext.WriteLine($"items {all.Count}: PC bang {bang}, VIP {vip}, wedding {wedding}; no job passes its limits: {noPlayer}");
        Assert.That(bang + vip + wedding, Is.GreaterThan(0));
        Assert.That(noPlayer, Is.LessThan((bang + vip + wedding) / 10 + 1));
    }
}

using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole lists behind <see cref="DamageCasterGateTests"/>: every npc row with attackDamage (NpcDataCli m_bAttackDamage,
/// npcdatacli.cpp:182) and every row with a hittable corpse goes through the show test, in each data set.
/// </summary>
[DataFixture]
public class DamageCasterGateDataTests
{
    const int Self = 1, Mob = 100;

    [Test, GameData]
    public void EveryAttackDamageRowShowsOnlyAsAFriendlyCaster()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = NpcTable.For(packs, null);
        var actors = DamageActors.ForNpcs(table.Find, _ => false, _ => 0);
        var off = new GameOption.Battle { GiveDamage = 0, TakeDamage = 0, DisplayMyTakeRecovery = false, DisplayMyGiveRecovery = false, DisplayPartyRecovery = false };
        int rows = 0, friendly = 0, hostile = 0, wrong = 0;
        foreach (var r in table.Rows)
        {
            if (!r.AttackDamage) continue;
            rows++;
            bool shows = DamageNumbers.Shows(off, 0, Mob, r.Id, Self, _ => 0, actors);
            if (r.Friendly > 0) { friendly++; if (!shows) wrong++; }
            else { hostile++; if (shows) wrong++; }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {table.Count} npc rows, {rows} with attackDamage ({friendly} friendly show, {hostile} hostile do not), {wrong} wrong");
        Assert.That(wrong, Is.EqualTo(0));
        Assert.That(rows, Is.GreaterThan(0), "the data has attackDamage rows");
    }

    [Test, GameData]
    public void EveryHittableCorpseRowShowsNothingDeadAndShowsAlive()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = NpcTable.For(packs, null);
        bool dead = true;
        var actors = DamageActors.ForNpcs(table.Find, _ => dead, _ => 0);
        var all = new GameOption.Battle();
        int rows = 0, wrong = 0, otherRows = 0;
        foreach (var r in table.Rows)
        {
            dead = true;
            bool d = DamageNumbers.Shows(all, 0, r.Id, Self, Self, _ => 0, actors);
            dead = false;
            bool a = DamageNumbers.Shows(all, 0, r.Id, Self, Self, _ => 0, actors);
            if (r.CorpseHitAble) { rows++; if (d || !a) wrong++; }
            else { otherRows++; if (!a || !d) wrong++; }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {rows} rows with a hittable corpse hide dead and show alive; {otherRows} other rows show dead and alive; {wrong} wrong");
        Assert.That(wrong, Is.EqualTo(0));
        Assert.That(rows, Is.GreaterThan(0), "the data has hitAble corpse rows");
    }
}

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
        var actors = DamageActors.ForNpcs(table.Find, _ => false, _ => -1);   // no pets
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
        var actors = DamageActors.ForNpcs(table.Find, _ => dead, _ => -1);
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

    [Test, GameData]
    public void EveryTamingSkillMissesOnlyWhereItsAttackHasNoDamage()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        int skills = 0, attacks = 0, misses = 0, wrong = 0;
        var into = new List<int>();
        foreach (var s in tables.Skills.Skills.Values)
        {
            if (s.MainType != 0x12) continue;
            skills++;
            for (short level = 1; level <= s.MaxLevelRaw; level++)
            {
                var attack = tables.SkillDamage.Get((int)s.Id, level, 0, 0);
                if (attack == null) continue;
                attacks++;
                var d = new Ms2.Net.Packets.SkillDamage { Mode = 1, OwnerId = 7, SkillId = (int)s.Id, Level = level };
                d.Targets.Add(new Ms2.Net.Packets.HitTarget(5, new[] { new Ms2.Net.Packets.Hit(2, 0), new Ms2.Net.Packets.Hit(0, 9) }, default, default));
                into.Clear();
                DamageNumbers.TamingMisses(d, tables.SkillDamage, id => tables.Skills.GetSkillData((uint)id)?.MainType ?? 0, _ => true, into);
                int want = attack.HasDamage ? 0 : 1;
                misses += into.Count;
                if (into.Count != want) wrong++;
            }
        }
        var key = Ms2.Ui.FeatureElements.Constants(packs).String(DamageNumbers.TamingMissKey, DamageNumbers.TamingMissDefault);
        TestContext.Progress.WriteLine($"{DataSets.Var}: {skills} main type 0x12 skills, {attacks} level attacks, {misses} miss effects of {key}, {wrong} wrong");
        Assert.That(wrong, Is.EqualTo(0));
        Assert.That(key, Is.Not.Empty);
    }
}

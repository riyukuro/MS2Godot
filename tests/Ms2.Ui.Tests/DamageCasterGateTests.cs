using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UIDamageText's show test with the field's pets and npcs (FUN_141913bd0 @0x141913bd0, uidamagetext.cpp:609-680; the
/// Spawn's bMySummon, :339-342): a pet caster stands for its owner, a friendly npc whose data has attackDamage shows whatever the
/// options say, a dead npc whose corpse is hittable gets none (CNpc::vfunc_111 @0x141090620), a dot needs its attacker in the field.
/// </summary>
public class DamageCasterGateTests
{
    const int Self = 1, Party = 20, Other = 30, Mob = 100, Pet = 900, OthersPet = 901, FriendNpc = 700, PlainFriend = 701, Corpse = 800;

    static int PcOf(int id) => id == Party ? 2 : id == Other ? 4 : 0;

    static NpcRow Row(int id, int friendly, bool attackDamage = false, bool corpse = false) =>
        new() { Id = id, Friendly = friendly, AttackDamage = attackDamage, CorpseHitAble = corpse };

    static DamageActors Actors(bool corpseDead = true)
    {
        var rows = new Dictionary<int, NpcRow>
        {
            [FriendNpc] = Row(FriendNpc, 1, attackDamage: true), [PlainFriend] = Row(PlainFriend, 1), [Mob] = Row(Mob, 0),
            [Corpse] = Row(Corpse, 0, corpse: true), [Pet] = Row(Pet, 1, attackDamage: true),
        };
        return DamageActors.ForNpcs(id => rows.GetValueOrDefault(id), id => corpseDead && id == Corpse,
            id => id == Pet ? Self : id == OthersPet ? Other : 0);
    }

    static GameOption.Battle Mine() => new() { GiveDamage = 1, TakeDamage = 1 };

    [Test]
    public void APetCasterStandsForItsOwner()
    {
        var o = Mine();
        Assert.That(DamageNumbers.Shows(o, 0, Mob, Pet, Self, PcOf), Is.False, "old: the pet id has no mask, give is mine only");
        Assert.That(DamageNumbers.Shows(o, 0, Mob, Pet, Self, PcOf, Actors()), Is.True, "the own pet's hit is the owner's");
        Assert.That(DamageNumbers.Shows(o, 0, Mob, OthersPet, Self, PcOf, Actors()), Is.False, "another player's pet is that player's: give is mine only");
        o.GiveDamage = 7;
        Assert.That(DamageNumbers.Shows(o, 0, Mob, OthersPet, Self, PcOf, Actors()), Is.True, "another player's pet shows when give is all");
        o.GiveDamage = 3;
        Assert.That(DamageNumbers.Shows(o, 0, Mob, OthersPet, Self, PcOf, Actors()), Is.False, "give mine+party: another player (4) is not shown");
    }

    [Test]
    public void AFriendlyNpcWithAttackDamageShowsWhateverTheOptionsSay()
    {
        var o = new GameOption.Battle { GiveDamage = 0, TakeDamage = 0, DisplayMyTakeRecovery = false, DisplayMyGiveRecovery = false, DisplayPartyRecovery = false };
        Assert.That(DamageNumbers.Shows(o, 0, Mob, FriendNpc, Self, PcOf), Is.False, "old: nothing asked about the npc");
        Assert.That(DamageNumbers.Shows(o, 0, Mob, FriendNpc, Self, PcOf, Actors()), Is.True);
        Assert.That(DamageNumbers.Shows(o, 6, Self, FriendNpc, Self, PcOf, Actors()), Is.True, "before the recover options");
        Assert.That(DamageNumbers.Shows(o, 0, Mob, PlainFriend, Self, PcOf, Actors()), Is.False, "friendly without attackDamage");
        Assert.That(DamageNumbers.Shows(o, 0, Other, Mob, Self, PcOf, Actors()), Is.False, "attackDamage is not on a hostile npc");
        Assert.That(DamageNumbers.Shows(o, 4, Mob, FriendNpc, Self, PcOf, Actors()), Is.False, "grade 4 never shows");
    }

    [Test]
    public void ADeadNpcWithAHittableCorpseGetsNoNumber()
    {
        var o = new GameOption.Battle();
        Assert.That(DamageNumbers.Shows(o, 0, Corpse, Self, Self, PcOf), Is.True, "old: shown");
        Assert.That(DamageNumbers.Shows(o, 0, Corpse, Self, Self, PcOf, Actors()), Is.False, "dead with hitAble");
        Assert.That(DamageNumbers.Shows(o, 0, Corpse, Self, Self, PcOf, Actors(corpseDead: false)), Is.True, "alive");
        Assert.That(DamageNumbers.Shows(o, 0, Mob, Self, Self, PcOf, Actors()), Is.True, "another npc");
    }

    [Test]
    public void ADotNeedsItsAttackerInTheField()
    {
        var d = new SkillDamage { Mode = 3, OwnerId = 10, TargetId = 31, DotHit = new Hit(1, 50) };
        var list = new List<DamageNumber>();
        DamageNumbers.Records(d, list, id => id == 31, DamageNumbersTests.Damage);
        Assert.That(list, Is.Empty, "the attacker is none: OnDotDamage returns");
        DamageNumbers.Records(d, list, id => id is 10 or 31, DamageNumbersTests.Damage);
        Assert.That(list, Is.EqualTo(new[] { new DamageNumber(31, 50, 1, 10) }));
    }
}

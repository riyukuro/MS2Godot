using System.Numerics;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The movement and skill controls of the own player's additional effects other than the stun: the list's sums
/// (AdditionalCliList::FUN_140972a00, additionalcli_2.cpp:1058-1110) over the enabled, unsuspended effects, and what the own
/// player's move and casts do with them.
/// </summary>
[DataFixture]
public class OwnControlBuffTests
{
    static BuffPacket Add(int key, uint id, byte enabled = 1) =>
        new(BuffPacket.Add, 5, key, 7, 0, new BuffState(0, 1000, id, 1, 1, enabled), 0);
    static BuffPacket Modify(int key, uint id, byte enabled) =>
        new(BuffPacket.Modify, 5, key, 7, BuffPacket.ModifyState, new BuffState(0, 2000, id, 1, 1, enabled), null);

    static AdditionalBuffList List(params AdditionalLevelData[] levels) =>
        new((id, _) => id >= 1 && id <= levels.Length ? levels[id - 1] : null);

    static AdditionalBuffList DataList(string dir)
    {
        var table = GameTables.NewAdditionalTable(TestData.Packs(dir));
        return new AdditionalBuffList(table.GetLevel);
    }

    // ---- confusionMove ----

    [Test]
    public void ConfusionIsSummedFromEnabledUnsuspendedEffects()
    {
        var list = List(new AdditionalLevelData { Level = 1, ConfusionMove = 1 }, new AdditionalLevelData { Level = 1 });
        Assert.That(list.ConfusionMove, Is.False);
        list.Add(Add(10, 2));
        Assert.That(list.ConfusionMove, Is.False, "an effect without confusionMove");
        list.Add(Add(11, 1));
        Assert.That(list.ConfusionMove, Is.True);
        list.Find(11).Suspended = true;
        Assert.That(list.ConfusionMove, Is.False, "a suspended effect (battle riding, additionalcli_2.cpp:1065-1066) is not summed");
        list.Find(11).Suspended = false;
        list.Modify(Modify(11, 1, 0));
        Assert.That(list.ConfusionMove, Is.False, "a disabled effect is not summed");
        list.Modify(Modify(11, 1, 1));
        Assert.That(list.ConfusionMove, Is.True);
        list.Remove(11, 7);
        Assert.That(list.ConfusionMove, Is.False, "the removal");
    }

    [Test]
    public void ConfusionTurnsTheOwnMoveAround()
    {
        var right = new Vector2(1, 0);
        Assert.That(ConfusionMove.Apply(right, false), Is.EqualTo(right));
        Assert.That(ConfusionMove.Apply(right, true), Is.EqualTo(new Vector2(-1, 0)), "a held right key walks left");
        Assert.That(ConfusionMove.Apply(new Vector2(1, 1), true), Is.EqualTo(new Vector2(-1, -1)), "a diagonal");
        Assert.That(ConfusionMove.Apply(Vector2.Zero, true), Is.EqualTo(Vector2.Zero), "no input stays none");
        Assert.That(ConfusionMove.Own(), Is.False, "no own list: not confused (another player's or an npc's list is never asked)");
    }

    [Test]
    public void ConfusedClickMoveGivesUpByTheMirroredPoint()
    {
        // SetClickPoint (mousecontroller.cpp:985-991): m_vDir = pos + (pos - down) on the ground plane
        var player = new Vector2(100, 200);
        var click = new Vector2(400, 200);
        var mirrored = ConfusionMove.MirroredClickPoint(player, click);
        Assert.That(mirrored, Is.EqualTo(new Vector2(-200, 200)));
        Assert.That(ConfusionMove.GiveUpTarget(click, mirrored, false), Is.EqualTo(click));
        Assert.That(ConfusionMove.GiveUpTarget(click, mirrored, true), Is.EqualTo(mirrored),
            "FUN_140ad3040 (mousecontroller.cpp:734): m_vDir while confused");
    }

    /// <summary>50002106 is the recon's confusion row (Motion confusionMove 1) in both data sets.</summary>
    [Test]
    [GameData]
    public void TheConfusionRowConfusesTheList()
    {
        var list = DataList(DataSets.Dir());
        list.Add(Add(1, 50002106));
        Assert.That(list.Find(1)?.LevelData?.ConfusionMove, Is.EqualTo(1));
        Assert.That(list.ConfusionMove, Is.True);
        list.Remove(1, 7);
        Assert.That(list.ConfusionMove, Is.False);
    }

    // ---- noFly ----

    static CastRecord Skill(int mainType)
    {
        var d = SkillData.Load(XElement.Parse($"<skill id=\"{200 + mainType}\"><basic mainType=\"{mainType}\"/><level value=\"1\"/></skill>"),
            (e, name, _) => e.Elements(name).ToList());
        return new CastRecord { Skill = d, Level = d.GetLevelData(1), HasSequence = true, Key = 0x2c };
    }

    [Test]
    public void NoFlyIsSummedAndRefusesOnlyTheGlide()
    {
        var list = List(new AdditionalLevelData { Level = 1, NoFly = 1 });
        var glide = Skill(7);      // action kind 0x1e
        var attack = Skill(0);
        Assert.That(glide.Skill.ActionKind, Is.EqualTo(0x1e));
        SkillUseCheck.Result Use(CastRecord r) => SkillUseCheck.Check(r, new UseCheckWorld { NoFly = list.NoFly }, out _);

        Assert.That(Use(glide), Is.EqualTo(SkillUseCheck.Result.Ok), "no effect");
        list.Add(Add(1, 1));
        Assert.That(list.NoFly, Is.True);
        Assert.That(Use(glide), Is.EqualTo(SkillUseCheck.Result.Refused), "MyPC::FUN_141525580 (mypc.cpp:2472)");
        Assert.That(Use(attack), Is.EqualTo(SkillUseCheck.Result.Ok), "only the glide");
        list.Find(1).Suspended = true;
        Assert.That(list.NoFly, Is.False, "suspended (additionalcli_2.cpp:1065-1066)");
        list.Find(1).Suspended = false;
        list.Remove(1, 7);
        Assert.That(list.NoFly, Is.False);
        Assert.That(Use(glide), Is.EqualTo(SkillUseCheck.Result.Ok), "the removal gives the glide back");
    }

    /// <summary>50001401 is the recon's no-fly row (Motion noFly 1) in both data sets.</summary>
    [Test]
    [GameData]
    public void TheNoFlyRowHoldsTheGlide()
    {
        var list = DataList(DataSets.Dir());
        list.Add(Add(1, 50001401));
        Assert.That(list.Find(1)?.LevelData?.NoFly, Is.EqualTo(1));
        Assert.That(list.NoFly, Is.True);
    }
}

using System.Numerics;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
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
    public void ConfusedCastAimsByTheTurnedInputOnce()
    {
        // FUN_141683900 (unit_141682f80.cpp:426-436): the keys, else m_dir while held, else the click move
        var right = new Vector2(1, 0);
        var heldTurned = new Vector2(-1, -1);    // the held diagonal, taken from the turned input of an up-right release
        var click = new Vector2(0, 1);
        Assert.That(ConfusionMove.AimInput(right, false, Vector2.Zero, click, true), Is.EqualTo(new Vector2(-1, 0)), "the keys, turned");
        Assert.That(ConfusionMove.AimInput(Vector2.Zero, true, heldTurned, click, true), Is.EqualTo(heldTurned),
            "the held diagonal is already the turned one: the move steps it, the cast aims it");
        Assert.That(ConfusionMove.AimInput(Vector2.Zero, false, heldTurned, click, true), Is.EqualTo(new Vector2(0, -1)), "the click move, turned");
        Assert.That(ConfusionMove.AimInput(Vector2.Zero, false, Vector2.Zero, Vector2.Zero, true), Is.EqualTo(Vector2.Zero), "no input");
        Assert.That(ConfusionMove.AimInput(right, true, new Vector2(1, 1), click, false), Is.EqualTo(right), "keys before the hold");
        Assert.That(ConfusionMove.AimInput(Vector2.Zero, true, new Vector2(1, 1), click, false), Is.EqualTo(new Vector2(1, 1)));
        Assert.That(ConfusionMove.AimInput(Vector2.Zero, false, new Vector2(1, 1), click, false), Is.EqualTo(click));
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

    // ---- skillUseDisable / skillUseDisableIDs ----

    static SkillTables Skills(params string[] skills)
    {
        var doc = XDocument.Parse("<ms2>" + string.Concat(skills) + "</ms2>");
        return new SkillTables(JobTable.Empty, new SkillDataTable(() => new[] { doc }, (e, name, _) => e.Elements(name).ToList()));
    }

    static string SkillRow(uint id, int mainType) =>
        $"<skill id=\"{id}\"><basic mainType=\"{mainType}\"><ui icon=\"./icon/{id}.png\"/></basic><level value=\"1\"/></skill>";

    /// <summary>The own quick slot world fed from the own list as the HUD feeds it (QuickSlotWorld): Unk_SsBuffs::FUN_140970bf0
    /// and IsSkillUseDisabled.</summary>
    static SlotWorld World(SkillTables t, AdditionalBuffList list) => new()
    {
        Tables = t, Jobs = new JobSystem(t), Level = 10, Hp = 100, Sp = 100, Ep = 100, Field = new SlotField(),
        BuffSkillMask = list.SkillUseDisableMask, SkillUseDisabled = list.IsSkillUseDisabled,
    };

    [Test]
    public void SilenceRefusesByMainTypeAndById()
    {
        var t = Skills(SkillRow(300, 2), SkillRow(301, 2), SkillRow(500, 5), SkillRow(501, 5));
        var list = List(new AdditionalLevelData { Level = 1, SkillUseDisable = 1u << 2 },
                        new AdditionalLevelData { Level = 1, SkillUseDisableIds = new uint[] { 501 } });
        int Why(uint id) => CastGate.Condition(World(t, list), t.GetSkillData(id), id, 0);

        Assert.That((Why(300), Why(500), Why(501)), Is.EqualTo((0, 0, 0)), "nothing held");
        list.Add(Add(1, 1));
        Assert.That(list.SkillUseDisableMask, Is.EqualTo(1u << 2));
        Assert.That(Why(300), Is.EqualTo(0x1e), "main type 2 under mask 4 (skillslot.cpp:3311-3317)");
        Assert.That(Why(301), Is.EqualTo(0x1e));
        Assert.That(Why(500), Is.EqualTo(0), "main type 5 passes");
        list.Add(Add(2, 2));
        Assert.That((list.IsSkillUseDisabled(501), list.IsSkillUseDisabled(500)), Is.EqualTo((true, false)));
        Assert.That(Why(501), Is.EqualTo(0x1f), "a listed id (skillslot.cpp:3318-3325)");
        Assert.That(Why(500), Is.EqualTo(0));
        // the quick slot greys (SkillSlot::IsDisabled, skillslot.cpp:1370-1380)
        Assert.That(new SkillSlotState(World(t, list), 300, 0, 0).IsDisabled(30), Is.True);

        list.Find(1).Suspended = true;
        Assert.That((list.SkillUseDisableMask, Why(300)), Is.EqualTo((0u, 0)), "suspended (additionalcli_2.cpp:1065-1066)");
        list.Find(1).Suspended = false;
        list.Remove(1, 7);
        list.Remove(2, 7);
        Assert.That((Why(300), Why(501)), Is.EqualTo((0, 0)), "the removal");
    }

    [Test]
    public void SilenceMasksAreOredAndIdSetsJoined()
    {
        var list = List(new AdditionalLevelData { Level = 1, SkillUseDisable = 4, SkillUseDisableIds = new uint[] { 7, 9 } },
                        new AdditionalLevelData { Level = 1, SkillUseDisable = 0x38, SkillUseDisableIds = new uint[] { 8 } });
        list.Add(Add(1, 1));
        list.Add(Add(2, 2));
        Assert.That(list.SkillUseDisableMask, Is.EqualTo(0x3cu), "additionalcli_2.cpp:1086-1088");
        Assert.That(new uint[] { 6, 7, 8, 9, 10 }.Select(list.IsSkillUseDisabled), Is.EqualTo(new[] { false, true, true, true, false }));
    }

    /// <summary>60071071 is the recon's silence row (Motion skillUseDisable 4) and 90000322 a skillUseDisableIDs row, in both data
    /// sets.</summary>
    [Test]
    [GameData]
    public void TheSilenceRowsSilenceTheList()
    {
        var list = DataList(DataSets.Dir());
        list.Add(Add(1, 60071071));
        Assert.That(list.Find(1)?.LevelData?.SkillUseDisable, Is.EqualTo(4u));
        Assert.That(list.SkillUseDisableMask, Is.EqualTo(4u));
        list.Add(Add(2, 90000322));
        var ids = list.Find(2)?.LevelData?.SkillUseDisableIds;
        Assert.That(ids, Is.Not.Null.And.Not.Empty);
        Assert.That(ids.All(list.IsSkillUseDisabled), Is.True);
    }

    // ---- itemSlotDisable ----

    [Test]
    public void TheLastItemSlotDisableIsTheListsAndSlotZeroIsNever()
    {
        var list = List(new AdditionalLevelData { Level = 1, ItemSlotDisable = 3 }, new AdditionalLevelData { Level = 1, ItemSlotDisable = 5 },
                        new AdditionalLevelData { Level = 1 });
        Assert.That((list.ItemSlotDisable, list.IsItemSlotDisabled(0)), Is.EqualTo((0, false)));
        list.Add(Add(1, 1));
        Assert.That((list.IsItemSlotDisabled(3), list.IsItemSlotDisabled(4), list.IsItemSlotDisabled(0)), Is.EqualTo((true, false, false)),
            "IsItemSlotDisabled (additionalcli_2.cpp:439-444)");
        list.Add(Add(2, 3));
        Assert.That(list.ItemSlotDisable, Is.EqualTo(3), "an effect without one keeps the slot");
        list.Add(Add(3, 2));
        Assert.That(list.ItemSlotDisable, Is.EqualTo(5), "the last one with a slot (additionalcli_2.cpp:1105-1106)");
        list.Find(3).Suspended = true;
        Assert.That(list.ItemSlotDisable, Is.EqualTo(3), "suspended");
        list.Remove(1, 7);
        list.Remove(3, 7);
        Assert.That(list.ItemSlotDisable, Is.EqualTo(0));
    }

    [Test]
    public void ADisabledHandRefusesTheWeaponSkill()
    {
        var t = Skills("<skill id=\"100\"><basic mainType=\"1\"><condition><weapon lh=\"0\" rh=\"52\"/></condition></basic><level value=\"1\"/></skill>");
        var list = List(new AdditionalLevelData { Level = 1, ItemSlotDisable = 5 }, new AdditionalLevelData { Level = 1, ItemSlotDisable = 4 });
        SlotWorld W()
        {
            var w = World(t, list);
            w.Weapon = (52, 0);
            w.ItemSlotDisabled = list.IsItemSlotDisabled;
            return w;
        }
        int Why() => CastGate.Condition(W(), t.GetSkillData(100), 100, 0);
        Assert.That(Why(), Is.EqualTo(0));
        list.Add(Add(1, 2));
        Assert.That(Why(), Is.EqualTo(0), "the left hand is not the skill's");
        list.Remove(1, 7);
        list.Add(Add(2, 1));
        Assert.That(Why(), Is.EqualTo(0x1c), "the right hand is disabled (skillslot.cpp:3285)");
    }

    /// <summary>90051242 (the PvP zone's Basic itemSlotDisable 3) and the worn abilities (CEquipment::FUN_1411e76c0,
    /// equipment.cpp:3005): the item in the disabled slot adds nothing.</summary>
    [Test]
    [GameData]
    public void TheDisabledSlotsItemAddsNoAbility()
    {
        var dir = DataSets.Dir();
        var list = DataList(dir);
        list.Add(Add(1, 90051242));
        Assert.That(list.Find(1)?.LevelData?.ItemSlotDisable, Is.EqualTo(3u));
        Assert.That((list.IsItemSlotDisabled(3), list.IsItemSlotDisabled(8)), Is.EqualTo((true, false)));

        var t = GameTables.Shared(TestData.Packs(dir), "en");
        EquipItem E(int id, EquipSlot slot, int key, int value)
        {
            var e = new EquipItem { Id = id, Uid = id, Slot = slot, Rarity = 1 };
            e.Options.Special[0][key] = value;
            return e;
        }
        var robe = E(11400001, EquipSlot.CL, 0x5b, 3);
        var oneHand = E(13100001, EquipSlot.LH, 0x10, 1);
        var record = new PcInfo { Level = 100, Equips = new[] { robe, oneHand } };
        Assert.That(WornEquipment.ItemSlot(t.Items.Get(11400001), EquipSlot.CL, t.ItemModels), Is.EqualTo((int)EquipSlot.CL), "the model's first slot group");
        Assert.That((WornEquipment.ItemSlot(t.Items.Get(13100001), EquipSlot.LH, t.ItemModels), WornEquipment.ItemSlot(t.Items.Get(13100001), EquipSlot.RH, t.ItemModels)),
            Is.EqualTo((4, 5)), "a subtype 0x1f weapon: the hand it is worn in (item.cpp:1280-1281)");
        Assert.That(WornEquipment.Abilities(record, t.Items, t.ItemModels, _ => true, list.IsItemSlotDisabled),
            Is.EqualTo(new Dictionary<int, int> { [0x5b] = 3, [0x10] = 1 }), "slot 3 holds neither");
        var robeOff = List(new AdditionalLevelData { Level = 1, ItemSlotDisable = (uint)EquipSlot.CL });
        robeOff.Add(Add(1, 1));
        Assert.That(WornEquipment.Abilities(record, t.Items, t.ItemModels, _ => true, robeOff.IsItemSlotDisabled),
            Is.EqualTo(new Dictionary<int, int> { [0x10] = 1 }), "the robe's slot disabled");
        var leftOff = List(new AdditionalLevelData { Level = 1, ItemSlotDisable = 4 });
        leftOff.Add(Add(1, 1));
        Assert.That(WornEquipment.Abilities(record, t.Items, t.ItemModels, _ => true, leftOff.IsItemSlotDisabled),
            Is.EqualTo(new Dictionary<int, int> { [0x5b] = 3 }), "the left hand disabled");
    }

    // ---- what does not hold a stun off ----

    /// <summary>
    /// Super armor (AdditionalCliList::FUN_140970c10, read only by the push and grab paths, additionalcli_2.cpp:622-660) and
    /// invincibility (GetInvincible, the magics' no-damage flag, :587-589) are not terms of the stun entry
    /// (FUN_1409713b0, :786-833): a stun held beside them still stuns the own player and closes its keys.
    /// </summary>
    [Test]
    public void SuperArmorAndInvincibilityDoNotHoldAStunOff()
    {
        var list = List(new AdditionalLevelData { Level = 1, Stun = 1 }, new AdditionalLevelData { Level = 1, SuperArmor = 3 },
                        new AdditionalLevelData { Level = 1, Invincible = 1 });
        list.Add(Add(2, 2));
        list.Add(Add(3, 3));
        list.Add(Add(1, 1));
        Assert.That((list.SuperArmor(false), list.Invincible), Is.EqualTo((3u, 1)));
        Assert.That(list.StunEntry(true)?.Stun, Is.EqualTo(1), "the stun entry asks neither");
        Assert.That(Ms2.Net.Replay.StunState.BuffMayEnter(100, 1, false), Is.True, "the owner's checks: health, state, held");
        Assert.That(list.UpdateStun(mayEnter: true, ownerIsPc: true)?.Sub, Is.EqualTo(Ms2.Net.Replay.StunState.SubPlain));
        Assert.That(list.IsStunned, Is.True);
        Assert.That(MoveGate.Passes(dead: false, inputBlocked: false, stateFlags: 0, stunned: list.IsStunned, cubeMode: 0), Is.False,
            "the own keys close (unit_141682f80.cpp:509-511)");
    }

    /// <summary>50000452 is a snare (stun 4) whose own row is invincible: the row's invincibility does not hold its stun off.</summary>
    [Test]
    [GameData]
    public void AnInvincibleSnareStillSnares()
    {
        var list = DataList(DataSets.Dir());
        list.Add(Add(1, 50000452));
        var lv = list.Find(1)?.LevelData;
        Assert.That((lv?.Stun, lv?.Invincible), Is.EqualTo((4u, 1)));
        Assert.That(list.UpdateStun(true, true)?.Sub, Is.EqualTo(Ms2.Net.Replay.StunState.SubSnare));
        Assert.That(list.IsStunned, Is.True);
    }
}

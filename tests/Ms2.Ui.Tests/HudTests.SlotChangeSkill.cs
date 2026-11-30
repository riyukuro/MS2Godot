using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A quick slot follows its skill's changeSkill replacement when the buff list changes: UIMainPlayerInfo's refresh flag 8
/// (the buff list queues 0xd, FUN_1419f37f0, uimainplayerinfo.cpp:1527) runs SkillSlot::FUN_14175f510 (skillslot.cpp:964), whose
/// setElementEffectV2 / clearElementEffectV2 set the slot's icon (SkillSlot of uimainplayerinfo.gfx). Before, the refresh skipped
/// flag 8 and the slot kept its own icon until something else rebuilt it (the next cast's cooldown).</summary>
public partial class HudTests
{
    [Test, GameData]
    public void ABuffThatSwapsASlotsSkillShowsTheReplacementsIconOnTheSlot()
    {
        const uint skill = 11000011, swapped = 11000012, buff = 11000081;     // the striker's swap on its buff (both data sets)
        var m = Model();
        var own = m.Tables.Skills.GetSkillData(skill);
        var rep = m.Tables.Skills.GetSkillData(swapped);
        Assert.That(own, Is.Not.Null);
        Assert.That(rep, Is.Not.Null);
        Assert.That(rep.Icon, Is.Not.EqualTo(own.Icon), "the swap changes the icon");
        Assert.That(rep.DisableChangeSkillIconEffect, Is.False);
        var t = new ServerKeyTable();
        t.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(0, false, Array.Empty<KeyBinding>(), 0,
            new IReadOnlyList<(int, QuickSlotEntry)>[] { new[] { (3, new QuickSlotEntry((int)skill, 0, 0)) } })));
        m.Keys = new KeyTable(packs, "en"); m.ServerKeys = t; m.Keys.Apply(t);
        var jobs = new Ms2.Ui.Skills.JobSystem(m.Tables.Skills);
        jobs.Read(1, 100, new[] { new BookSkill((int)skill, 1, false, true, false) });
        Assert.That(jobs.FindSkill(skill), Is.Not.Null, "a striker book skill");
        bool on = false;
        var c = new MainPlayerInfoController
        {
            Send = _ => { },
            SlotWorld = () => new Ms2.Ui.Skills.SlotWorld
            {
                Tables = m.Tables.Skills, HasPc = true, Jobs = jobs, Level = 20, Hp = 1000, Sp = 1000, Ep = 1000,
                HasEffect = (id, level, count, compare) => on && id == buff,
            },
        };
        var h = Load(c, m);
        object slot = c.SlotObject(3);
        Assert.That(slot, Is.InstanceOf<AsObject>(), "slot 3 bound");
        string Icon() => Rt.ToString(h.Get(h.Get(slot, "data"), "iconPath"));
        double Element() => Rt.ToNumber(h.Get(slot, "m_elementEffectType"));
        Assert.That(Icon(), Is.EqualTo(own.Icon));

        on = true;                                                              // the buff arrives: the list queues 0xd
        c.QueueSlotRefresh(0xd);
        c.FlushSlotRefresh();
        Assert.That(Icon(), Is.EqualTo(rep.Icon), "setElementEffectV2 with the replacement's icon");
        Assert.That(Element(), Is.EqualTo(rep.Element), "and its element effect");

        on = false;                                                             // the buff ends
        c.QueueSlotRefresh(0xd);
        c.FlushSlotRefresh();
        Assert.That(Icon(), Is.EqualTo(own.Icon), "clearElementEffectV2 with the slot's own icon");
        Assert.That(Element(), Is.EqualTo(-1));

        c.QueueSlotRefresh(RefreshGrayRecharge);                                // without flag 8 the slot is left alone
        on = true;
        c.FlushSlotRefresh();
        Assert.That(Icon(), Is.EqualTo(own.Icon));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>SkillSlot::vfunc_8 ends with FUN_14175f510 (skillslot.cpp:869) once the slot root is bound (:966): a slot bound or
    /// rebuilt while the replacement's buff is on shows the replacement's element effect without waiting for the buff list's
    /// flag 8 refresh. Before, the rebuild showed the replacement's icon with no element effect.</summary>
    [Test, GameData]
    public void ASlotBuiltWhileItsSkillIsSwappedShowsTheReplacementsElementEffect()
    {
        const uint skill = 11000011, swapped = 11000012, buff = 11000081;
        var m = Model();
        var own = m.Tables.Skills.GetSkillData(skill);
        var rep = m.Tables.Skills.GetSkillData(swapped);
        Assert.That(rep, Is.Not.Null);
        Assert.That(rep.DisableChangeSkillIconEffect, Is.False);
        Assert.That(rep.Element, Is.Not.EqualTo(-1), "the replacement has an element effect");
        var t = new ServerKeyTable();
        t.Apply(new Maple2.PacketLib.Tools.ByteReader(ServerKeyTable.Write(0, false, Array.Empty<KeyBinding>(), 0,
            new IReadOnlyList<(int, QuickSlotEntry)>[] { new[] { (3, new QuickSlotEntry((int)skill, 0, 0)) } })));
        m.Keys = new KeyTable(packs, "en"); m.ServerKeys = t; m.Keys.Apply(t);
        var jobs = new Ms2.Ui.Skills.JobSystem(m.Tables.Skills);
        jobs.Read(1, 100, new[] { new BookSkill((int)skill, 1, false, true, false) });
        bool on = true;
        var c = new MainPlayerInfoController
        {
            Send = _ => { },
            SlotWorld = () => new Ms2.Ui.Skills.SlotWorld
            {
                Tables = m.Tables.Skills, HasPc = true, Jobs = jobs, Level = 20, Hp = 1000, Sp = 1000, Ep = 1000,
                HasEffect = (id, level, count, compare) => on && id == buff,
            },
        };
        var h = Load(c, m);                                                     // the buff is on when the slot binds
        object slot = c.SlotObject(3);
        Assert.That(slot, Is.InstanceOf<AsObject>(), "slot 3 bound");
        string Icon() => Rt.ToString(h.Get(h.Get(slot, "data"), "iconPath"));
        double Element() => Rt.ToNumber(h.Get(slot, "m_elementEffectType"));
        Assert.That(Icon(), Is.EqualTo(rep.Icon));
        Assert.That(Element(), Is.EqualTo(rep.Element), "the first bind's build runs the element refresh");

        on = false;                                                             // the buff ends, the next 0xd clears the slot
        c.QueueSlotRefresh(0xd);
        c.FlushSlotRefresh();
        Assert.That(Element(), Is.EqualTo(-1));
        Assert.That(Icon(), Is.EqualTo(own.Icon));

        on = true;                                                              // the buff is back; the slot is rebuilt (a key table
        c.RebindSlots();                                                        // or bag change) before the buff list's refresh
        Assert.That(Icon(), Is.EqualTo(rep.Icon));
        Assert.That(Element(), Is.EqualTo(rep.Element), "the rebuild runs the element refresh");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    const int RefreshGrayRecharge = MainPlayerInfoController.RefreshGray | MainPlayerInfoController.RefreshRecharge;
}

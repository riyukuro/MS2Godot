using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own hands of a kept slot world: a put-on or put-off of the own weapon (MyPC::vfunc_127 / vfunc_128, pc.cpp:1400-1427,
/// 1454-1459) changes PC::UpdateWeaponAction's hands, so the weapon test of a skill's condition (SkillSlotState.Condition,
/// skillslot.cpp's 0x1c) and the compact pick (FUN_1417674a0, skillslot.cpp:2446-2508) read the new hands. The world is kept
/// by <see cref="SlotWorldStamp"/> and taken again when the worn list changes, whether EquipChanged came (put-on, put-off) or
/// not (the own FieldAddUser).
/// </summary>
public class OwnHandsWorldTests
{
    static List<XElement> Levels(XElement e, string name, string attr) => e.Elements(name).ToList();

    const int Bow = 15000001;
    // the skill needs a right hand of kind 52; the table has bare hands and (52, 0)
    static readonly SkillTables T = new(JobTable.Empty, new SkillDataTable(() => new[] { XDocument.Parse("<ms2>"
        + "<skill id=\"100\"><basic mainType=\"1\"><condition><weapon lh=\"0\" rh=\"52\"/></condition></basic>"
        + "<level value=\"1\"><motion sequenceName=\"Bow_Attack\"/></level></skill></ms2>") }, Levels));
    static readonly WeaponActionTable Actions = WeaponActionTable.Load(XDocument.Parse(
        "<ms2><weapon rh=\"0\" lh=\"0\" /><weapon rh=\"52\" lh=\"0\" /></ms2>"));
    static ItemData Data(int id) => id == Bow ? new ItemData { Type = 1, Subtype = 52 } : null;
    static int? Layer(int id) => id >= 20000000 ? 1 : 0;
    const long Action = 0xaae61;
    static readonly SkillCompactControlTable Compact = new(XDocument.Parse(
        "<ms2><job code=\"0\"><skill id=\"100\"/></job></ms2>"), _ => true, true);
    static readonly SkillMacroTab Tab = new("a", Action, new[] { 100 });

    // as HudScene.QuickSlotWorld: the layer 0 items of slots 5 and 4, the table's action for them
    static SlotWorld World(MyCharacter me)
    {
        var a = Actions.HeldAction(WornEquips.Hand(me.Equips, 5, Layer), WornEquips.Hand(me.Equips, 4, Layer), Data, _ => true);
        return new SlotWorld
        {
            Tables = T, Jobs = new JobSystem(T), Level = 10, Hp = 100, Sp = 100, Ep = 100, Field = new SlotField(), CooldownRemain = (_, _) => 0f,
            Weapon = a is { } h ? (h.RightHand, h.LeftHand) : null,
        };
    }

    [Test]
    public void APutOnOrOffOrTheOwnUserBlockTakesTheWorldsHandsAgain()
    {
        var me = UiFixture.Character();
        me.Apply(new FieldAddUser { ObjectId = 1, User = me.User });
        int equipChanged = 0;
        me.EquipChanged += () => equipChanged++;
        var skill = T.GetSkillData(100);
        var stamp = new SlotWorldStamp();
        SlotWorld w = null;
        bool Taken()
        {
            if (!stamp.Take(null, 0, 2000001, me.Equips)) return false;
            w = World(me);
            return true;
        }
        int Why() { Taken(); return CastGate.Condition(w, skill, 100, 0); }
        // the compact pick (FUN_1417674a0) of the tab's key held down: 100 once the hands pass
        Taken();
        var compact = new CompactCast();
        compact.SetConfigs(new[] { Tab }, true, true, a => a == Action, 0, w, Compact);
        uint Pick() { Taken(); return compact.Pick(false, false, true, a => a == Action, w, 5000, null); }

        Assert.That((Why(), Pick()), Is.EqualTo((0x1c, 0u)), "bare hands");
        var kept = w;
        Assert.That((Why(), (object)w), Is.EqualTo((0x1c, (object)kept)), "nothing changed: the world is kept");

        var bow = new EquipItem { Id = Bow, Uid = 2001, Slot = EquipSlot.RH, Rarity = 1, Amount = 1 };
        Assert.That(me.Apply(new ItemPutOn(1, 0, bow), Layer), Is.True);
        Assert.That((equipChanged, Why(), Pick()), Is.EqualTo((1, 0, 100u)), "the put-on: EquipChanged and the bow's hands");

        Assert.That(me.Apply(new ItemPutOff(1, 2001), Layer), Is.True);
        Assert.That((equipChanged, Why(), Pick()), Is.EqualTo((2, 0x1c, 0u)), "the put-off: bare hands again");

        // the own FieldAddUser brings its worn list without EquipChanged; the world still takes its hands
        var user = new FieldAddUser { ObjectId = 1, User = me.User, Equips = new() { bow } };
        me.Apply(user);
        Assert.That((equipChanged, Why(), Pick()), Is.EqualTo((2, 0, 100u)), "a new user block with the bow");
        Assert.That(Taken(), Is.False, "kept again until the next change");
        var book = new SkillBook();
        IReadOnlyList<EquipItem> worn = me.Equips;
        stamp.Take(book, 0, 2000001, worn);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) stamp.Take(book, 0, 2000001, worn); }), Is.Zero, "0 B while kept");
    }

    /// <summary>The hud wires it: the own EquipChanged and held item changes call OwnHandsChanged (gray refresh, the kept
    /// worlds dropped), unsubscribed with the scene, and the compact world is keyed on the worn list.</summary>
    [Test]
    public void TheHudSceneDropsTheKeptWorldsOnAPutOnOrOff()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MS2Godot.sln"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null);
        string ui = Path.Combine(dir.FullName, "game", "ui");
        string hud = File.ReadAllText(Path.Combine(ui, "HudScene.cs"));
        string cast = File.ReadAllText(Path.Combine(ui, "HudScene.Cast.cs"));
        string compact = File.ReadAllText(Path.Combine(ui, "HudScene.Compact.cs"));
        Assert.That(hud, Does.Contain("Action onHeld = OwnHandsChanged;"));
        Assert.That(hud, Does.Contain("live.Me.EquipChanged += onHeld;"));
        Assert.That(hud, Does.Contain("live.Me.EquipChanged -= onHeld;"));
        int at = cast.IndexOf("void OwnHandsChanged()", StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0));
        string body = cast.Substring(at, cast.IndexOf('}', at) - at);
        Assert.That(body, Does.Contain("QueueSlotRefresh(Ms2.Ui.Hud.MainPlayerInfoController.RefreshGray)"));
        Assert.That(body, Does.Contain("compactWorld = null; ownPollWorld = null; ownHoldWorld = null;"));
        Assert.That(compact, Does.Contain("compactWorldStamp.Take(book, subJob, field, worn)"));
    }
}

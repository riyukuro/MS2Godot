using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The battle mount suspension of an effect (AdditionalCli::Update, additionalcli_1.cpp:269-296): while the owner rides a
/// battle mount, an effect whose &lt;Condition allowBattleRidingState&gt; is off stops its effects and its icon goes; dismounting
/// brings both back.</summary>
[DataFixture]
public class BuffMountTests
{
    sealed class Service : IBuffMotionEffects
    {
        public readonly List<string> Calls = new();
        int next = 1;
        public int Keep(string effect, int ownerId, int casterId) { Calls.Add($"keep {effect}"); return next++; }
        public void Insert(string effect, int ownerId, int casterId) => Calls.Add($"insert {effect}");
        public void Stop(int id) => Calls.Add($"stop {id}");
        public bool OwnerShown(int ownerId) => true;
    }

    sealed class Body : IBuffBody
    {
        public bool Riding;
        public bool IsPc => true;
        public bool IsLocalPlayer => true;
        public bool IsDead => false;
        public bool HiddenFromLocal => false;
        public bool IsBattleRiding => Riding;
        public void SetShadow(bool on) { }
        public void SetListHidden(bool hidden) { }
        public void SetHideReason3(bool on) { }
        public void SetAlpha(float alpha) { }
        public void SetScale(float multiplier, float dt) { }
    }

    sealed class Strip : IBuffStrip
    {
        public readonly List<string> Calls = new();
        public void AddBuffEffect(AdditionalBuff buff) => Calls.Add($"add {buff.Key}");
        public void UpdateBuffEffect(AdditionalBuff buff) => Calls.Add($"update {buff.Key} active {buff.IsActive}");
        public void RemoveBuffEffect(int key) => Calls.Add($"remove {key}");
        public void QueueSlotRefresh(int flags) { }
    }

    static readonly AdditionalLevelData Plain = new() { Level = 1, StartEffect = "start.xml", KeepEffect = "keep.xml", StopEffect = "stop.xml", IconOnOff = 1, Icon = "icon.png" };
    static readonly AdditionalLevelData Allowed = new() { Level = 1, StartEffect = "start.xml", KeepEffect = "keep.xml", StopEffect = "stop.xml", IconOnOff = 1, Icon = "icon.png", AllowBattleRidingState = true };
    static readonly AdditionalLevelData Overlap = new()
    {
        Level = 1, StopEffect = "stop.xml", IconOnOff = 1, Icon = "icon.png",
        OverlapKeep = new OverlapKeepEffects(new (uint, string)[] { (2, "s2.xml") }, new (uint, string)[] { (2, "k2.xml") }, new (uint, string)[] { (2, "e2.xml") }),
    };
    static AdditionalLevelData Level(uint id, ushort level) => id switch { 1 => Plain, 2 => Allowed, 3 => Overlap, _ => null };

    static BuffPacket Add(int key, uint id, int count = 1) =>
        new(BuffPacket.Add, 5, key, 5, 0, new BuffState(0, 1000, id, 1, count, 1), 0);

    static (AdditionalBuffList list, Service fx, Body body, Strip strip) Make()
    {
        var fx = new Service(); var body = new Body(); var strip = new Strip();
        return (new AdditionalBuffList(Level) { Effects = fx, Body = body, Strip = strip }, fx, body, strip);
    }

    [Test]
    public void AMountStopsTheEffectsAndTheIconOnceAndDismountingBringsThemBack()
    {
        var (list, fx, body, strip) = Make();
        list.Apply(Add(10, 1));
        list.UpdateEffects();
        fx.Calls.Clear(); strip.Calls.Clear();

        body.Riding = true;
        list.UpdateEffects();
        list.UpdateEffects();
        Assert.That(list.Find(10).Suspended, Is.True);
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop 1", "insert stop.xml" }), "the keep stopped, the stop effect played, once");
        Assert.That(strip.Calls, Is.EqualTo(new[] { "update 10 active False" }), "the icon is told once");

        fx.Calls.Clear(); strip.Calls.Clear();
        body.Riding = false;
        list.UpdateEffects();
        list.UpdateEffects();
        Assert.That(list.Find(10).Suspended, Is.False);
        Assert.That(strip.Calls, Is.EqualTo(new[] { "update 10 active True" }));
        Assert.That(fx.Calls, Is.EqualTo(new[] { "keep keep.xml" }), "the keep effect is back once");
    }

    [Test]
    public void AnEffectThatAllowsTheBattleMountKeepsEverything()
    {
        var (list, fx, body, strip) = Make();
        list.Apply(Add(10, 2));
        list.UpdateEffects();
        fx.Calls.Clear(); strip.Calls.Clear();
        body.Riding = true;
        list.UpdateEffects();
        Assert.That(list.Find(10).Suspended, Is.False);
        Assert.That(fx.Calls, Is.Empty);
        Assert.That(strip.Calls, Is.Empty);
        Assert.That(list.Find(10).IsActive, Is.True);
    }

    [Test]
    public void AnEffectAddedWhileMountedIsSuspendedAtOnceButItsStartEffectStillPlays()
    {
        // FUN_14096c4c0 does not test m_bSuspended: the start effect plays; the first Update then suspends it before any keep effect
        var (list, fx, body, _) = Make();
        body.Riding = true;
        list.Apply(Add(10, 1));
        list.UpdateEffects();
        Assert.That(fx.Calls, Is.EqualTo(new[] { "insert start.xml", "insert stop.xml" }), "no keep effect was ever made");
        Assert.That(list.Find(10).Suspended, Is.True);
        Assert.That(list.Find(10).KeepEffect, Is.EqualTo(0));
    }

    [Test]
    public void AModifyWhileSuspendedPlaysTheStartEffectButNoKeepAndTheIconStaysOff()
    {
        // DecodeModifyPacket's FUN_14096c4c0 (additionalcli_1.cpp:260-265) does not test m_bSuspended, and Update returns at
        // once for a suspended effect (:276-277): the start effect plays, the keep stays off until the dismount
        var (list, fx, body, strip) = Make();
        list.Apply(Add(10, 1));
        list.UpdateEffects();
        body.Riding = true;
        list.UpdateEffects();
        fx.Calls.Clear(); strip.Calls.Clear();
        list.Apply(new BuffPacket(BuffPacket.Modify, 5, 10, 5, BuffPacket.ModifyState, new BuffState(0, 2000, 1, 1, 1, 1), null));
        list.UpdateEffects();
        Assert.That(fx.Calls, Is.EqualTo(new[] { "insert start.xml" }), "no keep effect while suspended");
        Assert.That(list.Find(10).Suspended, Is.True);
        Assert.That(strip.Calls, Is.EqualTo(new[] { "update 10 active False" }), "the icon stays off (IsActive false)");
    }

    [Test]
    public void ASuspendedOverlapEffectComesBackWithItsCount()
    {
        var (list, fx, body, _) = Make();
        list.Apply(Add(10, 3, 2));
        list.UpdateEffects();
        fx.Calls.Clear();
        body.Riding = true;
        list.UpdateEffects();
        Assert.That(list.Find(10).KeepEffect, Is.EqualTo(0));
        fx.Calls.Clear();
        body.Riding = false;
        list.UpdateEffects();
        Assert.That(fx.Calls, Does.Contain("keep k2.xml"));
        Assert.That(list.Find(10).KeepEffect, Is.Not.EqualTo(0));
    }

    [Test]
    public void ASuspendedEffectNoLongerCountsInTheListSums()
    {
        var pvp = new AdditionalLevelData { Level = 1, PvpOnOff = true };
        var fx = new Service(); var body = new Body();
        var list = new AdditionalBuffList((id, lv) => pvp) { Effects = fx, Body = body };
        list.Apply(Add(10, 1));
        Assert.That(list.IsPvpOnOff, Is.True);
        body.Riding = true;
        list.UpdateEffects();
        Assert.That(list.IsPvpOnOff, Is.False);
        body.Riding = false;
        list.UpdateEffects();
        Assert.That(list.IsPvpOnOff, Is.True);
    }

    [Test]
    public void TheListWithoutABodyOrOnAnOwnerThatCannotRideNeverSuspends()
    {
        var fx = new Service();
        var list = new AdditionalBuffList(Level) { Effects = fx };
        list.Apply(Add(10, 1));
        list.UpdateEffects();
        Assert.That(list.Find(10).Suspended, Is.False);
    }

    [Test]
    public void TheConditionElementIsRead()
    {
        var on = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse("<level level=\"1\"><Condition allowBattleRidingState=\"1\"/></level>"), null);
        var off = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse("<level level=\"1\"><Condition/></level>"), null);
        Assert.That(on.AllowBattleRidingState, Is.True);
        Assert.That(off.AllowBattleRidingState, Is.False);
        // the GMS2 files name the same element beginCondition
        var gms2 = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse("<level level=\"1\"><beginCondition allowBattleRidingState=\"1\"/></level>"), null);
        Assert.That(gms2.AllowBattleRidingState, Is.True);
    }

    [Test]
    [GameData]
    public void TheDataSetsHaveEffectsThatAllowTheBattleMount()
    {
        var table = GameTables.NewAdditionalTable(TestData.Packs(DataSets.Dir()));
        int ids = 0, levels = 0, total = 0;
        foreach (var d in table.LoadAll())
        {
            int n = d.Levels.Count(l => l.AllowBattleRidingState);
            total += d.Levels.Count;
            if (n > 0) { ids++; levels += n; }
        }
        TestContext.Out.WriteLine($"allowBattleRidingState: {ids} ids, {levels} levels of {total}");
        Assert.That(levels, Is.GreaterThan(50), "some effects allow the battle mount (about 100 in each set)");
        Assert.That(levels, Is.LessThan(total / 2), "most do not");
    }
}

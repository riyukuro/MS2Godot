using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The buff scale (AdditionalCliList::GetScaleMultiplier @0x1409705d0, additionalcli_2.cpp:475-486, and the actor easing
/// PCBase::vfunc_52, pcbase.cpp:1064-1081): &lt;Motion scale&gt; of the held effects, per overlap count.</summary>
[DataFixture]
public class BuffScaleTests
{
    sealed class Body : IBuffBody
    {
        public bool IsPc => false;
        public bool IsLocalPlayer => false;
        public bool IsDead => false;
        public bool HiddenFromLocal => false;
        public void SetShadow(bool on) { }
        public void SetListHidden(bool hidden) { }
        public void SetHideReason3(bool on) { }
        public void SetAlpha(float alpha) { }
        public readonly List<(float multiplier, float dt)> Scales = new();
        public void SetScale(float multiplier, float dt) => Scales.Add((multiplier, dt));
    }

    static readonly AdditionalLevelData Grow = new() { Level = 1, Scale = 0.5f, MaxBuffCount = 5 };
    static readonly AdditionalLevelData Shrink = new() { Level = 1, Scale = -0.25f, MaxBuffCount = 5 };
    static readonly AdditionalLevelData Plain = new() { Level = 1 };
    static AdditionalLevelData Level(uint id, ushort level) => id switch { 1 => Grow, 2 => Shrink, 3 => Plain, _ => null };

    static BuffPacket Add(int key, uint id, int count = 1, byte enabled = 1) =>
        new(BuffPacket.Add, 5, key, 7, 0, new BuffState(0, 1000, id, 1, count, enabled), 0);

    static AdditionalBuffList List(Body b = null) => new(Level) { Body = b };

    [Test]
    public void TheMultiplierIsOnePlusScaleTimesTheOverlapCount()
    {
        var list = List();
        Assert.That(list.GetScaleMultiplier(), Is.EqualTo(1f), "no effect");
        list.Apply(Add(1, 1, 2));
        Assert.That(list.GetScaleMultiplier(), Is.EqualTo(2f).Within(1e-6), "scale 0.5, count 2");
        list.Apply(new BuffPacket(BuffPacket.Remove, 5, 1, 7, 0, null, null));
        Assert.That(list.GetScaleMultiplier(), Is.EqualTo(1f), "removed");
    }

    [Test]
    public void TheLastEnabledEffectWithAScaleWinsAndAnEffectWithoutOneIsSkipped()
    {
        var list = List();
        list.Apply(Add(1, 1));
        list.Apply(Add(2, 2));
        list.Apply(Add(3, 3));
        Assert.That(list.GetScaleMultiplier(), Is.EqualTo(0.75f).Within(1e-6), "the shrink is the last with a scale");
        list.Find(2).Enabled = 0;
        Assert.That(list.GetScaleMultiplier(), Is.EqualTo(1.5f).Within(1e-6), "a disabled effect counts not");
    }

    [Test]
    public void TheBodyGetsTheMultiplierEachFrameWithTheFrameTime()
    {
        var body = new Body();
        var list = List(body);
        list.UpdateBody(0.016f);
        list.Apply(Add(1, 1));
        list.UpdateBody(0.016f);
        Assert.That(body.Scales, Is.EqualTo(new[] { (1f, 0.016f), (1.5f, 0.016f) }));
    }

    [TestCase(1f, 1.5f, 0.1f, 1.3f)]
    [TestCase(1f, 1.5f, 0.2f, 1.5f)]
    [TestCase(1f, 1.5f, 1f, 1.5f)]
    [TestCase(1.5f, 1f, 0.1f, 1.2f)]
    [TestCase(1.5f, 1f, 1f, 1f)]
    [TestCase(1f, 1f, 1f, 1f)]
    public void TheScaleEasesThreePerSecondAndNeverPastTheTarget(float cur, float target, float dt, float want) =>
        Assert.That(BuffScale.Ease(cur, target, dt), Is.EqualTo(want).Within(1e-5));

    /// <summary>Scale rows: the KMS data has scale effects, and 10300175 grows the body by 0.2.</summary>
    [Test]
    [GameData]
    public void TheDataSetsScaleRowsAreRead()
    {
        var table = GameTables.NewAdditionalTable(TestData.Packs(DataSets.Dir()));
        int ids = 0, levels = 0;
        foreach (var d in table.LoadAll())
        {
            int n = d.Levels.Count(l => l.Scale != 0f);
            if (n > 0) { ids++; levels += n; }
        }
        TestContext.Out.WriteLine($"scale != 0: {ids} ids, {levels} levels");
        Assert.That(ids, Is.GreaterThan(50), "scale effects exist");
        Assert.That(table.GetLevel(10300175, 1)?.Scale, Is.EqualTo(0.2f), "a grow effect");
        Assert.That(table.GetLevel(19900032, 1)?.Scale, Is.EqualTo(1f), "and one that doubles the body");
    }
}

using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The click mark of click to move: CMouseController::SpawnClickEffect (@0x140ad2300, mousecontroller.cpp:469-483) as its one
/// caller, the release move FUN_140ad23f0 (:486-537), plays it (<see cref="MouseClickEffect"/>).
/// </summary>
[DataFixture]
public class MouseClickEffectTests
{
    sealed class Fx : IRegionSkillEffects
    {
        public readonly List<(string Effect, Xform At, bool Always, int Random, int Kind)> Inserted = new();
        public int Spawned;
        public bool Has(string effect) => true;
        public int Spawn(string effect, Xform at, bool always, int randomIndex) { Spawned++; return 1; }
        public void Insert(string effect, Xform at, bool always, int randomIndex) => Insert(effect, at, always, randomIndex, -1);
        public void Insert(string effect, Xform at, bool always, int randomIndex, int casterKind) =>
            Inserted.Add((effect, at, always, randomIndex, casterKind));
        public void FadeOut(int handle, float seconds) { }
    }

    [Test]
    public void AReleaseWithAPointInsertsTheMarkOnceAtThePoint()
    {
        var fx = new Fx();
        var p = new Vec3(1350, -2475, 1800);
        Assert.That(MouseClickEffect.Release(fx, p), Is.True, "SetClickPoint, then the move");
        Assert.That(fx.Inserted, Has.Count.EqualTo(1), "one InsertEffect per release");
        Assert.That(fx.Spawned, Is.Zero, "a one-shot insert, no kept effect");
        var (effect, at, always, random, kind) = fx.Inserted[0];
        Assert.That(effect, Is.EqualTo("CH/Common/Eff_mouse_click.xml"));
        Assert.That(at.T, Is.EqualTo(p), "at the picked point");
        Assert.That(at.R, Is.EqualTo(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }), "MakeIdentity");
        Assert.That(at.S, Is.EqualTo(1), "scale 1");
        Assert.That(always, Is.False);
        Assert.That(random, Is.Zero);
        Assert.That(kind, Is.Zero, "owner id 0: no actor, never out of view");
    }

    [Test]
    public void AReleaseWithNoPointInsertsNothing()
    {
        var fx = new Fx();
        Assert.That(MouseClickEffect.Release(fx, null), Is.False, "no point: ResetToIdle");
        Assert.That(fx.Inserted, Is.Empty);
    }

    [Test]
    public void EachReleaseInsertsItsOwnMark()
    {
        var fx = new Fx();
        MouseClickEffect.Release(fx, new Vec3(0, 0, 0));
        MouseClickEffect.Release(fx, new Vec3(150, 0, 0));
        Assert.That(fx.Inserted.Select(i => i.At.T), Is.EqualTo(new[] { new Vec3(0, 0, 0), new Vec3(150, 0, 0) }));
    }

    [Test]
    public void CubeModeOneTakesNoRelease()
    {
        Assert.That(MouseClickEffect.TakesRelease(cubeMode1: true), Is.False, "GetCubeMode() == 1 returns before the pick");
        Assert.That(MouseClickEffect.TakesRelease(cubeMode1: false), Is.True);
    }

    [Test]
    public void NoEffectServiceIsNoMark()
    {
        Assert.DoesNotThrow(() => MouseClickEffect.Release(null, new Vec3(0, 0, 0)));
    }

    /// <summary>The mark names an effect xml of the data set with a nif part.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheMarkIsAnEffectOfTheData(string env)
    {
        using var packs = new PackSet(RcGap.Data(env));
        var parts = new EffectTable(packs).Get(MouseClickEffect.File);
        Assert.That(parts, Is.Not.Null.And.Not.Empty, MouseClickEffect.File);
        foreach (var p in parts) TestContext.WriteLine($"{env}: {p.Type} {p.FilePath} delay {p.StartDelay} duration {p.Duration} loop {p.Loop}");
        Assert.That(parts, Has.Some.Matches<EffectPart>(p => p.Type == "nif" && !string.IsNullOrEmpty(p.FilePath)));
        Assert.That(parts, Has.None.Matches<EffectPart>(p => p.Loop), "a one-shot: an inserted looping part would stay");
        foreach (var p in parts.Where(p => p.Type == "nif"))
            Assert.That(packs.Exists("Resource/Model/Effect", p.FilePath.Replace('\\', '/').ToLowerInvariant()), Is.True, p.FilePath);
    }
}

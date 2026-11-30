using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The car taxi call's pose (GitHub issue #62): StateTaxiCall::vfunc_4 (statetaxicalldata.cpp:202) plays Object_React_B through
/// CAnimationManager::PlayAnimation (<see cref="SequenceResolve"/>) with its kf's own cycle; TakeTaxi turns the player to the
/// station first (<see cref="TaxiStationAction.CallRotation"/>); FUN_141527160 gates the call (<see cref="OwnPcState.CanEnterCall"/>).
/// </summary>
public class TaxiCallPoseTests
{
    [Test]
    public void TheSequenceTakesThePrefixedNameFirstAndTheBareNameElse()
    {
        var bodies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Object_React_B", "Sword_Object_React_B" };
        Assert.That(SequenceResolve.Resolve("Object_React_B", "Sword_", bodies.Contains), Is.EqualTo("Sword_Object_React_B"));
        Assert.That(SequenceResolve.Resolve("Object_React_B", "Bow_", bodies.Contains), Is.EqualTo("Object_React_B"), "no Bow_ one: the bare name");
        Assert.That(SequenceResolve.Resolve("Object_React_B", "", bodies.Contains), Is.EqualTo("Object_React_B"));
        Assert.That(SequenceResolve.Resolve("Object_React_Z", "Sword_", _ => false), Is.Null, "the bare name missing: nothing plays");
        Assert.That(SequenceResolve.Resolve("Object_React_Z", "Sword_", n => n.StartsWith("Sword_")), Is.Null,
            "the bare name is looked up first (animationmanager.cpp:248)");
    }

    /// <summary>
    /// Both bodies of both data sets: the call's sequence is the bare object_react_b (no body has a prefixed one, so every
    /// weapon prefix and set name falls back to it), and its kf's cycle is 0, a loop: it holds through phase 0x65 until
    /// PlayIdle. Before, the call played it once (StartInteractAnim(name, false)) and the body went back to idle after 2.33 s.
    /// </summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void TheCallPlaysObjectReactBHeldOnBothBodies(string variable)
    {
        var nx = CoupleEmotionTableTests.NifXmlPath();
        if (nx == null) Assert.Ignore("no nif.xml");
        var spec = new NifSpec(nx);
        using var packs = new PackSet(RcGap.Data(variable));
        var all = packs.List(BodySequences.Archive).ToList();
        foreach (var body in new[] { "male", "female" })
        {
            var variants = all.Where(e => e.StartsWith(body + "/", StringComparison.OrdinalIgnoreCase)
                                          && e.EndsWith("object_react_b.kf", StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.That(variants, Is.EqualTo(new[] { BodySequences.Entry(body, TaxiCallState.CallAnimation) }), $"{body}: only the bare sequence");
            foreach (var prefix in new[] { "", "Sword_", "LargeSword_", "Bow_", "Staff_", "Knuckle_" })
            {
                var seq = SequenceResolve.Resolve(TaxiCallState.CallAnimation, prefix, n => BodySequences.Exists(packs, body, n));
                Assert.That(seq, Is.EqualTo(TaxiCallState.CallAnimation), $"{body} with '{prefix}'");
            }
            var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(BodySequences.Archive, BodySequences.Entry(body, TaxiCallState.CallAnimation))));
            TestContext.Progress.WriteLine($"{variable} {body}: {TaxiCallState.CallAnimation} cycle {kf.Cycle}");
            Assert.That(kf.Cycle, Is.Zero, $"{body}: a loop");
            Assert.That(SequenceResolve.Holds(kf.Cycle), Is.True, $"{body}: held until the idle at the end of 0x65");
        }
        Assert.That(SequenceResolve.Holds(2), Is.False, "a clamped one ends by itself");
    }

    /// <summary>
    /// The air taxi and the other cash calls play GetEffectName's sequence the same way (StateCashCall::vfunc_4,
    /// statecashcalldata.cpp:167: PlayAnimation(name, 1.0f, false, false)), held until PlayAnimationById(0) at the end (:312).
    /// Every kind on both bodies of both data sets: the bare sequence, and whether its kf holds.
    /// </summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void TheCashCallSequencesOnBothBodies(string variable)
    {
        var nx = CoupleEmotionTableTests.NifXmlPath();
        if (nx == null) Assert.Ignore("no nif.xml");
        var spec = new NifSpec(nx);
        using var packs = new PackSet(RcGap.Data(variable));
        foreach (var body in new[] { "male", "female" })
            foreach (int kind in new[] { 1, 2, 3, 4, 5, 6 })
            {
                var name = CashCallState.AnimationName(kind);
                var seq = SequenceResolve.Resolve(name, "", n => BodySequences.Exists(packs, body, n));
                Assert.That(seq, Is.EqualTo(name), $"{body} kind {kind}: {name} is in the body");
                var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(BodySequences.Archive, BodySequences.Entry(body, name))));
                TestContext.Progress.WriteLine($"{variable} {body} kind {kind}: {name} cycle {kf.Cycle}, held {SequenceResolve.Holds(kf.Cycle)}");
            }
    }

    [Test]
    public void TheCallFacesTheLastStationTurnedHalfWayRound()
    {
        var me = new Vec3(0, 0, 37.5);
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(0, 0, 90) }, me), Is.EqualTo(new Vec3(0, 0, 270)));
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(0, 0, 270) }, me), Is.EqualTo(new Vec3(0, 0, 90)), "450 into 0..359");
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(0, 0, -90.7) }, me), Is.EqualTo(new Vec3(0, 0, 89)), "89.3: the whole degrees");
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(0, 0, -200.5) }, me), Is.EqualTo(new Vec3(0, 0, 340)), "-20.5 -> -20 -> 340");
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(-10, 370, 180) }, me), Is.EqualTo(new Vec3(350, 10, 0)), "every axis normalized");
        Assert.That(TaxiStationAction.CallRotation(new[] { new Vec3(0, 0, 0), new Vec3(0, 0, 45) }, me), Is.EqualTo(new Vec3(0, 0, 225)), "the last station wins");
        Assert.That(TaxiStationAction.CallRotation(Array.Empty<Vec3>(), new Vec3(0, 0, 400)), Is.EqualTo(new Vec3(0, 0, 400)), "no station: the player's own, as it is");
    }

    [Test]
    public void OnlyIdleEmotionRideAndCoupleEmotionMayCall()
    {
        foreach (int s in new[] { 1, 0xb, 0xf, 0x21, 0x3a })
        {
            Assert.That(OwnPcState.CanEnterCall(0x25, s, -1), Is.True, $"0x{s:x}");
            Assert.That(OwnPcState.CanEnterCall(0x2a, s, 7), Is.True, $"0x{s:x}: the sub 7 refusal is the taxi call's only");
            Assert.That(OwnPcState.CanEnterCall(0x25, s, 7), Is.False, $"0x{s:x} sub 7");
        }
        foreach (int s in new[] { 0x20, 2, 5, 6, 0x10, 27, 0x25, 0x2a, 0xc, -1 })
            Assert.That(OwnPcState.CanEnterCall(0x25, s, -1), Is.False, $"0x{s:x}");
    }
}

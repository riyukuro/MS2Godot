using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Trigger types 0x17-0x19 random-target effects (<see cref="TriggerObjects.ReadRandomTargetEffect"/>,
/// worldservice_1.cpp:8894-8924; <see cref="RandomTargetEffectController"/>, randomtargeteffect.cpp:253-380).
/// </summary>
public class RandomTargetEffectTests
{
    sealed class FakeHost : IRandomTargetEffectHost
    {
        public readonly Dictionary<int, (string Effect, bool Visible)> Active = new();
        public readonly List<string> Log = new();

        public void Create(int objectId, string effectName)
        {
            Active[objectId] = (effectName, false);
            Log.Add($"create:{objectId}:{effectName}");
        }

        public void SetVisible(int objectId, bool visible)
        {
            if (Active.TryGetValue(objectId, out var cur)) Active[objectId] = (cur.Effect, visible);
            Log.Add($"vis:{objectId}:{(visible ? 1 : 0)}");
        }

        public void Destroy(int objectId)
        {
            Active.Remove(objectId);
            Log.Add($"destroy:{objectId}");
        }
    }

    [Test]
    public void TriggerTypes0x17To0x19DecodeAndAreNoLongerNotPorted()
    {
        Assert.That(TriggerObjects.NotPorted(TriggerObjects.RandomTargetSequence), Is.False);
        Assert.That(TriggerObjects.NotPorted(TriggerObjects.RandomTargetFlicker), Is.False);
        Assert.That(TriggerObjects.NotPorted(TriggerObjects.RandomTarget3), Is.False);

        var r17 = new ByteReader(Convert.FromHexString("02000000070000000800000002006162"));
        var c17 = TriggerObjects.ReadRandomTargetEffect(TriggerObjects.RandomTargetSequence, r17);
        Assert.That(c17.ObjectIds, Is.EqualTo(new[] { 7, 8 }));
        Assert.That(c17.EffectName, Is.EqualTo("ab"));
        Assert.That(r17.Available, Is.EqualTo(0));

        var r18 = new ByteReader(Convert.FromHexString("010000000900000002006364"));
        var c18 = TriggerObjects.ReadRandomTargetEffect(TriggerObjects.RandomTargetFlicker, r18);
        Assert.That(c18.ObjectIds, Is.EqualTo(new[] { 9 }));
        Assert.That(c18.EffectName, Is.EqualTo("cd"));
        Assert.That(r18.Available, Is.EqualTo(0));

        var r19 = new ByteReader(Array.Empty<byte>());
        var c19 = TriggerObjects.ReadRandomTargetEffect(TriggerObjects.RandomTarget3, r19);
        Assert.That(c19.ObjectIds, Is.Empty);
        Assert.That(c19.EffectName, Is.EqualTo(""));
    }

    [Test]
    public void SequenceFlickerAndStopFollowClientTimings()
    {
        var host = new FakeHost();
        var ctrl = new RandomTargetEffectController { Host = host };

        // Mode 1: sequence over [10, 20], 300 ms interval
        ctrl.StartSequence(new[] { 10, 20 }, "fx_seq.xml", 1000);
        Assert.That(ctrl.Mode, Is.EqualTo(1));
        Assert.That(host.Active[10], Is.EqualTo(("fx_seq.xml", false)));
        Assert.That(host.Active[20], Is.EqualTo(("fx_seq.xml", false)));

        // <= 300 ms: no step yet
        ctrl.Update(1300);
        Assert.That(host.Active[10].Visible, Is.False);

        // > 300 ms: shows index 0 (id 10), advances index to 1
        ctrl.Update(1301);
        Assert.That(host.Active[10].Visible, Is.True);
        Assert.That(host.Active[20].Visible, Is.False);
        Assert.That(ctrl.Index, Is.EqualTo(1));

        // Next > 300 ms: shows index 1 (id 20), wraps index to 0
        ctrl.Update(1602);
        Assert.That(host.Active[10].Visible, Is.False);
        Assert.That(host.Active[20].Visible, Is.True);
        Assert.That(ctrl.Index, Is.EqualTo(0));

        // Mode 2: flicker hides mode-1 targets, spawns flicker effect on [20], shows after > 100 ms
        ctrl.StartFlicker(new[] { 20 }, "fx_pick.xml", 2000);
        Assert.That(ctrl.Mode, Is.EqualTo(2));
        Assert.That(host.Active[20], Is.EqualTo(("fx_pick.xml", false)));
        ctrl.Update(2100);
        Assert.That(host.Active[20].Visible, Is.False);
        ctrl.Update(2101);
        Assert.That(host.Active[20].Visible, Is.True);

        // Stop destroys effects and resets state
        ctrl.Stop(2500);
        Assert.That(ctrl.Mode, Is.EqualTo(0));
        Assert.That(host.Active, Is.Empty);
    }

    [Test]
    public void ReEnteringStartSequenceOrStartFlickerWithoutStopDestroysPriorEffects()
    {
        var host = new FakeHost();
        var ctrl = new RandomTargetEffectController { Host = host };

        ctrl.StartSequence(new[] { 10, 20 }, "fx_a", 1000);
        Assert.That(host.Active.Keys, Is.EquivalentTo(new[] { 10, 20 }));

        // Second StartSequence without Stop must destroy 10 and 20 so they do not leak in host
        ctrl.StartSequence(new[] { 30 }, "fx_b", 1200);
        Assert.That(host.Active.Keys, Is.EquivalentTo(new[] { 30 }));
        Assert.That(host.Log, Does.Contain("destroy:10"));
        Assert.That(host.Log, Does.Contain("destroy:20"));

        // Second StartFlicker without Stop must destroy prior flicker targets
        ctrl.StartFlicker(new[] { 40, 50 }, "fx_c", 1300);
        ctrl.StartFlicker(new[] { 60 }, "fx_d", 1400);
        Assert.That(host.Active.ContainsKey(40), Is.False);
        Assert.That(host.Active.ContainsKey(50), Is.False);
        Assert.That(host.Log, Does.Contain("destroy:40"));
        Assert.That(host.Log, Does.Contain("destroy:50"));

        ctrl.Stop(1500);
        Assert.That(host.Active, Is.Empty);
    }

    [Test]
    public void FieldChangeResetClearsAllStateAndStopsTickingOnNextFieldHost()
    {
        var oldHost = new FakeHost();
        var ctrl = new RandomTargetEffectController { Host = oldHost };

        ctrl.StartSequence(new[] { 10, 20, 30 }, "fx_seq.xml", 1000);
        ctrl.Update(1301);
        Assert.That((ctrl.Mode, ctrl.Index, ctrl.Toggle), Is.EqualTo((1, 1, true)));
        Assert.That(ctrl.SequenceIds, Is.EqualTo(new[] { 10, 20, 30 }));
        Assert.That(ctrl.SequenceEffect, Is.EqualTo("fx_seq.xml"));

        // Field transition resets controller (WorldService::LoadMap worldservice_1.cpp:3324) before binding the new field host
        ctrl.Stop(0);
        var newHost = new FakeHost();
        ctrl.Host = newHost;

        Assert.That((ctrl.Mode, ctrl.Index, ctrl.Toggle), Is.EqualTo((0, 0, false)));
        Assert.That(ctrl.SequenceIds, Is.Empty);
        Assert.That(ctrl.FlickerIds, Is.Empty);
        Assert.That(ctrl.SequenceEffect, Is.EqualTo(""));
        Assert.That(ctrl.FlickerEffect, Is.EqualTo(""));
        Assert.That(oldHost.Active, Is.Empty);

        // Ticking in the new field must be a no-op
        ctrl.Update(2000);
        ctrl.Update(3000);
        Assert.That((ctrl.Mode, ctrl.Index, ctrl.Toggle), Is.EqualTo((0, 0, false)));
        Assert.That(newHost.Log, Is.Empty);
    }
}

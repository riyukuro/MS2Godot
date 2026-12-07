using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GameEventManagerCli's per-name count of held events (gameeventmanagercli.cpp): Add (@0x140ceb730, :211) holds an id not
/// held yet and counts its name, Remove (@0x140ceb880, :225) counts it down, Update (kind 3) replaces the held event of an
/// id; IsEnabled (@0x140cead80, :121) is a count above 0. The festival item's use reads it.
/// </summary>
public class GameEventStatesTests
{
    static GameEventMessage M(byte kind, (int, string)[] names, params int[] removed) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), removed, false) { Names = names };

    [Test]
    public void ANameIsEnabledWhileOneOfItsEventsIsHeld()
    {
        var s = new GameEventStates();
        Assert.That(s.IsEnabled("Festival"), Is.False);
        s.Apply(M(0, new[] { (41, "Festival"), (42, "Festival"), (77, "FinishPayback") }));
        s.Apply(M(1, new[] { (41, "Festival") }));
        Assert.That((s.IsEnabled("Festival"), s.IsEnabled("FinishPayback"), s.IsEnabled(null)), Is.EqualTo((true, true, false)));
        s.Apply(M(2, Array.Empty<(int, string)>(), 41));
        Assert.That(s.IsEnabled("Festival"), Is.True, "an id held twice counts once: 42 still holds it");
        s.Apply(M(2, Array.Empty<(int, string)>(), 42, 99));
        Assert.That(s.IsEnabled("Festival"), Is.False, "both removed; an unknown id changes nothing");
        s.Apply(M(3, new[] { (77, "Festival") }));
        Assert.That((s.IsEnabled("Festival"), s.IsEnabled("FinishPayback")), Is.EqualTo((true, false)), "the update replaces id 77's event");
        s.Apply(M(3, new[] { (999, "GhostEvent") }));
        Assert.That(s.IsEnabled("GhostEvent"), Is.False, "an update of an id not held holds nothing");
        s.Clear();
        Assert.That(s.IsEnabled("Festival"), Is.False);
    }

    [Test]
    public void HasAnswersForAHeldIdNotAName()
    {
        // GameEventManagerCli::Find (the type 2 require of CAchieve::CheckRequire, achievecondition.cpp:266)
        var s = new GameEventStates();
        Assert.That(s.Has(41), Is.False);
        s.Apply(M(0, new[] { (41, "Festival") }));
        Assert.That((s.Has(41), s.Has(42)), Is.EqualTo((true, false)));
        s.Apply(M(2, Array.Empty<(int, string)>(), 41));
        Assert.That(s.Has(41), Is.False);
        s.Apply(M(0, new[] { (41, "Festival") }));
        s.Clear();
        Assert.That(s.Has(41), Is.False);
    }
}

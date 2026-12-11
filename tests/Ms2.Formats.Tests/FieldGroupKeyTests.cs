using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The field draw groups' keys (game/scripts/FieldGroupKey.cs, FieldBuilder.Group): the copies of one lamp model the
/// path tracer carries as traced lights draw apart from those its cap left out, so only the traced copies leave their lit
/// parts' emission off the paths' bounces.</summary>
public class FieldGroupKeyTests
{
    [Test]
    public void TracedAndCapDroppedCopiesOfOneLampGroupApart()
    {
        // two copies of one lamp model (same art emission), far apart; the tracer's cap takes one
        var emit = new[] { 1f, 0.8f, 0.5f };
        var copies = new[]
        {
            new NightLamps.Lamp(new Vec3(0, 0, 300), 400, Size: 20, Emit: emit, Surface: 100),
            new NightLamps.Lamp(new Vec3(5000, 0, 300), 400, Size: 20, Emit: emit, Surface: 100),
        };
        var traced = NightLamps.Traced(new FieldLightSet(), copies, 1);
        Assert.That(traced, Has.Count.EqualTo(1));
        var groups = new Dictionary<string, List<int>>();
        for (int i = 0; i < copies.Length; i++)
        {
            var key = FieldGroupKey.Of("lamp_model", false, 0, traced.Contains(copies[i]), frozen: true);
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
            list.Add(i);
        }
        Assert.That(groups, Has.Count.EqualTo(2), "one group per kind of copy");
        Assert.That(groups.Keys.Count(FieldGroupKey.IsTraced), Is.EqualTo(1), "one flagged group, one unflagged");
        Assert.That(groups.Keys.All(FieldGroupKey.IsFrozen), Is.True, "the frozen suffix still ends the key");
        Assert.That(groups.Single(g => FieldGroupKey.IsTraced(g.Key)).Value, Is.EqualTo(new[] { 0 }), "the cap's pick");
    }

    [Test]
    public void EverySuffixReadsBack()
    {
        var key = FieldGroupKey.Of("m", true, 5, true, true);
        Assert.That(FieldGroupKey.IsNotReceiving(key) && FieldGroupKey.IsTraced(key) && FieldGroupKey.IsFrozen(key), Is.True);
        Assert.That(key, Does.Contain(FieldGroupKey.LightOff + "5"));
        var plain = FieldGroupKey.Of("m", false, 0, false, false);
        Assert.That(plain, Is.EqualTo("m"));
        Assert.That(FieldGroupKey.IsNotReceiving(plain) || FieldGroupKey.IsTraced(plain) || FieldGroupKey.IsFrozen(plain), Is.False);
    }
}

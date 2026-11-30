using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary><see cref="AlphaFade"/> (GameObject::vfunc_40 through StartAlphaAnimation's linear keys) and
/// <see cref="NpcSpawnFade"/> (CNpc::vfunc_12, OnFieldRemoveNpc, WorldService's timed list).</summary>
public class NpcSpawnFadeTests
{
    [Test] public void TheSpawnFadeGoesFrom0To1InHalfASecond()
    {
        var f = AlphaFade.In(10);
        Assert.That(f.Alpha(10), Is.EqualTo(0f));
        Assert.That(f.Alpha(10.25), Is.EqualTo(0.5f).Within(1e-5));
        Assert.That(f.Alpha(10.5), Is.EqualTo(1f));
        Assert.That(f.Alpha(11), Is.EqualTo(1f), "the controller holds the last key");
        Assert.That(f.Alpha(9), Is.EqualTo(0f));
    }

    [Test] public void TheRemovalFadeGoesFrom1To0()
    {
        var f = AlphaFade.Out(0);
        Assert.That(f.Alpha(0), Is.EqualTo(1f));
        Assert.That(f.Alpha(0.125), Is.EqualTo(0.75f).Within(1e-5));
        Assert.That(f.Alpha(0.5), Is.EqualTo(0f));
    }

    [Test] public void AFadeIsOverOnlyPastItsEnd()
    {
        var f = AlphaFade.In(1);
        Assert.That(f.Over(1.5), Is.False, "vfunc_2 ends it when now > the end time");
        Assert.That(f.Over(1.5001), Is.True);
    }

    [Test] public void OnlyARowWith0KeepsTheNpcFromFading()
    {
        Assert.That(NpcSpawnFade.Fades(1), Is.True);
        Assert.That(NpcSpawnFade.Fades(0), Is.False);
        Assert.That(NpcSpawnFade.Fades(2), Is.True, "any value but 0 (the tests are != 0)");
    }

    [Test] public void ARemovedBodyStaysHalfASecond()
    {
        Assert.That(NpcSpawnFade.Expired(5, 5.5), Is.False);
        Assert.That(NpcSpawnFade.Expired(5, 5.51), Is.True);
    }
}

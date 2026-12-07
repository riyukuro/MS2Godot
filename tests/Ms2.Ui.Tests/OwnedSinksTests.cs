using System;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class OwnedSinksTests
{
    class Session { public Action<int> Sink; }

    [Test]
    public void AReleasedSceneClearsItsCallbackAndNeverANewerScenes()
    {
        var s = new Session();
        var first = new OwnedSinks();
        Action<int> a = _ => { };
        first.Own(v => s.Sink = v, () => s.Sink, a);
        Assert.That(s.Sink, Is.SameAs(a));
        first.ReleaseAll();
        Assert.That(s.Sink, Is.Null, "the freed scene's callback is gone");

        // the next scene is built before the old one leaves the tree
        var old = new OwnedSinks();
        old.Own(v => s.Sink = v, () => s.Sink, a);
        var next = new OwnedSinks();
        Action<int> b = _ => { };
        next.Own(v => s.Sink = v, () => s.Sink, b);
        old.ReleaseAll();
        Assert.That(s.Sink, Is.SameAs(b), "the old scene's exit keeps the new scene's callback");
        next.ReleaseAll();
        Assert.That(s.Sink, Is.Null);
    }
}

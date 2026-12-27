using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class WeakCacheTests
{
    /// <summary>Two workers that build windows from the same library at once: it is read one time.</summary>
    [Test]
    public void TwoThatAskAtOnceGetOneMaking()
    {
        var cache = new WeakCache<object>(TimeSpan.FromMinutes(1));
        int made = 0;
        using var begun = new ManualResetEventSlim();
        object Make(string key)
        {
            Interlocked.Increment(ref made);
            begun.Set();
            Thread.Sleep(100);
            return new object();
        }
        var first = Task.Run(() => cache.Get("library", Make));
        Assert.That(begun.Wait(10000), Is.True);
        var second = Task.Run(() => cache.Get("library", Make));
        Assert.That(cache.Get("another", static _ => "made meanwhile"), Is.EqualTo("made meanwhile"), "another key does not wait");
        Assert.That(second.Result, Is.SameAs(first.Result));
        Assert.That(made, Is.EqualTo(1));
    }

    [Test]
    public void WhatFailedOrIsMissingIsAskedAgain()
    {
        var cache = new WeakCache<object>(TimeSpan.FromMinutes(1));
        Assert.That(cache.Get("a", static _ => null), Is.Null);
        Assert.Throws<IOException>(() => cache.Get("a", static _ => throw new IOException()));
        var kept = new object();
        Assert.That(cache.Get("a", _ => kept), Is.SameAs(kept));
        Assert.That(cache.Get("a", static _ => throw new IOException()), Is.SameAs(kept));
    }

    /// <summary>A collection between two asks does not make it again, and once nobody has asked for a while it is let go.</summary>
    [Test]
    public void ItStaysForAWhileAndIsThenLetGo()
    {
        var slow = new WeakCache<object>(TimeSpan.FromMinutes(1));
        Assert.That(MadeAgain(slow), Is.False);
        var quick = new WeakCache<object>(TimeSpan.FromMilliseconds(20));
        Assert.That(() => MadeAgain(quick), Is.True.After(10000, 50));

        static bool MadeAgain(WeakCache<object> cache)
        {
            Ask(cache);
            Thread.Sleep(60);
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            return Ask(cache);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static bool Ask(WeakCache<object> cache)
        {
            bool made = false;
            cache.Get("library", _ => { made = true; return new object(); });
            return made;
        }
    }
}

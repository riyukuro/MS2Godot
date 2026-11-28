using System;
using NUnit.Framework;

namespace Ms2Godot.Tests;

[TestFixture]
public class FixtureReleaseTests
{
    sealed class Holder : IDisposable
    {
        public bool Disposed;
        public void Dispose() => Disposed = true;
    }

    static class Statics
    {
        public static Holder Mine;
        public static readonly Holder Fixed = new();
        public static int Count = 3;
        public static readonly PerDataSet<Holder> PerSet = new();
    }

    [Test]
    public void ReleaseNullsTheStaticFieldsAndNeverDisposes()
    {
        var shared = new Holder();
        Statics.Mine = shared; // stands for an instance the product code also hands out (the session's pack set)
        FixtureReleaseAttribute.Release(typeof(Statics));
        Assert.That(Statics.Mine, Is.Null, "the fixture's reference is dropped");
        Assert.That(shared.Disposed, Is.False, "a shared instance stays usable");
        Assert.That(Statics.Fixed, Is.Not.Null, "readonly fields are left alone");
        Assert.That(Statics.Count, Is.EqualTo(3), "value-type fields are left alone");
    }

    [Test]
    public void ReleaseEmptiesAReadonlyPerDataSetField()
    {
        var slots = Statics.PerSet;
        slots.Value = new Holder();
        FixtureReleaseAttribute.Release(typeof(Statics));
        Assert.That(Statics.PerSet, Is.SameAs(slots), "the readonly holder stays");
        Assert.That(Statics.PerSet.Value, Is.Null, "what it held is dropped");
    }
}

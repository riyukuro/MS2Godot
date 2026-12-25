using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>When a field load compacts the heap (LoadMemory): when memory has grown since the last time, or there is little of it.</summary>
public class LoadMemoryTests
{
    const long MB = 1L << 20, GB = 1L << 30;
    static LoadMemory.State Pc(long heapMb, long residentMb = 2000, long freeMb = 8192) => new(heapMb * MB, residentMb * MB, 16 * GB, freeMb * MB, false);

    [Test]
    public void TheFirstLoadAlwaysCollects() => Assert.That(LoadMemory.Collects(Pc(100), null), Is.True);

    [TestCase(500, 500, false)]
    [TestCase(500, 1011, false)]
    [TestCase(500, 1012, true)]
    [TestCase(500, 300, false)]
    public void TheHeapMayGrowByItsRoom(long after, long now, bool collects) => Assert.That(LoadMemory.Collects(Pc(now), Pc(after)), Is.EqualTo(collects));

    [Test]
    public void TheWholeProcessMayGrowByTwice()
    {
        Assert.That(LoadMemory.Collects(Pc(500, 3023), Pc(500)), Is.False);
        Assert.That(LoadMemory.Collects(Pc(500, 3024), Pc(500)), Is.True);
    }

    [TestCase(32768, 512)]
    [TestCase(8192, 512)]
    [TestCase(6144, 384)]
    [TestCase(1024, 256)]
    [TestCase(0, 256)]   // not known
    public void LessFreeMemoryLeavesLessRoom(long freeMb, long roomMb) => Assert.That(LoadMemory.Room(Pc(500, 2000, freeMb)), Is.EqualTo(roomMb * MB));

    const string MemInfo = "MemTotal:        8050000 kB\nMemFree:          180000 kB\nMemAvailable:    3500000 kB\nBuffers:           90000 kB\nSwapFree:       60000000 kB\n";

    [Test]
    public void LinuxAndAndroidSayWhatIsAvailable()
    {
        // a healthy machine whose file cache fills the unused RAM; its swap is no RAM
        Assert.That(LoadMemory.FreeRam(180000L << 10, MemInfo), Is.EqualTo(3500000L << 10));
        Assert.That(LoadMemory.FreeRam(180000L << 10, MemInfo.Replace("\n", "\r\n")), Is.EqualTo(3500000L << 10));
    }

    [Test]
    public void WindowsSaysItsFreePhysicalMemory()
    {
        Assert.That(LoadMemory.FreeRam(700 * MB, null), Is.EqualTo(700 * MB));
        Assert.That(LoadMemory.FreeRam(-1, null), Is.Zero);
    }

    [TestCase("")]
    [TestCase("MemTotal: 8050000 kB\nMemFree: 180000 kB\n")]
    [TestCase("MemAvailable: many kB\n")]
    [TestCase("MemAvailable:")]
    public void WhatIsNotSaidIsNotKnown(string memInfo) => Assert.That(LoadMemory.FreeRam(180000L << 10, memInfo), Is.Zero);

    [Test]
    public void UnderPressureEveryLoadCollects()
    {
        Assert.That(LoadMemory.Collects(Pc(500, 2000, 2000), Pc(500)), Is.True);
        Assert.That(LoadMemory.Collects(Pc(500, 2000, 2100), Pc(500)), Is.False);
        // a big machine is short at 2 GB too, not at an eighth
        Assert.That(LoadMemory.Collects(new(500 * MB, 2 * GB, 64 * GB, 4 * GB, false), Pc(500)), Is.False);
    }

    [TestCase(5700, true)]
    [TestCase(7600, true)]
    [TestCase(11300, false)]
    public void APhoneWithLittleMemoryCollectsAtEveryLoad(long physicalMb, bool collects)
    {
        var s = new LoadMemory.State(400 * MB, GB, physicalMb * MB, 4 * GB, true);
        Assert.That(LoadMemory.Collects(s, s), Is.EqualTo(collects));
        Assert.That(LoadMemory.Collects(s with { Mobile = false }, s), Is.False);
    }

    [Test]
    public void TheLevelDoesNotGoUpWithEachCollection()
    {
        var first = LoadMemory.Least(Pc(560, 2500), null);
        Assert.That(first.Heap, Is.EqualTo(560 * MB));
        var second = LoadMemory.Least(Pc(710, 2400), first);
        Assert.That((second.Heap, second.Resident), Is.EqualTo((560 * MB, 2400 * MB)));
    }
}

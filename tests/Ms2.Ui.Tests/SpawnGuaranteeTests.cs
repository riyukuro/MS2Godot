using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CFieldMetaTable's guaranteed npc spawns (fieldmetatable.cpp:718-774) as the LegionBattle packet fills them
/// (OnLegionBattle, scenestategame.cpp:8480-8507), and the clock text the world map and the dictionary show.</summary>
[NonParallelizable]   // sets the process-wide CMsTime zone
public class SpawnGuaranteeTests
{
    static LegionBattle Packet(byte mode, params SpawnGuarantee[] rows) => new(mode, rows, 0);

    [Test]
    public void ModeZeroSetsEveryRowWithoutClearingTheOthers()
    {
        var g = new SpawnNpcGuarantees();
        g.Apply(Packet(LegionBattle.Set, new SpawnGuarantee(1018, 23000094, 500)));
        g.Apply(Packet(LegionBattle.Replace, new SpawnGuarantee(1000, 23000013, 100), new SpawnGuarantee(1010, 23000024, 200)));
        Assert.That(g.Count, Is.EqualTo(3), "mode 0 only sets rows; the earlier row stays");
        Assert.That(g.Find(23000013), Is.EqualTo(100));
        Assert.That(g.Find(23000024), Is.EqualTo(200));
        Assert.That(g.Find(23000094), Is.EqualTo(500));
        Assert.That(g.Find(23000001), Is.Null, "a boss with no row has no time");
    }

    [Test]
    public void ModeOneUpdatesAKnownKeysTimeButKeepsItsNpc()
    {
        var g = new SpawnNpcGuarantees();
        g.Apply(Packet(LegionBattle.Set, new SpawnGuarantee(1000, 23000013, 100)));
        g.Apply(Packet(LegionBattle.Set, new SpawnGuarantee(1000, 23000094, 300)));
        Assert.That(g.Find(23000013), Is.EqualTo(300), "SetSpawnNpcGuarantee only sets the time of a known key");
        Assert.That(g.Find(23000094), Is.Null);
    }

    [Test]
    public void ModeTwoRemovesTheKeyAndOtherModesDoNothing()
    {
        var g = new SpawnNpcGuarantees();
        g.Apply(Packet(LegionBattle.Replace, new SpawnGuarantee(1000, 23000013, 100), new SpawnGuarantee(1018, 23000094, 500)));
        g.Apply(new LegionBattle(LegionBattle.Remove, Array.Empty<SpawnGuarantee>(), 1000));
        Assert.That(g.Find(23000013), Is.Null);
        Assert.That(g.Find(23000094), Is.EqualTo(500));
        g.Apply(new LegionBattle(LegionBattle.Remove, Array.Empty<SpawnGuarantee>(), 4242));   // an unknown key
        g.Apply(new LegionBattle(3, new[] { new SpawnGuarantee(1, 2, 3) }, 1018));
        Assert.That(g.Count, Is.EqualTo(1));
    }

    [Test]
    public void TheFirstRowInKeyOrderWins()
    {
        var g = new SpawnNpcGuarantees();
        g.Set(2000, 23000013, 900);
        g.Set(1000, 23000013, 100);
        Assert.That(g.Find(23000013), Is.EqualTo(100), "the CRBMap walks its keys in order (FUN_1406fc6d0)");
    }

    [Test]
    public void TheClockIsTheServerZonesHourAndMinute()
    {
        var zone = MsTime.Save();
        try
        {
            MsTime.SetTimeZone(-32400, 0);                                  // KST
            long t = new DateTimeOffset(2026, 12, 3, 23, 5, 0, TimeSpan.Zero).ToUnixTimeSeconds();
            Assert.That(SpawnNpcGuarantees.Clock(t), Is.EqualTo("08:05"));
            string MonthDay(int m, int d) => $"{m}/{d}";
            long now = new DateTimeOffset(2026, 12, 3, 16, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();   // 12/4 01:00 KST
            Assert.That(SpawnNpcGuarantees.ClockOrDay(t, now, MonthDay), Is.EqualTo("08:05"), "the same server day");
            Assert.That(SpawnNpcGuarantees.ClockOrDay(t, now - 3 * 3600, MonthDay), Is.EqualTo("12/4"), "another day: month/day");
        }
        finally { MsTime.Restore(zone); }
    }
}

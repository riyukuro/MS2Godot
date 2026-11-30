using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// <see cref="AttackSpeedRate"/>: calc_npc_asiR of the client chunk (Data/lua/Precompiled.m2d luapack64.o, source lines 117-123),
/// the values read with lua5.1 on the chunk for the same inputs (the float sequence speed pushed as a double), returned as a
/// float; and GetMotionSpeedScale's move type 3 bypass (stateskill.cpp:1250-1252).
/// </summary>
public class AttackSpeedRateTests
{
    [TestCase(100, 1f, 1f)]
    [TestCase(100, 1.5f, 1.5f)]
    [TestCase(150, 1.2f, 1.80000007f)]
    [TestCase(250, 0.8f, 2.00000003f)]
    [TestCase(1000, 3f, 30f)]
    [TestCase(0, 1f, 0.1f)]
    [TestCase(5, 1f, 0.1f)]
    [TestCase(10, 1f, 0.1f)]
    [TestCase(100, 0.05f, 0.1f)]
    public void TheNpcRateIsTheChunksCalcNpcAsiR(long asp, float seq, float lua) =>
        Assert.That(AttackSpeedRate.Npc(asp, seq), Is.EqualTo(lua));

    [Test] public void MoveTypeThreePlaysAtTheSequenceSpeedAsIs()
    {
        Assert.That(AttackSpeedRate.NpcMotion(200, 0.05f, 3), Is.EqualTo(0.05f));
        Assert.That(AttackSpeedRate.NpcMotion(200, 0.05f, 2), Is.EqualTo(0.1f));
        Assert.That(AttackSpeedRate.NpcMotion(200, 1.5f, 0), Is.EqualTo(3f));
    }
}

using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>SkillDamage mode 6 (OnSplashDamage, scenestategame.cpp:5730). Each target is an int id, a byte hit count, 3 shorts
/// and 3 floats, then the hits. CSplashDamageRecord::Init (skillrecord.cpp:677) takes the shorts as the record's position and
/// the floats as its direction, the same order as mode 5.</summary>
public class SkillDamageMode6Tests {
    static byte[] Packet() {
        var w = new ByteWriter();
        w.WriteByte(6);
        w.WriteLong(0);            // the skill uid
        w.WriteInt(70000023);      // the skill id
        w.WriteShort(1);           // the level
        w.WriteByte(1);            // one target
        w.WriteInt(4242);
        w.WriteByte(1);            // one hit
        w.WriteShort(-1200); w.WriteShort(300); w.WriteShort(1501);
        w.WriteFloat(0.5f); w.WriteFloat(-0.25f); w.WriteFloat(1f);
        w.WriteByte(0); w.WriteLong(-17);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    [Test] public void Mode6TargetKeepsTheShortPositionAndTheFloatDirection() {
        var r = new ByteReader(Packet());
        var d = SkillDamage.Read(r);
        Assert.That((d.Mode, d.SkillId, d.Level), Is.EqualTo((6, 70000023, (short) 1)));
        Assert.That(d.Targets, Has.Count.EqualTo(1));
        var t = d.Targets[0];
        Assert.That(t.TargetId, Is.EqualTo(4242));
        Assert.That(t.Origin, Is.EqualTo(new Vector3S(-1200, 300, 1501)));
        Assert.That(t.Direction, Is.EqualTo(new System.Numerics.Vector3(0.5f, -0.25f, 1f)));
        Assert.That(t.Hits, Is.EqualTo(new[] { new Hit(0, -17) }));
        Assert.That(r.Available, Is.EqualTo(0));
    }
}

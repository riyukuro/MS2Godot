using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The Fishing packet's modes (CFishingManager::FUN_140cd9840 @0x140cd9840, fishingmanager.cpp:546: the book's modes 7 and 8 and the HUD's others), StateFishingData
/// (OnStateFishingData @0x14173b080) and the sends of the manager: the op on both profiles and each body.</summary>
public class FishingPacketTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test] public void ListReadsTheCountAndFourIntsPerFish() {
        var r = R(w => { w.WriteByte(7); w.WriteInt(2);
            w.WriteInt(20000001); w.WriteInt(5); w.WriteInt(2); w.WriteInt(130);
            w.WriteInt(20000002); w.WriteInt(1); w.WriteInt(0); w.WriteInt(40); });
        var m = (FishingMessage.List) FishingMessage.Read(r);
        Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(m.Fishes, Is.EqualTo(new[] { new FishingMessage.Record(20000001, 5, 2, 130), new FishingMessage.Record(20000002, 1, 0, 40) }));
    }

    [Test] public void ResultReadsTheRecordOnlyOnSuccess() {
        var ok = R(w => { w.WriteByte(8); w.WriteInt(7); w.WriteInt(99); w.WriteByte(1); w.WriteByte(0);
            w.WriteInt(7); w.WriteInt(3); w.WriteInt(1); w.WriteInt(99); });
        var m = (FishingMessage.Result) FishingMessage.Read(ok);
        Assert.That(ok.Available, Is.EqualTo(0));
        Assert.That((m.FishId, m.Size, m.Success, m.Auto, m.Fish), Is.EqualTo((7u, 99u, true, false, (FishingMessage.Record?) new FishingMessage.Record(7, 3, 1, 99))));
        var miss = R(w => { w.WriteByte(8); w.WriteInt(7); w.WriteInt(99); w.WriteByte(0); w.WriteByte(1); });
        var f = (FishingMessage.Result) FishingMessage.Read(miss);
        Assert.That((f.Success, f.Auto, f.Fish), Is.EqualTo((false, true, (FishingMessage.Record?) null)));
    }

    [Test] public void TrailingBytesAreIgnored() {
        // the client has no end check in OnFishing
        Assert.That(FishingMessage.Read(R(w => { w.WriteByte(7); w.WriteInt(0); w.WriteByte(1); })), Is.InstanceOf<FishingMessage.List>());
    }

    [Test] public void TheFishingOpIsTheClientsRecvOp() {
        Assert.That((ushort) Inbound.Fishing, Is.EqualTo(0xC4));   // commonfiles/opcodes.h:203; 0x73 is Liftable (:123)
    }


    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void TheOpsAreTheClientsOnBothProfiles()
    {
        Assert.That((ushort)Inbound.StateFishingData, Is.EqualTo(0xFA));
        Assert.That(RcLane.Gms2Inbound(Inbound.StateFishingData), Is.EqualTo((ushort)0xFC));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Fishing), Is.EqualTo((ushort)0x73));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Fishing), Is.EqualTo((ushort)0x74));
    }

    [Test]
    public void ModeZeroPrepareReadsTheRodUid()
        => Assert.That(FishingPacket(w => { w.WriteByte(0); w.WriteLong(0x1234567890L); }), Is.EqualTo(new FishingMessage.Prepare(0x1234567890L)));

    static FishingMessage FishingPacket(Action<ByteWriter> f) => FishingMessage.Read(R(f));

    [Test]
    public void ModeOneStopsAndModeTwoReadsAShortErrorCode()
    {
        Assert.That(FishingPacket(w => w.WriteByte(1)), Is.EqualTo(new FishingMessage.Stop()));
        Assert.That(FishingPacket(w => { w.WriteByte(2); w.WriteShort(9); }), Is.EqualTo(new FishingMessage.Error(9)));
    }

    [Test]
    public void ModeThreeReadsTheMasteryGain()
    {
        var m = FishingPacket(w => { w.WriteByte(3); w.WriteInt(20000001); w.WriteInt(55); w.WriteShort(2); w.WriteShort(7); });
        Assert.That(m, Is.EqualTo(new FishingMessage.Mastery(20000001, 55, 2, 7)));
    }

    [Test]
    public void ModeFourReadsTheCubesWithTheAppendFlag()
    {
        var m = (FishingMessage.Cubes)FishingPacket(w =>
        {
            w.WriteByte(4); w.WriteByte(1); w.WriteInt(2);
            for (int i = 0; i < 2; i++) { w.WriteInt(100 + i); w.WriteInt(20000000 + i); w.WriteInt(30 + i); w.WriteInt(4000 + i); w.WriteShort((short)(i + 1)); }
        });
        Assert.That(m.Append, Is.True);
        Assert.That(m.Items, Is.EqualTo(new[]
        {
            new FishingMessage.Cube(100, 20000000, 30, 4000, 1),
            new FishingMessage.Cube(101, 20000001, 31, 4001, 2),
        }));
    }

    [Test]
    public void ModeFiveReadsRewardItemsWithAShortAmount()
    {
        var m = (FishingMessage.CatchItems)FishingPacket(w =>
        {
            w.WriteByte(5); w.WriteInt(2);
            w.WriteInt(30000001); w.WriteShort(3);
            w.WriteInt(90000001); w.WriteShort(500);
        });
        Assert.That(m.Rewards, Is.EqualTo(new[] { (30000001, 3), (90000001, 500) }));
    }

    [Test]
    public void ModeSixReadsThePrizeFish()
        => Assert.That(FishingPacket(w => { w.WriteByte(6); w.WriteUnicodeString("Angler"); w.WriteInt(20000005); w.WriteInt(12); }),
            Is.EqualTo(new FishingMessage.PrizeFish("Angler", 20000005, 12)));

    [Test]
    public void ModeNineIsTheBiteAndTenTheAutoFlag()
    {
        Assert.That(FishingPacket(w => { w.WriteByte(9); w.WriteByte(1); w.WriteInt(777); }), Is.EqualTo(new FishingMessage.Bite(true, 777)));
        Assert.That(FishingPacket(w => { w.WriteByte(9); w.WriteByte(0); w.WriteInt(5); }), Is.EqualTo(new FishingMessage.Bite(false, 5)));
        Assert.That(FishingPacket(w => { w.WriteByte(10); w.WriteByte(1); }), Is.EqualTo(new FishingMessage.AutoFishing(true)));
        Assert.That(FishingPacket(w => { w.WriteByte(10); w.WriteByte(0); }), Is.EqualTo(new FishingMessage.AutoFishing(false)));
    }

    [Test]
    public void ModeElevenReadsSevenNumbersPerRow()
    {
        var m = (FishingMessage.Simulate)FishingPacket(w =>
        {
            w.WriteByte(0xb); w.WriteInt(2);
            for (int i = 0; i < 14; i++) w.WriteInt(i + 1);
        });
        Assert.That(m.Rows, Is.EqualTo(new[]
        {
            new FishingMessage.Simulated(1, 2, 3, 4, 5, 6, 7),
            new FishingMessage.Simulated(8, 9, 10, 11, 12, 13, 14),
        }));
    }

    [Test]
    public void AnUnknownModeReadsNothing()
        => Assert.That(FishingPacket(w => w.WriteByte(0x40)), Is.Null);

    [Test]
    public void StateFishingDataIsThreeInts()
    {
        var p = StateFishingDataPacket.Read(R(w => { w.WriteInt(4321); w.WriteInt(0x2d); w.WriteInt(1); }));
        Assert.That(p, Is.EqualTo(new StateFishingDataPacket(4321, 0x2d, 1)));
    }

    [Test]
    public void TheSendsAreTheManagersBodies()
    {
        Assert.That(Bytes(FishingRequest.Cast(0x0102030405060708L)), Is.EqualTo(new byte[] { 0, 8, 7, 6, 5, 4, 3, 2, 1 }));
        Assert.That(Bytes(FishingRequest.Stop()), Is.EqualTo(new byte[] { 1 }));
        Assert.That(Bytes(FishingRequest.Catch(true)), Is.EqualTo(new byte[] { 8, 1 }));
        Assert.That(Bytes(FishingRequest.Catch(false)), Is.EqualTo(new byte[] { 8, 0 }));
        Assert.That(Bytes(FishingRequest.Start(0x030201)), Is.EqualTo(new byte[] { 9, 1, 2, 3, 0 }));
        Assert.That(Bytes(FishingRequest.FailMinigame()), Is.EqualTo(new byte[] { 10 }));
        Assert.That(FishingRequest.Cast(1).Op, Is.EqualTo(Outbound.Fishing));
    }
}

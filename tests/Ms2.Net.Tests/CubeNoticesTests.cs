using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>ResponseCube 9 / 0x16 / 0x18 / 0x1a / 0x28 / 0x29 / 0x3d / 0x47 (CSceneStateGame::OnResponseCube @0x141723670,
/// scenestategame.cpp:10291-10376, :10635-10654, :10821-10834), read after the mode byte.</summary>
public class CubeNoticesTests
{
    static ByteReader Body(params byte[] bytes) => new(bytes);

    static ByteReader Written(Action<ByteWriter> write)
    {
        var w = new ByteWriter();
        write(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    [TestCase((byte)9)]
    [TestCase((byte)0x18)]
    [TestCase((byte)0x28)]
    [TestCase((byte)0x29)]
    public void ErrorOnlyModesReadOneByte(byte mode)
    {
        Assert.That(ResponseCubeErrorOnly.Is(mode), Is.True);
        var r = Body(0x2c);
        var m = ResponseCubeErrorOnly.Read(r, mode);
        Assert.That((m.Mode, m.Error, r.Available), Is.EqualTo((mode, (byte)0x2c, 0)));
    }

    [TestCase((byte)0x16)]
    [TestCase((byte)0x1a)]
    [TestCase((byte)0x3d)]
    [TestCase((byte)0x47)]
    [TestCase((byte)0x14)]
    public void OtherModesAreNotErrorOnly(byte mode) => Assert.That(ResponseCubeErrorOnly.Is(mode), Is.False);

    [Test]
    public void SaleStateReadsPlotBlockStateValue()
    {
        // :10301-10308: i32, i32, u8, i64
        var r = Written(w => { w.WriteInt(1101); w.WriteInt(3); w.WriteByte(2); w.WriteLong(1_700_000_000L); });
        var m = ResponseCubeSaleState.Read(r);
        Assert.That((m.Plot, m.Block, m.State, m.Value, r.Available), Is.EqualTo((1101, 3, (byte)2, 1_700_000_000L, 0)));
    }

    [Test]
    public void ConstructExpReadsTheSubOnlyForError100()
    {
        var over = Body(100, 0);
        Assert.That((ResponseCubeConstructExp.Read(over), over.Available), Is.EqualTo((new ResponseCubeConstructExp(100, 0), 0)));
        var other = Body(7, 1);
        Assert.That((ResponseCubeConstructExp.Read(other), other.Available), Is.EqualTo((new ResponseCubeConstructExp(7, 0), 1)),
            "any other error reads no sub");
    }

    [Test]
    public void ConstructExpShowsOnASubOrTheLoadFlag()
    {
        // :10826-10830: nSub != 0 || FUN_1410d5b00() != 0, both only under error 100
        Assert.That(new ResponseCubeConstructExp(100, 1).Shows(false), Is.True);
        Assert.That(new ResponseCubeConstructExp(100, 0).Shows(true), Is.True);
        Assert.That(new ResponseCubeConstructExp(100, 0).Shows(false), Is.False);
        Assert.That(new ResponseCubeConstructExp(7, 0).Shows(true), Is.False);
    }

    [Test]
    public void TheLoadFlagStartsSetAndTheFieldResetKeepsIt()
    {
        // cubemapinformationservice_3.h:429 f450 = 1; the reset (FUN_1410d0310) does not touch it
        var map = new CubeMapInfo();
        Assert.That(map.ConstructExpNoticeArmed, Is.True);
        map.ConstructExpNoticeArmed = false;
        map.Reset();
        Assert.That(map.ConstructExpNoticeArmed, Is.False);
    }

    [TestCase(1, 0xb89)]
    [TestCase(2, 0xb89)]
    [TestCase(3, 0xb8a)]
    [TestCase(4, 0xb8b)]
    [TestCase(0, 0)]
    [TestCase(5, 0)]
    public void SummonErrorNoticeByType(int type, int notice)
    {
        var r = Written(w => w.WriteInt(type));
        var m = ResponseCubeSummonError.Read(r);
        Assert.That((m.Type, m.Notice, r.Available), Is.EqualTo((type, notice, 0)));
    }
}

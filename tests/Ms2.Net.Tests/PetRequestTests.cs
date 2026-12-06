using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The RequestPet writers (StateSummon::vfunc_8 @0x1417f7b60, MyPC::SendRequestPet @0x14152b800,
/// CPetManager::SendRequestPet @0x140c8b340) and the pet ride-off actions (rideonaction.cpp:514-560).</summary>
public class PetRequestTests
{
    static string Hex(IOutPacket p, Outbound op)
    {
        var w = new ByteWriter();
        p.Write(w);
        Assert.That(p.Op, Is.EqualTo(op));
        return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length));
    }

    [Test]
    public void RequestPetOpcodeMatchesBothTables()
    {
        // commonfiles/opcodes.h:425 SendOp RequestPet = 0x0078; upstream RecvOp RequestPet = 0x79
        Assert.That((ushort)Outbound.RequestPet, Is.EqualTo(0x0078));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestPet), Is.EqualTo((ushort)0x79));
    }

    [Test]
    public void SummonUnsummonTransferAndAttackBytes()
    {
        const long uid = 0x0102030405060708;
        Assert.That(Hex(new PetSummonRequest(uid), Outbound.RequestPet), Is.EqualTo("00" + "0807060504030201"));
        Assert.That(Hex(new PetUnsummonRequest(uid), Outbound.RequestPet), Is.EqualTo("01" + "0807060504030201"));
        Assert.That(Hex(new PetTransferRequest(uid), Outbound.RequestPet), Is.EqualTo("03" + "0807060504030201"));
        Assert.That(Hex(new PetAttackRequest(true), Outbound.RequestPet), Is.EqualTo("0F01"));
        Assert.That(Hex(new PetAttackRequest(false), Outbound.RequestPet), Is.EqualTo("0F00"));
    }

    [Test]
    public void RenameWritesTheNameInADefaultIdentity()
    {
        // PetInfoBasic::SendRequestPet @0x140cba0f0: u8 4, then FUN_1401fee50 of {name, i64 0, i32 0, i16 1, i16 1, i16 1}
        Assert.That(Hex(new PetRenameRequest("AB"), Outbound.RequestPet),
            Is.EqualTo("04" + "0200" + "41004200" + "0000000000000000" + "00000000" + "0100" + "0100" + "0100"));
        Assert.That(Hex(new PetRenameRequest(null), Outbound.RequestPet), Is.EqualTo("04" + "0000" + "0000000000000000" + "00000000" + "010001000100"));
    }

    [Test]
    public void ComposeWritesThePetThenEachUidAndCount()
    {
        // TabContentsPetCompose::SendComposeRequest @0x140cb48a0: u8 0xc, i64 the pet uid, i16 n, then (i64 uid, i32 count) per entry
        var items = new List<(long, int)> { (2, 1), (0x0102030405060708, 3) };
        Assert.That(Hex(new PetComposeRequest(0x1122334455667788, items), Outbound.RequestPet),
            Is.EqualTo("0C" + "8877665544332211" + "0200" + "0200000000000000" + "01000000" + "0807060504030201" + "03000000"));
    }

    [Test]
    public void EvolveWritesThePetUid()
    {
        // TabContentsPetEvolution::OnPetEnchant @0x140acaf50 with the points reached: u8 0x11, i64 the pet uid
        Assert.That(Hex(new PetEvolveRequest(0x1122334455667788), Outbound.RequestPet), Is.EqualTo("11" + "8877665544332211"));
    }

    [Test]
    public void EvolutionPointWritesThePetThenEachUidWithoutCounts()
    {
        // TabContentsPetEvolution::OnPetEnchant @0x140acaf50 short of the points: u8 0x12, i64 the pet uid, i16 n, n x i64 uid
        Assert.That(Hex(new PetEvolutionPointRequest(0x1122334455667788, new long[] { 0x0102030405060708, 2 }), Outbound.RequestPet),
            Is.EqualTo("12" + "8877665544332211" + "0200" + "0807060504030201" + "0200000000000000"));
    }

    [Test]
    public void ViewOtherWritesTheOwnerAndThePetUid()
    {
        // UIPopUpMenu::SendRequestPet @0x141a86ad0: u8 0x10, i64 the owner's character id, i64 the pet uid
        Assert.That(Hex(new PetViewOtherRequest(0x1122334455667788, 0x0102030405060708), Outbound.RequestPet),
            Is.EqualTo("10" + "8877665544332211" + "0807060504030201"));
    }

    [Test]
    public void RideOffPetActionsReadBackAsTheAnswersTypes()
    {
        const long uid = 0x0102030405060708;
        string on = Hex(new RideOffSummonPetOnRequest(uid), Outbound.RequestRide);
        string transfer = Hex(new RideOffSummonPetTransferRequest(uid), Outbound.RequestRide);
        Assert.That(on, Is.EqualTo("010900" + "0807060504030201" + "00"));
        Assert.That(transfer, Is.EqualTo("010A00" + "0807060504030201"));
        // the action after the mode byte is what ReadRideOffAction (rideonaction.cpp:159) gives back in the answer
        var a = RideOffAction.Read(new ByteReader(Convert.FromHexString(on[2..])));
        Assert.That(a, Is.EqualTo(new RideOffSummonPetOn(0, uid, 0)));
        var b = RideOffAction.Read(new ByteReader(Convert.FromHexString(transfer[2..])));
        Assert.That(b, Is.EqualTo(new RideOffSummonPetTransfer(0, uid)));
    }

    [Test]
    public void PetInventoryLoadIsMode7OnBothTables()
    {
        // CPetInventory::SendRequestPetInventoryMode7 @0x140c88100 (petmanager.cpp:481-486): Encode1(7)
        Assert.That(Hex(new PetInventoryLoadRequest(), Outbound.RequestPetInventory), Is.EqualTo("07"));
        // commonfiles/opcodes.h:426 SendOp RequestPetInventory = 0x0079; upstream RecvOp RequestPetInventory = 0x7A
        Assert.That((ushort)Outbound.RequestPetInventory, Is.EqualTo(0x0079));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestPetInventory), Is.EqualTo((ushort)0x7A));
    }

    [Test]
    public void NoticeDialogShownIsOneByteOnBothTables()
    {
        // UILoginNotice::SendNoticeDialog @0x140ea64e0 (uiloginnotice.cpp:64-69): Encode1(1)
        Assert.That(Hex(new NoticeDialogShown(), Outbound.NoticeDialog), Is.EqualTo("01"));
        // commonfiles/opcodes.h:427 SendOp NoticeDialog = 0x007A; upstream RecvOp NoticeDialog = 0x7B
        Assert.That((ushort)Outbound.NoticeDialog, Is.EqualTo(0x007A));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.NoticeDialog), Is.EqualTo((ushort)0x7B));
    }
}

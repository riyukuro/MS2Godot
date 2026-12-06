using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>BillBoardInfo (commonstruct.cpp:44-60, Write @0x14026cf80 / Read @0x14026d100): the data of one installed item billboard.</summary>
public sealed record BillboardInfo(long FirstId, long SecondId, string FirstName, string SecondName, short Type, int Value, string Title, string Text,
    bool Enabled, long Start, long End, long Owner)
{
    public static readonly BillboardInfo Empty = new(0, 0, "", "", 0, 0, "", "", false, 0, 0, 0);

    public static BillboardInfo Read(ByteReader r)
    {
        long first = r.ReadLong(), second = r.ReadLong();
        string firstName = r.ReadUnicodeString(), secondName = r.ReadUnicodeString();
        short type = r.ReadShort(); int value = r.ReadInt();
        string title = r.ReadUnicodeString(), text = r.ReadUnicodeString();
        bool enabled = r.ReadBool();
        long start = r.ReadLong(), end = r.ReadLong(), owner = r.ReadLong();
        return new BillboardInfo(first, second, firstName, secondName, type, value, title, text, enabled, start, end, owner);
    }
}

/// <summary>
/// Inbound PlayerHost (RecvOp 0x105; GMS2 0x107). CSceneStateGame::FUN_14173b5a0 (scenestategame.cpp:5086) answers modes 0-5 (the red envelope notices);
/// while UIItemBillBoardDialog is open it registers a second handler (OnBillboardPacket @0x140c32020, uiitembillboarddialog.cpp:303) for modes 6 (a
/// <see cref="BillboardInfo"/>) and 7 (the install result). Everything else comes back as <see cref="Other"/>.
/// </summary>
public abstract record ItemBillboardMessage
{
    /// <summary>Mode 6: the billboard the player opened (the dialog redraws, FUN_140c32300).</summary>
    public sealed record Info(BillboardInfo Billboard) : ItemBillboardMessage;
    /// <summary>Mode 7: the install result: 0 installed, 2 the account limit, 3 the field limit, anything else a plain failure.</summary>
    public sealed record InstallResult(int Result) : ItemBillboardMessage;
    /// <summary>A mode the billboard dialog has no branch for.</summary>
    public sealed record Other(byte Mode) : ItemBillboardMessage;

    public static ItemBillboardMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case 6:
            {
                var info = BillboardInfo.Read(r);
                r.ExpectEnd("ItemBillboard.Info");
                return new Info(info);
            }
            case 7:
            {
                int result = r.ReadInt();
                r.ExpectEnd("ItemBillboard.InstallResult");
                return new InstallResult(result);
            }
            default: return new Other(mode);
        }
    }
}

/// <summary>
/// SendOp::ItemBillboard (0x9E; GMS2 0x9F): mode 8 is the GM remove of an owner's billboard (UIItemBillBoardDialog::SendItemBillboard @0x140c33fd0, only at GM level 50
/// and above: i64 owner id), mode 1 opens a red envelope link of the chat (UIMessenger itemSelect/HongBao, uimessenger.cpp:4745: i32 envelope id).
/// </summary>
public sealed record ItemBillboardRequest(byte Mode, long Owner = 0, int EnvelopeId = 0) : IOutPacket
{
    public Outbound Op => Outbound.ItemBillboard;
    public static ItemBillboardRequest GmRemove(long owner) => new(8, owner);
    public static ItemBillboardRequest Envelope(int id) => new(1, EnvelopeId: id);
    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        if (Mode == 8) w.WriteLong(Owner);
        else if (Mode == 1) w.WriteInt(EnvelopeId);
    }
}

using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Outbound RequestPet u8 0 + i64 the pet item's uid: the summon. StateSummon::vfunc_8 @0x1417f7b60 (statesummon.cpp:326-337)
/// sends it when the cast finished, the item is a pet item with a PetDataTable row and the state is not a transfer (m_b18 0);
/// the uid goes through WriteSummonUid @0x1401fea90 (one i64).</summary>
public sealed record PetSummonRequest(long ItemUid) : IOutPacket
{
    public const byte Mode = 0;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(ItemUid);
    }
}

/// <summary>Outbound RequestPet u8 1 + i64 the summoned pet item's uid: the unsummon. MyPC::SendRequestPet @0x14152b800
/// (mypc.cpp:3199-3211) returns without a send when the item is not in the inventory (FindItemByUid), else writes mode 1 and the
/// uid through FUN_1401feb20 (one i64).</summary>
public sealed record PetUnsummonRequest(long ItemUid) : IOutPacket
{
    public const byte Mode = 1;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(ItemUid);
    }
}

/// <summary>Outbound RequestPet u8 3 + i64 the new pet item's uid: the transfer from the summoned pet to another one.
/// StateSummon::vfunc_8 @0x1417f7b60 (statesummon.cpp:316-325) sends it in place of mode 0 when the state data's transfer flag
/// (m_b18, set by FUN_14152b8d0) is on; the uid goes through FUN_1401febb0 (one i64).</summary>
public sealed record PetTransferRequest(long ItemUid) : IOutPacket
{
    public const byte Mode = 3;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(ItemUid);
    }
}

/// <summary>Outbound RequestPet u8 4 + the pet identity with the new name: the rename. PetInfoBasic::SendRequestPet @0x140cba0f0
/// (tabcontentspetinfo.cpp:653-665) builds a default Unk_PetIdentity (name "", i64 0, i32 0, level 1, state 1, extra 1,
/// unit_1401f9eb0:1431), sets the name from the confirm box's string arg and writes it through FUN_1401fee50 (unicode name, i64,
/// i32, then three i16).</summary>
public sealed record PetRenameRequest(string Name) : IOutPacket
{
    public const byte Mode = 4;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteUnicodeString(Name ?? "");
        w.WriteLong(0);
        w.WriteInt(0);
        w.WriteShort(1);
        w.WriteShort(1);
        w.WriteShort(1);
    }
}

/// <summary>Outbound RequestPet u8 0x10 + i64 the owner's character id + i64 the pet's item uid: another player's pet window.
/// UIPopUpMenu::SendRequestPet @0x141a86ad0 (uipartydialog.cpp:3397), the popup's menu id 0x1f9 on a pet whose owner is not the
/// own character (the own pet opens the own window instead); the answer is ResponsePet 0x10.</summary>
public sealed record PetViewOtherRequest(long OwnerCharacterId, long PetUid) : IOutPacket
{
    public const byte Mode = 0x10;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(OwnerCharacterId);
        w.WriteLong(PetUid);
    }
}

/// <summary>Outbound RequestPet u8 0xf + bool the new auto attack state. CPetManager::SendRequestPet @0x140c8b340
/// (petmanager.cpp:1118-1126) flips m_nAuto first and sends the flipped value (m_nAuto == 1).</summary>
public sealed record PetAttackRequest(bool Auto) : IOutPacket
{
    public const byte Mode = 0xf;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteBool(Auto);
    }
}

/// <summary>Outbound RequestPet u8 6 + the pet flags: the pet loot options. UIItemGetOptionDialog::ApplyOptions @0x1419dabc0
/// (uiitemgetoptiondialog.cpp:359-384, mode 0) writes mode 6, then WritePetFlags @0x1401ff810 (<see cref="PetFlags"/>'s wire order:
/// seven u8, the other-drops u8, the i32 equip rarity, the pet item u8).</summary>
public sealed record PetFlagsRequest(PetFlags Flags) : IOutPacket
{
    public const byte Mode = 6;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteByte(Flags.F0); w.WriteByte(Flags.F1); w.WriteByte(Flags.F2); w.WriteByte(Flags.F3);
        w.WriteByte(Flags.F4); w.WriteByte(Flags.F5); w.WriteByte(Flags.F6); w.WriteByte(Flags.F7);
        w.WriteInt(Flags.Amount);
        w.WriteByte(Flags.Last);
    }
}

/// <summary>Outbound RequestPetInventory u8 7: the summoned pet's bag load. CPetInventory::SendRequestPetInventoryMode7 @0x140c88100
/// (petmanager.cpp:481-486), sent by OnFieldAddPet when the pet's owner is the local pc (scenestategame.cpp:9713-9731).</summary>
public sealed record PetInventoryLoadRequest : IOutPacket
{
    public const byte Mode = 7;

    public Outbound Op => Outbound.RequestPetInventory;

    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>Outbound RequestPet u8 5 + the pet auto-use options (Unk_PetOptions::Write: u8 count, then per option i32 type, f32 value,
/// i32 enabled item id). UIItemAutoUseOptionDialog::OnClickOk (uiitemautouseoptiondialog.cpp) sends it once every row is valid.</summary>
public sealed record PetOptionsRequest(IReadOnlyList<PetOption> Options) : IOutPacket
{
    public const byte Mode = 5;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteByte((byte) Options.Count);
        foreach (var o in Options) { w.WriteInt(o.Type); w.WriteFloat(o.Value); w.WriteInt(o.Enabled); }
    }
}

/// <summary>Outbound RequestPet u8 0xc + i64 the pet's item uid + i16 n + n × (i64 item uid, i32 count): the compose (pet card
/// fusion). TabContentsPetCompose::SendComposeRequest @0x140cb48a0 (tabcontentspetcompose.cpp) sums the selected counts per uid in
/// a CRBMap and writes them in its key order (ascending uid).</summary>
public sealed record PetComposeRequest(long PetUid, IReadOnlyList<(long Uid, int Count)> Items) : IOutPacket
{
    public const byte Mode = 0xc;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(PetUid);
        w.WriteShort((short)Items.Count);
        foreach (var (uid, count) in Items) { w.WriteLong(uid); w.WriteInt(count); }
    }
}

/// <summary>Outbound RequestPet u8 0x11 + i64 the pet's item uid: the evolution of a pet with its points.
/// TabContentsPetEvolution::OnPetEnchant @0x140acaf50 (tabcontentspetevolution.cpp) sends it when the pet's evolution point reaches
/// CExpTable::GetPetEvolution of its level limit and rarity.</summary>
public sealed record PetEvolveRequest(long PetUid) : IOutPacket
{
    public const byte Mode = 0x11;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(PetUid);
    }
}

/// <summary>Outbound RequestPet u8 0x12 + i64 the pet's item uid + i16 n + n × i64 item uid: the evolution points from the
/// selected pets. TabContentsPetEvolution::OnPetEnchant @0x140acaf50 writes the selection in its order, uids only.</summary>
public sealed record PetEvolutionPointRequest(long PetUid, IReadOnlyList<long> Uids) : IOutPacket
{
    public const byte Mode = 0x12;

    public Outbound Op => Outbound.RequestPet;

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(PetUid);
        w.WriteShort((short)Uids.Count);
        foreach (long uid in Uids) w.WriteLong(uid);
    }
}

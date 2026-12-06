// The closet's packets (client/ms2/uiclosetdialog.cpp) and the skin item put on / off (scenestategame.cpp:3167, :3196).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>One saved slot of a closet tab (UIClosetDialog::OnPacket's SlotInfo): i64 item uid, i32 item id, i32 equip slot, i32 rarity.</summary>
public sealed record WardrobeSlot(long Uid, int ItemId, int Slot, int Rarity);

/// <summary>A closet tab (UIClosetDialog::ReceiveTab): i32 index, i32 equip layer (0 to 2), i32 key id, unicode name, i32 count, the slots.</summary>
public sealed record WardrobeTab(int Index, int Layer, int KeyId, string Name, IReadOnlyList<WardrobeSlot> Slots);

/// <summary>
/// RecvOp::Wardrobe (UIClosetDialog::OnPacket @uiclosetdialog.cpp): u8 type; type 5 is a tab (<see cref="WardrobeTab"/>), the
/// only one the client reads. Any other type carries nothing the client uses (<see cref="Tab"/> null).
/// </summary>
public sealed record WardrobeMessage(byte Type, WardrobeTab Tab) {
    public const byte TabType = 5;
    /// <summary>The most slots a tab record may carry: the closet has 14 groups, the count is only read in a loop.</summary>
    const int MaxSlots = 64;

    public static WardrobeMessage Read(ByteReader r) {
        byte type = r.ReadByte();
        if (type != TabType) return new WardrobeMessage(type, null);
        int index = r.ReadInt(), layer = r.ReadInt(), keyId = r.ReadInt();
        string name = r.ReadUnicodeString();
        int count = r.ReadInt();
        if (count < 0 || count > MaxSlots) throw new PacketLayoutException($"wardrobe slot count {count}");
        var slots = new WardrobeSlot[count];
        for (int i = 0; i < count; i++) slots[i] = new WardrobeSlot(r.ReadLong(), r.ReadInt(), r.ReadInt(), r.ReadInt());
        return new WardrobeMessage(type, new WardrobeTab(index, layer, keyId, name, slots));
    }
}

/// <summary>
/// SendOp::Wardrobe (UIClosetDialog::SendSave / SendApply / SendClear / SendSetKey / SendRename): u8 command, then i32 index and the
/// command's own field: 0 save and 1 apply the i32 equip layer, 2 clear nothing, 4 the i32 key id, 6 the unicode name.
/// </summary>
public sealed record WardrobeRequest(byte Command, int Index, int Value = 0, string Name = "") : IOutPacket {
    public const byte Save = 0, Apply = 1, Clear = 2, SetKey = 4, Rename = 6;
    public Outbound Op => Outbound.Wardrobe;

    public static WardrobeRequest SaveTab(int index, int layer) => new(Save, index, layer);
    public static WardrobeRequest ApplyTab(int index, int layer) => new(Apply, index, layer);
    public static WardrobeRequest ClearTab(int index) => new(Clear, index);
    public static WardrobeRequest SetKeyId(int index, int keyId) => new(SetKey, index, keyId);
    public static WardrobeRequest RenameTab(int index, string name) => new(Rename, index, 0, name);

    public void Write(ByteWriter w) {
        w.WriteByte(Command);
        w.WriteInt(Index);
        switch (Command) {
            case Save: case Apply: case SetKey: w.WriteInt(Value); break;
            case Rename: w.WriteUnicodeString(Name ?? ""); break;
        }
    }
}

/// <summary>
/// RecvOp::ItemSkinPutOn (CSceneStateGame::OnItemSkinPutOn @0x141716d10): i32 object id, i32 item id, i64 uid, i32 rarity, i32 slot
/// (SetSlot), then the item body (CItem::ReadFromStream).
/// </summary>
public sealed record ItemSkinPutOn(int ObjectId, EquipItem Item) {
    public static ItemSkinPutOn Read(ByteReader r, ProtocolProfile profile) {
        int obj = r.ReadInt();
        var it = new EquipItem { Id = r.ReadInt(), Uid = r.ReadLong(), Rarity = r.ReadInt(), Slot = (EquipSlot) r.ReadInt() };
        ItemReader.ReadBodyInto(r, it, profile);
        return new ItemSkinPutOn(obj, it);
    }
}

/// <summary>RecvOp::ItemSkinPutOff (CSceneStateGame::OnItemSkinPutOff @0x141717000): i32 object id, i64 item uid.</summary>
public sealed record ItemSkinPutOff(int ObjectId, long ItemUid) {
    public static ItemSkinPutOff Read(ByteReader r) { var p = new ItemSkinPutOff(r.ReadInt(), r.ReadLong()); r.ExpectEnd("ItemSkinPutOff"); return p; }
}

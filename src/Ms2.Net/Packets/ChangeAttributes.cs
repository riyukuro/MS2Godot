// Layouts from the restored client: UIItemRemakeOptionDialog::vfunc_79 (@0x14129daa0, RecvOp 200) and its readers
// FUN_1412a2c50 / FUN_14129f940 / FUN_1412a30f0 / FUN_1412a3330 / FUN_1412a3460 / OnRemakeError
// (unit_14129cfa0_itemremakeoptiondialog.cpp:321-1180), the CCItemRemakeOptionPacket streams (itemremakescrolldata.cpp:456-626)
// and the dialog's sends (SendOp::ChangeAttributes).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound ChangeAttributes (UIItemRemakeOptionDialog::vfunc_79): u8 kind, then
/// KMS (RecvOp 0xC8, @0x14129daa0):
/// 6 (the previous result, FUN_1412a2c50): u8 result; 0 ends; else i32 the item id; result 2 ends; else i64 the uid to find,
///   then ApplyOptionClient: i64 uid and the new item body (CItem::ReadFromStream, left to the caller);
/// 4 (the item is accepted, FUN_14129f940): i64 uid, CIngredientContainer (u8 count, i32 id, i32 tag, i32 count each);
/// 1 (the remake result, FUN_1412a30f0) and 2 (the applied item, FUN_1412a3330): ApplyOptionClient, i64 uid and the body
///   (left to the caller);
/// 5 (OnRemakeError): u8 flag, i32 code;
/// 8 (the debug resend, FUN_1412a3460): nothing.
/// GMS2 (RecvOp 0xCA, UIItemRemakeOptionDialog::vfunc_79 @0x1409eaaf0):
/// 1 (remake result @0x1409eab66) and 2 (applied item @0x1409eab7b): ApplyOptionClient, i64 uid and the body;
/// 4 (OnRemakeError @0x1409eacfd): u8 flag, i32 code (same 1..10 code table at @0x1409ead45 as KMS kind 5);
/// 6 (GM debug resend @0x1409eacb5): nothing (same as KMS kind 8). GMS2 has no previous-result or item-accepted packet.
/// After kinds 1, 2 and KMS kind 6 with a body, the reader sits after <see cref="ApplyUid"/>.
/// </summary>
public sealed record ChangeAttributesPacket(byte Kind) {
    /// <summary>True when read under the GMS2 client layout (kind 4 is error, kind 6 is debug resend).</summary>
    public bool IsGms2 { get; init; }
    /// <summary>Kind 6 (KMS): the result byte (0 none, 2 the previous item is gone, else there is a result).</summary>
    public byte Result { get; init; }
    /// <summary>Kind 6 (KMS): the item id the "previous option item not exist" text names.</summary>
    public int ItemId { get; init; }
    /// <summary>Kind 6 (KMS): the uid the client looks up (FUN_1419be700); kind 4 (KMS): the accepted item.</summary>
    public long Uid { get; init; }
    /// <summary>Kinds 1, 2 and KMS kind 6: ApplyOptionBase::m_uid, read before the item body.</summary>
    public long ApplyUid { get; init; }
    /// <summary>True when the item body follows in the reader (kinds 1 and 2, and KMS kind 6 past its early returns).</summary>
    public bool HasBody { get; init; }
    public List<EnchantIngredient> Ingredients { get; init; }
    /// <summary>KMS kind 5 / GMS2 kind 4.</summary>
    public byte Flag { get; init; }
    public int Code { get; init; }

    public static ChangeAttributesPacket Read(ByteReader r) => Read(r, ProtocolProfile.Kms2525);

    public static ChangeAttributesPacket Read(ByteReader r, ProtocolProfile profile) {
        byte kind = r.ReadByte();
        bool gms2 = profile?.IsGms2 == true;
        var p = new ChangeAttributesPacket(kind) { IsGms2 = gms2 };
        if (gms2) {
            return kind switch {
                1 or 2 => p with { ApplyUid = r.ReadLong(), HasBody = true },
                4 => p with { Flag = r.ReadByte(), Code = r.ReadInt() },
                _ => p,
            };
        }
        switch (kind) {
            case 6:
                byte result = r.ReadByte();
                if (result == 0) return p with { Result = result };
                int id = r.ReadInt();
                if (result == 2) return p with { Result = result, ItemId = id };
                return p with { Result = result, ItemId = id, Uid = r.ReadLong(), ApplyUid = r.ReadLong(), HasBody = true };
            case 4: return p with { Uid = r.ReadLong(), Ingredients = ItemEnchantMessage.ReadIngredients(r) };
            case 1: case 2: return p with { ApplyUid = r.ReadLong(), HasBody = true };
            case 5: return p with { Flag = r.ReadByte(), Code = r.ReadInt() };
            default: return p;
        }
    }
}

/// <summary>A locked option of a remake: u8 the option's index, i16 its value (RemakeOption::vfunc_1).</summary>
public readonly record struct RemakeLock(byte Index, short Value);

/// <summary>
/// Outbound ChangeAttributes: u8 mode then the mode's fields.
/// 0 remake (SendRemakeRequest @0x1412a2380, RemakeOption::vfunc_1): i64 uid, i64 0, u8 count, then u8 index and i16 value each;
/// 2 apply the new options (OnClickApply @0x14129ed90, ApplyOptionBase): i64 uid; 3 keep the old ones: u8 1;
/// 4 select the item (SendChangeAttributesMode4): i64 uid; 6 the dialog opened (OnLoadComplete @0x14129d2c0): u8 1;
/// 7 the GM debug roll (<see cref="Debug"/>): mode 0's record, u8 kind, i32 value.
/// GMS2 (SendOp 0x76): modes 0 (writer @0x140391d80: the KMS layout), 2 (@0x140392410: i64), 5 (@0x140391fe0: the KMS mode 7
/// debug roll layout) and 6 (@0x140392300: i64, i32, the KMS mode 8 ForceFill). GMS2 has no keep, select or opened send, so
/// modes 3, 4 and 6 are not sent on GMS2, and <see cref="Debug"/> writes mode byte 5 on GMS2 and 7 on KMS.
/// </summary>
public sealed record ChangeAttributesRequest(byte Mode, long Uid = 0, RemakeLock[] Locks = null) : IProfileOutPacket {
    public Outbound Op => Outbound.ChangeAttributes;
    public static ChangeAttributesRequest Remake(long uid, params RemakeLock[] locks) => new(0, uid, locks);
    public static ChangeAttributesRequest Apply(long uid) => new(2, uid);
    public static ChangeAttributesRequest Keep() => new(3);
    public static ChangeAttributesRequest Select(long uid) => new(4, uid);
    public static ChangeAttributesRequest Opened() => new(6);
    /// <summary>The pet window's remake tab (TabContentsPetRemakeOption, tabcontentspetremakeoption.cpp): its sends carry the
    /// window kind 2 where the item dialog writes 1 (vfunc_3's mode 6, OnClickApply's mode 3), and its remake writes the lock
    /// ingredient's uid as the second i64 (SendRemakeRequest; the item dialog writes 0).</summary>
    public static ChangeAttributesRequest PetOpened() => new(6) { Who = 2 };
    public static ChangeAttributesRequest PetKeep() => new(3) { Who = 2 };
    public static ChangeAttributesRequest PetRemake(long uid, long ingredient, params RemakeLock[] locks) => new(0, uid, locks) { Ingredient = ingredient };
    /// <summary>KMS mode 7 / GMS2 mode 5, the GM debug roll (KMS RemakeOptionDebug::vfunc_1 @0x1406175b0, GMS2 @0x140391fe0):
    /// the remake's record (i64 uid, i64 ingredient, u8 count, locks), then u8 kind and i32 value. The pet tab's OnDebug sends
    /// kind 0 value 0 (SendChangeAttributesMode7 @0x140b95c40), its OnClickCompareEnchant kind 2 with the typed count
    /// (FUN_140b95db0).</summary>
    public static ChangeAttributesRequest Debug(long uid, byte kind = 0, int value = 0) => new(7, uid) { DebugKind = kind, DebugValue = value };

    /// <summary>Modes 3 and 6: the window that sends (1 the item dialog, 2 the pet window's remake tab).</summary>
    public byte Who { get; init; } = 1;
    /// <summary>Mode 0: the lock ingredient's uid (0 from the item dialog).</summary>
    public long Ingredient { get; init; }
    /// <summary>KMS mode 7 / GMS2 mode 5: RemakeOptionDebug's kind (+0x40) and value (+0x44).</summary>
    public byte DebugKind { get; init; }
    public int DebugValue { get; init; }

    public bool SentOn(ProtocolProfile profile) => !profile.IsGms2 || Mode is 0 or 2 or 7;

    public void Write(ByteWriter w, ProtocolProfile profile) => WriteMode(w, profile?.IsGms2 == true && Mode == 7 ? (byte)5 : Mode);

    public void Write(ByteWriter w) => WriteMode(w, Mode);

    void WriteMode(ByteWriter w, byte wireMode) {
        w.WriteByte(wireMode);
        switch (Mode) {
            case 0: case 7:
                w.WriteLong(Uid);
                w.WriteLong(Ingredient);
                var locks = Locks ?? Array.Empty<RemakeLock>();
                w.WriteByte((byte)locks.Length);
                foreach (var l in locks) { w.WriteByte(l.Index); w.WriteShort(l.Value); }
                if (Mode == 7) { w.WriteByte(DebugKind); w.WriteInt(DebugValue); }
                break;
            case 2: case 4: w.WriteLong(Uid); break;
            case 3: case 6: w.WriteByte(Who); break;
        }
    }
}

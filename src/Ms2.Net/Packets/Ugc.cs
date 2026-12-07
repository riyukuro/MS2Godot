// Layouts from the restored client's CUgcManager (ugcmanager_4.cpp), checked against the server fork's UgcPacket.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound Ugc (CUgcManager::OnUgc @0x1418897f0): u8 mode, then the mode's fields. The modes read here:
/// <list type="bullet">
/// <item>0x11 (<see cref="UgcEndpoint"/>): the web server's addresses, sent by the login server after the login result.</item>
/// <item>0x0b (<see cref="UgcProfileImage"/>): a character's profile picture changed (OnCharacterProfileImage @0x14188e200).</item>
/// <item>0x16 (<see cref="UgcSetMode"/>): SetMode(i32).</item>
/// <item>0x0d / 0x0e / 0x0f (<see cref="UgcItemLookChanged"/>): an item's look changed (OnItemLookChanged @0x14188e5b0).</item>
/// <item>0x10 (<see cref="UgcBlueprintLookChanged"/>): a blueprint item's look changed (OnBlueprintLookChanged @0x14188e930).</item>
/// <item>0x02 (<see cref="UgcUploadAccepted"/>): the game server took an upload (OnUploadAccepted @0x14188dd70).</item>
/// <item>0x04 (<see cref="UgcUploadPath"/>): the game server stored a confirmed upload (CheckUploadResponse @0x14188e0d0).</item>
/// <item>0x15 (<see cref="UgcGetCostTable"/>): CUgcGetCostTable::Read (ugcmanager_4.cpp:2777, ugcdef.cpp:2642): charge steps.</item>
/// </list>
/// Other modes are kept as their mode alone.
/// </summary>
public abstract record UgcMessage(byte Mode) {
    public static UgcMessage Read(ByteReader r) {
        byte mode = r.ReadByte();
        switch (mode) {
            case 0x00: return new UgcUploadError(r.ReadByte(), r.ReadByte());
            case 0x11: return new UgcEndpoint(r.ReadUnicodeString(), r.ReadUnicodeString(), r.ReadUnicodeString(), r.ReadByte());
            case 0x0b: return new UgcProfileImage(r.ReadInt(), r.ReadLong(), r.ReadUnicodeString());
            case 0x16: return new UgcSetMode(r.ReadInt());
            case 0x0d or 0x0e or 0x0f:
                return new UgcItemLookChanged(mode, r.ReadInt(), r.ReadLong(), r.ReadInt(), r.ReadInt(), r.ReadUnicodeString(), r.ReadByte(),
                    r.ReadLong(), r.ReadBool(), ItemReader.ReadUgcLook(r));
            case 0x10:
                return new UgcBlueprintLookChanged(r.ReadInt(), r.ReadLong(), r.ReadLong(), r.ReadInt(), r.ReadUnicodeString(), ItemReader.ReadUgcLook(r));
            case 0x02: return new UgcUploadAccepted(r.ReadByte(), r.ReadLong(), r.ReadUnicodeString());
            case 0x04: return new UgcUploadPath(r.ReadByte(), r.ReadLong(), r.ReadUnicodeString());
            case 0x15: {
                int n = r.ReadInt();
                var map = new SortedDictionary<long, int>();
                var entries = new List<UgcCostEntry>(Math.Max(0, n));
                for (int i = 0; i < n; i++) {
                    long k = r.ReadLong(); int pct = r.ReadInt();
                    map[k] = pct;
                    entries.Add(new UgcCostEntry(k, pct));
                }
                return new UgcGetCostTable(map, entries);
            }
            default: r.ReadBytes(r.Available); return new UgcOther(mode);
        }
    }
}

/// <summary>
/// Mode 0x11: the SOAP url ("&lt;base&gt;ws.asmx?wsdl"), the web host the downloads come from, the region and the SOAP
/// mode. CSoapClient::FUN_14176fcf0 keeps the url less its last 12 characters as the upload base in mode 2 (no base in
/// any other mode); FUN_1410268a0 keeps the host, and a region of "cn" turns on the CN download layout.
/// </summary>
public sealed record UgcEndpoint(string SoapUrl, string Host, string Region, byte SoapMode) : UgcMessage(0x11) {
    /// <summary>m_strPath: the base "urq.aspx" is posted to, or "" outside mode 2.</summary>
    public string UploadBase => SoapMode == 2 && SoapUrl != null && SoapUrl.Length >= 12 ? SoapUrl[..^12] : "";
}

/// <summary>Mode 0x0b: i32 object id (0 from the login server), i64 character id, unicode the picture's key.</summary>
public sealed record UgcProfileImage(int ObjectId, long CharacterId, string Key) : UgcMessage(0x0b);

/// <summary>
/// Modes 0x0d (a bag item), 0x0e (a cube inventory item) and 0x0f (a mount): i32 the wearer's object id, the CUgcItemProxy
/// (CUgcItemProxy::Read, ugcdef.cpp: i64 item uid, i32 item id, i32 count, unicode name, u8 rarity, i64 uid, bool), then the
/// CUgcItemLook (<see cref="ItemReader.ReadUgcLook"/>). The client applies the look only for the local player's own item.
/// </summary>
public sealed record UgcItemLookChanged(byte LookMode, int ObjectId, long ItemUid, int ItemId, int Count, string Name, byte Rarity,
    long ProxyUid, bool ProxyFlag, UgcLook Look) : UgcMessage(LookMode);

/// <summary>
/// Mode 0x10: i32 the wearer's object id, the CUgcBlueprintImageProxy (CUgcBlueprintImageProxy::Read @0x140892a50: i64 m_n18 the
/// blueprint uid, i64 m_n20 the item uid, i32 m_n28 the item id, unicode name), then the CUgcItemLook.
/// </summary>
public sealed record UgcBlueprintLookChanged(int ObjectId, long BlueprintUid, long ItemUid, int ItemId, string Name, UgcLook Look)
    : UgcMessage(0x10);

/// <summary>Mode 0x16: CUgcManager::SetMode. In mode 1 the client takes every profile picture key as "".</summary>
public sealed record UgcSetMode(int Value) : UgcMessage(0x16);

/// <summary>Mode 0: CUgcManager::FUN_14188f450 (@0x14188f450, ugcmanager_4.cpp:3805): u8 upload kind, u8 error code.</summary>
public sealed record UgcUploadError(byte Kind, byte Error) : UgcMessage(0x00);

/// <summary>Mode 2: u8 the upload kind, i64 the uid the game server gave it, unicode its name (OnUploadAccepted @0x14188dd70
/// reads the name with ReadUnicodeStringA).</summary>
public sealed record UgcUploadAccepted(byte Kind, long Uid, string Name) : UgcMessage(0x02);

/// <summary>Mode 4: u8 the upload kind, i64 the uid (CheckUploadResponse @0x14188e0d0), then unicode the stored path
/// OnUgc hands to FUN_141883860.</summary>
public sealed record UgcUploadPath(byte Kind, long Uid, string Path) : UgcMessage(0x04);

/// <summary>One step of CUgcGetCostTable (ugcdef.cpp:2642): threshold key and fee percent.</summary>
public readonly record struct UgcCostEntry(long Key, int Percent);

/// <summary>Mode 0x15: CUgcGetCostTable::Read (ugcmanager_4.cpp:2777, ugcdef.cpp:2642): i32 count, then (i64 threshold, i32 percent) steps.</summary>
public sealed record UgcGetCostTable(IReadOnlyDictionary<long, int> Steps, IReadOnlyList<UgcCostEntry> Entries) : UgcMessage(0x15) {
    public int Count => Entries.Count;
}

/// <summary>A mode not read here.</summary>
public sealed record UgcOther(byte OtherMode) : UgcMessage(OtherMode);

/// <summary>CUgcManager::SendUGCMode11 (@0x141883380): the uploaded profile picture's key (u8 0x0b, unicode key).</summary>
public sealed record UgcProfileImageRequest(string Key) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(0x0b); w.WriteUnicodeString(Key ?? ""); }
}

/// <summary>CUgcManager::SendUGCMode12 (@0x141883780, ugcmanager_4.cpp:1525): the uploaded wedding profile picture's key (u8 0x0c, unicode key).</summary>
public sealed record UgcWeddingProfileImageRequest(string Key) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(0x0c); w.WriteUnicodeString(Key ?? ""); }
}

/// <summary>CUgcManager::SendUGCMode0 (@0x141883800): the upload failed (u8 0, nothing else); sent by FUN_141882d80 for a
/// nonzero upload answer.</summary>
public sealed record UgcUploadFailedRequest : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(0); }
}

/// <summary>
/// CUgcManager::FUN_141883400 (ugcmanager_4.cpp:1486-1520): the hours the banner dialog (UIUGCBannerDialog 0x4e70, its "Y"
/// answer, uiugcbannerdialog.cpp:301-330) reserves on one day of an ad banner. u8 0x13, then CUgcPreReserve::Write
/// (ugcdef.cpp @0x1408904b0): i64 the banner id, i32 the count, then one CUgcBannerReserve::Write (@0x1408901e0) per hour in the
/// map's key order (date, hour ascending): i64 the reserve uid (0), i32 the server id (DAT_143ab2830, set from the server list,
/// scenestatemulti.cpp:552), i64 the banner id, i32 the date, i32 the hour, i64 0.
/// </summary>
public sealed record UgcBannerReserveRequest(int BannerId, int ServerId, int Date, IReadOnlyList<int> Hours) : IOutPacket {
    public const byte Mode = 0x13;
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong((uint)BannerId);
        var hours = new SortedSet<int>(Hours ?? []);   // CRBMap<int, int> keyed by the hour
        w.WriteInt(hours.Count);
        foreach (int h in hours)
        {
            w.WriteLong(0);
            w.WriteInt(ServerId);
            w.WriteLong((uint)BannerId);
            w.WriteInt(Date);
            w.WriteInt(h);
            w.WriteLong(0);
        }
    }
}

/// <summary>CSceneStateGame::vfunc_1 @0x14170d9f0 (scenestategame.cpp:1999-2001): the field's banners (u8 0x12, i32 the map
/// id the field-entered callback gets, WorldService m_284).</summary>
public sealed record UgcLoadBannersRequest(int MapId) : IOutPacket {
    public const byte Mode = 0x12;
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteInt(MapId); }
}

/// <summary>
/// CUgcUpload::Write (@0x140893780, ugcdef.cpp:1631), the head of SendUGCMode1 and SendUGCMode3: u8 the kind, i16 m_n1c
/// (CUgcUpload::Clear sets 2), the CUgcUserProxy (i32 type, i64 account id, i64 character id, unicode object name and
/// name, both "" here) and the CUgcUploadProxy (i64 uid, unicode name, u8 type, u8 state (Clear's 0xff), unicode path).
/// </summary>
public readonly record struct UgcUploadHead(byte Kind, int UserType, long AccountId, long CharacterId, long Uid, string Name,
    byte UploadType, string Path) {
    public void Write(ByteWriter w) {
        w.WriteByte(Kind);
        w.WriteShort(2);
        w.WriteInt(UserType); w.WriteLong(AccountId); w.WriteLong(CharacterId);
        w.WriteUnicodeString(""); w.WriteUnicodeString("");
        w.WriteLong(Uid); w.WriteUnicodeString(Name ?? ""); w.WriteByte(UploadType); w.WriteByte(0xff); w.WriteUnicodeString(Path ?? "");
    }
}

/// <summary>
/// SendUGCMode1 (@0x141883170): the upload asked of the game server first (u8 1, i64 m_itemUid, the
/// <see cref="UgcUploadHead"/>, then the viewer's vfunc_6). The guild mark's vfunc_6 is CUgcGuildMarkProxy::Write
/// (@0x140891b00): i64 the guild id.
/// </summary>
public sealed record UgcUploadRequest(long ItemUid, UgcUploadHead Head, long GuildId) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(1); w.WriteLong(ItemUid); Head.Write(w); w.WriteLong(GuildId); }
}

/// <summary>
/// SendUGCMode1 (@0x141883170, ugcmanager_4.cpp:1441) for item kinds 1 (equip), 2 (cube) and 7 (mount): u8 1, i64 m_itemUid,
/// <see cref="UgcUploadHead"/>, then CUgcItemProxy::Write (@0x14088ee00, ugcdef.cpp:345): i64 itemUid, i32 itemId, i32 count,
/// unicode name, u8 rarity, i64 price, bool useVoucher (m_nFlags == 1).
/// </summary>
public sealed record UgcItemUploadRequest(long ItemUid, UgcUploadHead Head, long ProxyItemUid, int ItemId, int Count,
    string Name, byte Rarity, long Price, bool UseVoucher) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) {
        w.WriteByte(1);
        w.WriteLong(ItemUid);
        Head.Write(w);
        w.WriteLong(ProxyItemUid);
        w.WriteInt(ItemId);
        w.WriteInt(Count);
        w.WriteUnicodeString(Name ?? "");
        w.WriteByte(Rarity);
        w.WriteLong(Price);
        w.WriteBool(UseVoucher);
    }
}

/// <summary>
/// SendUGCMode1 (@0x141883170, ugcmanager_4.cpp:1441) for blueprint image kind 9: u8 1, i64 m_itemUid,
/// <see cref="UgcUploadHead"/>, then CUgcBlueprintImageProxy::Write (@0x140892980, ugcdef.cpp:1435): i64 blueprintUid,
/// i64 itemUid, i32 itemId, unicode name.
/// </summary>
public sealed record UgcBlueprintUploadRequest(long ItemUid, UgcUploadHead Head, long BlueprintUid, long ProxyItemUid,
    int ItemId, string Name) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) {
        w.WriteByte(1);
        w.WriteLong(ItemUid);
        Head.Write(w);
        w.WriteLong(BlueprintUid);
        w.WriteLong(ProxyItemUid);
        w.WriteInt(ItemId);
        w.WriteUnicodeString(Name ?? "");
    }
}

/// <summary>SendUGCMode3 (@0x1418832a0): the posted upload confirmed to the game server (u8 3, the <see cref="UgcUploadHead"/>
/// with the uid and the web host's answer path).</summary>
public sealed record UgcConfirmRequest(UgcUploadHead Head) : IOutPacket {
    public Outbound Op => Outbound.Ugc;
    public void Write(ByteWriter w) { w.WriteByte(3); Head.Write(w); }
}

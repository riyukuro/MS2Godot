// Layouts from the restored client's CClubClientManager::OnClub (client/ms2/clubcli.cpp:792, @0x140b158c0; RecvOp::Club 0xF6,
// commonfiles/opcodes.h:249; gated on feature 0x56) and the records it reads (commonfiles/clubcommon.cpp): CClub::Read
// (@0x14020fd80), CClubMember::Read (@0x14020eba0), CClubMemberProxy::Read (@0x14020db80), Club::PacketInvite
// (@0x14020c720 read, @0x14020c670 write). The sends are the SendOp::Club 0x95 writers in clubcli.cpp.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// CClubMemberProxy (commonfiles/clubcommon.cpp): the character a club member stands for. Read (@0x14020db80): i64 account,
/// i64 character, name, u8 gender, i32 job code, i32 job, i16 level, i32 map id, u16 channel, the picture (ReadUnicodeStringA:
/// the same u16 + UTF-16 on the wire), i32 m_40, i32 m_44, i32 m_48, i64 m_50, then the trophy counts (Unk_IntTriple: 3 × i32).
/// The four home fields are the plot map, plot, apartment and plot expiry on the fork's writer; the client's own names for
/// them are STILL-OPEN.
/// </summary>
public sealed class ClubMemberProxy {
    public long AccountId;          // m_accountId
    public long CharacterId;        // m_characterId
    public string Name = "";
    public byte Gender;
    public int JobCode;
    public int Job;
    public short Level;
    public int MapId;
    public int Channel;             // m_channel: u16
    public string Picture = "";
    public int HomeMapId, HomePlot, HomeApartment;   // m_40, m_44, m_48 (the fork writer's plotMap, plot, apartment)
    public long HomeExpiry;         // m_50 (the fork writer's plot expiry)
    public (int Combat, int Adventure, int Life) Trophy;   // Unk_IntTriple

    /// <summary>Read (@0x14020db80).</summary>
    public static ClubMemberProxy Read(ByteReader r) => new() {
        AccountId = r.ReadLong(), CharacterId = r.ReadLong(), Name = r.ReadUnicodeString(), Gender = r.ReadByte(),
        JobCode = r.ReadInt(), Job = r.ReadInt(), Level = r.ReadShort(), MapId = r.ReadInt(), Channel = (ushort) r.ReadShort(),
        Picture = r.ReadUnicodeString(), HomeMapId = r.ReadInt(), HomePlot = r.ReadInt(), HomeApartment = r.ReadInt(),
        HomeExpiry = r.ReadLong(), Trophy = (r.ReadInt(), r.ReadInt(), r.ReadInt()),
    };

    /// <summary>ReadShort (@0x14020df70): name, job code, job, level and picture only.</summary>
    public void ReadShort(ByteReader r) {
        Name = r.ReadUnicodeString(); JobCode = r.ReadInt(); Job = r.ReadInt(); Level = r.ReadShort(); Picture = r.ReadUnicodeString();
    }

    /// <summary>CopyFrom (clubcommon.cpp:446): every field.</summary>
    public void CopyFrom(ClubMemberProxy o) {
        AccountId = o.AccountId; CharacterId = o.CharacterId; Name = o.Name; Gender = o.Gender; JobCode = o.JobCode; Job = o.Job;
        Level = o.Level; MapId = o.MapId; Channel = o.Channel; Picture = o.Picture; HomeMapId = o.HomeMapId; HomePlot = o.HomePlot;
        HomeApartment = o.HomeApartment; HomeExpiry = o.HomeExpiry; Trophy = o.Trophy;
    }
}

/// <summary>
/// CClubMember (commonfiles/clubcommon.cpp). Read (@0x14020eba0): u8 type (m_c8); for type 2 (a member): i64 m_18, the proxy
/// (Read), i64 join time (m_d0), i64 last online time (m_d8), u8 m_f0 (0 online, 1 offline); any other type: i64 m_18, then
/// the proxy's ReadShort. The constructor's Reset leaves m_f0 at 1.
/// </summary>
public sealed class ClubMember {
    public byte Type;               // m_c8: 2 = a member
    public long ClubId;             // m_18 (the fork's writer puts the club id here; CClub::FindMemberById compares it to a character id, STILL-OPEN)
    public ClubMemberProxy Info = new();   // m_info
    public long JoinTime;           // m_d0
    public long LastOnlineTime;     // m_d8
    public byte Offline = 1;        // m_f0: 0 online, 1 offline
    public int StagedMark;          // m_cc: FUN_140b12ad0 zeroes it when the club is established; the client never sets it from the wire (its meaning is STILL-OPEN)

    public bool IsOnline => Offline == 0;
    public bool IsOffline => Offline != 0;

    /// <summary>Read (@0x14020eba0).</summary>
    public static ClubMember Read(ByteReader r) {
        var m = new ClubMember { Type = r.ReadByte() };
        m.ClubId = r.ReadLong();
        if (m.Type == 2) { m.Info = ClubMemberProxy.Read(r); m.JoinTime = r.ReadLong(); m.LastOnlineTime = r.ReadLong(); m.Offline = r.ReadByte(); }
        else m.Info.ReadShort(r);
        return m;
    }

    /// <summary>CopyFrom (@0x14020e950).</summary>
    public void CopyFrom(ClubMember o) {
        ClubId = o.ClubId; Info.CopyFrom(o.Info); Type = o.Type; StagedMark = o.StagedMark; JoinTime = o.JoinTime;
        LastOnlineTime = o.LastOnlineTime; Offline = o.Offline;
    }
}

/// <summary>Club::PacketInvite (commonfiles/clubcommon.cpp:48): i64 invite id, then three strings (m_20, m_28, m_30), read by
/// FUN_14020c720 and written by FUN_14020c670 alike. The fork writes the club name, the leader's name and the invitee's.</summary>
public sealed class ClubInvite {
    public long InviteId;           // m_inviteId
    public string ClubName = "";    // m_20 (OnClub mode 7 formats string 0x348 with m_28, then m_20)
    public string LeaderName = "";  // m_28
    public string InviteeName = ""; // m_30

    public static ClubInvite Read(ByteReader r) => new() {
        InviteId = r.ReadLong(), ClubName = r.ReadUnicodeString(), LeaderName = r.ReadUnicodeString(), InviteeName = r.ReadUnicodeString(),
    };

    /// <summary>FUN_14020c670.</summary>
    public void Write(ByteWriter w) {
        w.WriteLong(InviteId); w.WriteUnicodeString(ClubName ?? ""); w.WriteUnicodeString(LeaderName ?? ""); w.WriteUnicodeString(InviteeName ?? "");
    }
}

/// <summary>
/// CClubCli (client/ms2/clubcli.cpp) as CClub (commonfiles/clubcommon.cpp) reads it. CClub::Read (@0x14020fd80): i64 id, name,
/// i64 leader account, i64 leader character, leader name, i64 creation time, u8 state (1 staged, 2 established), i32 buff id,
/// i32 buff level, i64 name change available time, then ReadMembers (@0x1402101e0): u8 count and that many CClubMember. The
/// members live in a map by name (case-insensitive, vfunc_4 @0x140210340): none is added at 10 members, a name already held is
/// replaced, and the member whose character id is the leader's becomes the leader when none is set yet.
/// </summary>
public sealed class ClubInfo {
    /// <summary>CClub::GetMaxMemberCount (clubcommon.cpp:772): m_48, set to 10 by the reset CClub::vfunc_0 (clubcommon.cpp:686) and by
    /// nothing else (the other m_48 writes are CClubMemberProxy's own field); vfunc_4 refuses an 11th member.</summary>
    public const int MaxMembers = 10;

    public long Id;                 // GetClubId
    public string Name = "";
    public long LeaderAccountId;
    public long LeaderCharacterId;
    public string LeaderName = "";
    public long CreationTime;
    public int State;               // 1 staged, 2 established
    public int BuffId;
    public int BuffLevel;
    public long NameChangeAvailableTime;
    readonly Dictionary<string, ClubMember> byName = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> order = new();   // the map's add order

    /// <summary>m_leader.</summary>
    public ClubMember Leader { get; set; }
    public int MemberCount => byName.Count;
    public IEnumerable<ClubMember> Members { get { foreach (var n in order) yield return byName[n]; } }

    public static ClubInfo Read(ByteReader r) {
        var c = new ClubInfo {
            Id = r.ReadLong(), Name = r.ReadUnicodeString(), LeaderAccountId = r.ReadLong(), LeaderCharacterId = r.ReadLong(),
            LeaderName = r.ReadUnicodeString(), CreationTime = r.ReadLong(), State = r.ReadByte(), BuffId = r.ReadInt(), BuffLevel = r.ReadInt(),
            NameChangeAvailableTime = r.ReadLong(),
        };
        int count = r.ReadByte();
        for (int i = 0; i < count; i++) c.AddMember(ClubMember.Read(r));
        return c;
    }

    /// <summary>vfunc_4 (@0x140210340).</summary>
    public bool AddMember(ClubMember m) {
        if (m == null || byName.Count >= MaxMembers) return false;
        string name = m.Info.Name;
        if (!byName.ContainsKey(name)) order.Add(name);
        byName[name] = m;
        if (Leader == null && m.Info.CharacterId == LeaderCharacterId) Leader = m;
        return true;
    }

    /// <summary>vfunc_5 (@0x1402104e0).</summary>
    public void RemoveMember(string name) { if (byName.Remove(name)) order.RemoveAll(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)); }

    /// <summary>FindMemberByName (@0x140210560).</summary>
    public ClubMember FindMember(string name) => name != null && byName.TryGetValue(name, out var m) ? m : null;

    /// <summary>CClubCli::FindMemberById (@0x140b12850): by the proxy's character id.</summary>
    public ClubMember FindMemberById(long characterId) => Members.FirstOrDefault(m => m.Info.CharacterId == characterId);

    /// <summary>CClubCli::CountOnlineMembers (@0x140b129c0): the members whose m_f0 is 0.</summary>
    public int CountOnlineMembers() => Members.Count(m => m.Offline == 0);

    /// <summary>IsLeaderName (@0x140211080): the named member is the leader's character.</summary>
    public bool IsLeaderName(string name) => FindMember(name) is { } m && m.Info.CharacterId == LeaderCharacterId;

    /// <summary>RenameMember (@0x1402107a0).</summary>
    public void RenameMember(string oldName, string newName) {
        if (!byName.TryGetValue(oldName, out var m)) return;
        int at = order.FindIndex(n => string.Equals(n, oldName, StringComparison.OrdinalIgnoreCase));
        byName.Remove(oldName);
        m.Info.Name = newName;
        if (!byName.ContainsKey(newName)) { if (at >= 0) order[at] = newName; else order.Add(newName); }
        else if (at >= 0) order.RemoveAt(at);
        byName[newName] = m;
    }

    /// <summary>SetLeaderInfo.</summary>
    public void SetLeaderInfo(long account, long character, string name) { LeaderAccountId = account; LeaderCharacterId = character; LeaderName = name; }
}

/// <summary>
/// One Club packet (RecvOp 0xF6; GMS2 0xF8), read as CClubClientManager::OnClub does: u8 mode, then the body of the mode. The
/// fields each mode fills (the rest keep their defaults):
/// 0 (OnClubAdded) and 2 (FUN_140b166d0, a staged club): Club;
/// 1 (FUN_140b16650) and 12 (FUN_140b17530): ClubId, Name, read and dropped by the client; 4 (FUN_140b16a70): ClubId, u8 Result;
/// 5 (FUN_140b16b20): ClubId, i32 Result; 6 (FUN_140b16bc0): ClubId, Name; 7 (FUN_140b16d20): Invite; 8 (FUN_140b17150): Invite,
/// i32 Result; 9 (FUN_140b17210): ClubId, Name, u8 Type, u8 Code; 10 (FUN_140b173f0): ClubId; 13 (FUN_140b17600): ClubId, BuffId,
/// BuffLevel, read and dropped; 15 (FUN_140b176e0 into CClubCli::FUN_140b12ad0): ClubId, i32 Result, Name; 16 (FUN_140b17780):
/// ClubId, Name, i32 Result; 17 (CClubCli::FUN_140b12d70): ClubId, Name (the one who invited), Member; 18 (CClubCli::FUN_140b13060),
/// 19 (OnMemberLogin), 25 (CClubCli::FUN_140b13dc0, the same read as 18 with a line that has no club name) and 28
/// (CClubCli::FUN_140b14110): ClubId, Name; 20 (OnMemberLogout): ClubId, Name, Time; 21 (CClubCli::FUN_140b135d0): ClubId, Name,
/// OtherName, u8 Flag; 22 (OnPacketClubBuff): ClubId, BuffId, BuffLevel; 23 (CClubCli::FUN_140b13b50): ClubId, Name, MapId;
/// 24 (CClubCli::FUN_140b13c60): ClubId, Name, Info (the full proxy); 26 (OnPacketClubRename): ClubId, Name, Time; 27
/// (OnPacketMemberRename): ClubId, Name (old), OtherName (new); 29 (OnClubError): u8 Kind, i32 Result; 30 (FUN_140b18260): ClubId,
/// Name, OtherName, read and only looked up in the world by the client.
/// A mode the switch does not hold (3, 11, 14, 31 and up) asserts in the client: <see cref="Read"/> returns null for it.
/// </summary>
public sealed class ClubPacket {
    public byte Mode;
    public long ClubId;
    public string Name = "";
    public string OtherName = "";
    public ClubInfo Club;
    public ClubInvite Invite;
    public ClubMember Member;
    public ClubMemberProxy Info;
    public int Result;
    public byte Type, Code, Kind, Flag;
    public int BuffId, BuffLevel, MapId;
    public long Time;
    /// <summary>Mode 24 on GMS2: the upstream server writes the whole member record after the proxy (its ClubMember.WriteInfo:
    /// i64 join time, i64 last online time, u8 offline), which the client's FUN_140b13c60 never reads (CInPacket stops at the
    /// proxy). Read so the packet is not refused, kept raw and not applied: the client copies the proxy only.</summary>
    public (long JoinTime, long LastOnlineTime, byte Offline)? Gms2MemberTail;

    /// <summary>The modes OnClub's switch holds.</summary>
    public static bool IsClientMode(int mode) => mode is 0 or 1 or 2 or (>= 4 and <= 10) or 12 or 13 or (>= 15 and <= 30);

    public static ClubPacket Read(ByteReader r) => Read(r, ProtocolProfile.Kms2525);

    public static ClubPacket Read(ByteReader r, ProtocolProfile profile) {
        byte mode = r.ReadByte();
        if (!IsClientMode(mode)) return null;
        var p = new ClubPacket { Mode = mode };
        switch (mode) {
            case 0: case 2: p.Club = ClubInfo.Read(r); break;
            case 1: case 12: case 6: case 18: case 19: case 25: case 28: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); break;
            case 4: p.ClubId = r.ReadLong(); p.Result = r.ReadByte(); break;
            case 5: p.ClubId = r.ReadLong(); p.Result = r.ReadInt(); break;
            case 7: p.Invite = ClubInvite.Read(r); break;
            case 8: p.Invite = ClubInvite.Read(r); p.Result = r.ReadInt(); break;
            case 9: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.Type = r.ReadByte(); p.Code = r.ReadByte(); break;
            case 10: p.ClubId = r.ReadLong(); break;
            case 13: case 22: p.ClubId = r.ReadLong(); p.BuffId = r.ReadInt(); p.BuffLevel = r.ReadInt(); break;
            case 15: p.ClubId = r.ReadLong(); p.Result = r.ReadInt(); p.Name = r.ReadUnicodeString(); break;
            case 16: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.Result = r.ReadInt(); break;
            case 17: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.Member = ClubMember.Read(r); break;
            case 20: case 26: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.Time = r.ReadLong(); break;
            case 21: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.OtherName = r.ReadUnicodeString(); p.Flag = r.ReadByte(); break;
            case 23: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.MapId = r.ReadInt(); break;
            case 24:
                p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.Info = ClubMemberProxy.Read(r);
                if (profile.IsGms2 && r.Available == 17) p.Gms2MemberTail = (r.ReadLong(), r.ReadLong(), r.ReadByte());
                break;
            case 27: case 30: p.ClubId = r.ReadLong(); p.Name = r.ReadUnicodeString(); p.OtherName = r.ReadUnicodeString(); break;
            case 29: p.Kind = r.ReadByte(); p.Result = r.ReadInt(); break;
        }
        r.ExpectEnd($"Club mode {mode}");
        return p;
    }
}

// The SendOp::Club (0x95; GMS2 0x96) writers of CClubClientManager / CClubCli (clubcli.cpp). The checks before a send are the
// book's (ClubBook); these only write.

/// <summary>CClubClientManager::FUN_140b15c10 (clubcli.cpp:890): create a club from the party (Club u8 1, name).</summary>
public sealed record ClubCreateRequest(string Name) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(1); w.WriteUnicodeString(Name ?? ""); }
}

/// <summary>CClubClientManager::SendClubMode3 (clubcli.cpp:933, @0x140b15f40): answer a staged club (Club u8 3, i64 club id, i32 code: 0 yes, 0x4c no).</summary>
public sealed record ClubStagedAnswerRequest(long ClubId, int Code) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(3); w.WriteLong(ClubId); w.WriteInt(Code); }
}

/// <summary>CClubCli::FUN_140b14230 (clubcli.cpp:438, @0x140b14230): invite a character (Club u8 6, i64 club id, name).</summary>
public sealed record ClubInviteRequest(long ClubId, string Name) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(6); w.WriteLong(ClubId); w.WriteUnicodeString(Name ?? ""); }
}

/// <summary>CClubClientManager::SendClubMode8 (clubcli.cpp:966, @0x140b161a0): answer an invite (Club u8 8, the invite as FUN_14020c670 writes it, u8 accept).</summary>
public sealed record ClubInviteAnswerRequest(ClubInvite Invite, bool Accept) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(8); Invite.Write(w); w.WriteByte((byte) (Accept ? 1 : 0)); }
}

/// <summary>CClubCli::SendClubMode10 (clubcli.cpp:464, @0x140b14480): leave a club (Club u8 10, i64 club id).</summary>
public sealed record ClubLeaveRequest(long ClubId) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(10); w.WriteLong(ClubId); }
}

/// <summary>CClubCli::SendClubMode12 (clubcli.cpp:476, @0x140b14530): hand the club to a member (Club u8 12, i64 club id, name).</summary>
public sealed record ClubChangeLeaderRequest(long ClubId, string Name) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(12); w.WriteLong(ClubId); w.WriteUnicodeString(Name ?? ""); }
}

/// <summary>CClubCli::FUN_140b146e0 (clubcli.cpp:496, @0x140b146e0): pick the club buff (Club u8 13, i64 club id, i32 buff id, i32 level).</summary>
public sealed record ClubBuffRequest(long ClubId, int BuffId, int BuffLevel) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(13); w.WriteLong(ClubId); w.WriteInt(BuffId); w.WriteInt(BuffLevel); }
}

/// <summary>CClubCli::SendClubMode14 (clubcli.cpp:523, @0x140b14900): rename the club (Club u8 14, i64 club id, new name).</summary>
public sealed record ClubRenameRequest(long ClubId, string NewName) : IOutPacket {
    public Outbound Op => Outbound.Club;
    public void Write(ByteWriter w) { w.WriteByte(14); w.WriteLong(ClubId); w.WriteUnicodeString(NewName ?? ""); }
}

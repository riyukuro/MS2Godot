using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// HomeBlockInfo::Read (@0x1402706f0, commonstruct_wa.cpp:826): i64 id (m_18), i64 m_20, i64 m_28, the name, u16 level
/// (m_38), i32 job group (m_3c), i32 job code (m_40), the profile path (m_48) and the memo (m_50). HomeBlockManager::ToBuddy
/// (@0x140a47d10) makes the community row's CBuddy of it: id, m_48 = m_20, account = m_28, name, level, job, profile and memo.
/// </summary>
public sealed record HomeBlockEntry(long Id, long AccountId, long CharacterId, string Name, ushort Level, int JobGroup, int JobCode,
    string ProfilePath, string Memo)
{
    public static HomeBlockEntry Read(ByteReader r)
    {
        long id = r.ReadLong(), account = r.ReadLong(), character = r.ReadLong();
        string name = r.ReadUnicodeString();
        ushort level = (ushort) r.ReadShort();
        int group = r.ReadInt(), code = r.ReadInt();
        string profile = r.ReadUnicodeString();
        return new HomeBlockEntry(id, account, character, name, level, group, code, profile, r.ReadUnicodeString());
    }

    /// <summary>ToBuddy (@0x140a47d10).</summary>
    public BuddyInfo ToBuddy(string memo) => new()
    {
        Id = Id, AccountId = AccountId, CharacterId = CharacterId, Name = Name ?? "", Level = Level, JobGroup = JobGroup,
        JobCode = JobCode, ProfilePath = ProfilePath ?? "", Memo = memo ?? "",
    };

    /// <summary>The log text leaves the names and the memo out.</summary>
    public override string ToString() => $"HomeBlockEntry {{ Id = {Id}, CharacterId = {CharacterId} }}";
}

/// <summary>
/// HomeBlock (RecvOp 0x138; the GMS2 client has none): CSceneStateGame::OnHomeBlock @0x14173fc00 (scenestategame.cpp:5437) runs
/// HomeBlockManager::OnPacket (@0x140a46b90, homeblockmanager.cpp:56), a u8 mode: 4 the list (i32 count, the entries),
/// 2 one added (an entry), 3 one removed (i64 id), 5 a memo changed (i64 id, the memo), 6 a result (i32). Another mode reads
/// nothing.
/// </summary>
public abstract record HomeBlockPacket
{
    public sealed record List(HomeBlockEntry[] Entries) : HomeBlockPacket
    {
        public override string ToString() => $"List {{ Count = {Entries.Length} }}";
    }
    public sealed record Added(HomeBlockEntry Entry) : HomeBlockPacket;
    public sealed record Removed(long Id) : HomeBlockPacket;
    public sealed record MemoChanged(long Id, string Memo) : HomeBlockPacket
    {
        public override string ToString() => $"MemoChanged {{ Id = {Id} }}";
    }
    public sealed record Result(int Code) : HomeBlockPacket;
    public sealed record Other(byte RawMode) : HomeBlockPacket;

    /// <summary>The mode byte read (UICommunityQueryDialog::vfunc_79 closes on 2, 3 and 5).</summary>
    public byte Mode => this switch { List => 4, Added => 2, Removed => 3, MemoChanged => 5, Result => 6, Other o => o.RawMode, _ => 0 };

    public static HomeBlockPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case 4:
            {
                // FUN_140a46c60: the count is an unsigned i32.
                uint count = (uint) r.ReadInt();
                var list = new System.Collections.Generic.List<HomeBlockEntry>();
                for (uint i = 0; i < count; i++) list.Add(HomeBlockEntry.Read(r));
                return new List(list.ToArray());
            }
            case 2: return new Added(HomeBlockEntry.Read(r));
            case 3: return new Removed(r.ReadLong());
            case 5: { long id = r.ReadLong(); return new MemoChanged(id, r.ReadUnicodeString()); }
            case 6: return new Result(r.ReadInt());
            default: return new Other(mode);
        }
    }
}

/// <summary>
/// HomeBlockManager's sends (SendOp::HomeBlock 0xC1, GMS2 0xC3; KMS only): mode 2 a home block (i64 id, the memo:
/// FUN_140a46e50 with the actor's id, FUN_140a46f00 with an id), mode 3 its removal (i64 id: RequestRemove @0x140a47060) and
/// mode 5 its memo (i64 id, the memo: FUN_140a47c80).
/// </summary>
public sealed record HomeBlockRequest(byte Mode, long Id, string Memo) : IOutPacket
{
    public const byte AddMode = 2, RemoveMode = 3, MemoMode = 5;
    public static HomeBlockRequest Add(long id, string memo) => new(AddMode, id, memo ?? "");
    public static HomeBlockRequest Remove(long id) => new(RemoveMode, id, null);
    public static HomeBlockRequest EditMemo(long id, string memo) => new(MemoMode, id, memo ?? "");

    public Outbound Op => Outbound.HomeBlock;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        w.WriteLong(Id);
        if (Mode != RemoveMode) w.WriteUnicodeString(Memo ?? "");
    }
    public override string ToString() => $"HomeBlockRequest {{ Mode = {Mode}, Id = {Id} }}";
}

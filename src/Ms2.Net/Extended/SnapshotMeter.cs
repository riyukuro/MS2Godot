using System.Buffers.Binary;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Extended;

/// <summary>Whose fight a snapshot meter shows: the party's or the character's own.</summary>
public enum MeterDialog : byte { Party, Solo }

/// <summary>What a breakdown takes apart.</summary>
public enum MeterTopic : byte { Damage, OwnDamage, RaidDamage, Healing }

/// <summary>What an entry of a breakdown stands for. That <see cref="KillHeal"/> is the health a kill gives back is known by its name alone
/// (inferred); what its number stands for is not known.</summary>
public enum MeterSource : byte { Skill, Buff, Pet, KillHeal }

/// <summary>What a character did to all enemies, or to bosses alone. The rates count in 1/10000.
/// <para>Inferred from the names, the bounds and the breakdowns, not proven: <see cref="RaidDamage"/> has what its buffs gave to others on
/// top, <see cref="OwnDamage"/> is without what the buffs of others gave to it. Nothing is computed from that meaning, the values are shown
/// as they come.</para></summary>
public readonly record struct MeterLine(long Damage, long PerSecond, ushort Share, ushort Accuracy, ushort Critical, int Hits, int Misses,
    long RaidDamage, long RaidPerSecond, long OwnDamage)
{
    internal const int Size = 54;

    internal static bool TryRead(ReadOnlySpan<byte> b, out MeterLine line)
    {
        line = new(MeterBody.Long(b), MeterBody.Long(b[8..]), MeterBody.Rate(b[16..]), MeterBody.Rate(b[18..]), MeterBody.Rate(b[20..]), MeterBody.Int(b[22..]), MeterBody.Int(b[26..]),
            MeterBody.Long(b[30..]), MeterBody.Long(b[38..]), MeterBody.Long(b[46..]));
        return line.Damage >= 0 && line.PerSecond >= 0 && Math.Max(line.Share, Math.Max(line.Accuracy, line.Critical)) <= MeterSnapshot.Whole && line.Hits >= 0 && line.Misses >= 0
            && line.RaidDamage >= 0 && line.RaidPerSecond >= 0 && line.OwnDamage >= 0 && line.OwnDamage <= line.Damage && line.OwnDamage <= line.RaidDamage;
    }
}

/// <summary>One character of a snapshot.</summary>
public readonly record struct MeterMember(long CharacterId, MeterLine All, MeterLine Boss, long Taken, long Exp, long Meso, int Kills,
    long HealSelf, long HealOther, ushort HealShare, ushort HealCritical, int HealTicks)
{
    internal const int Size = 60 + 2 * MeterLine.Size;

    internal static bool TryRead(ReadOnlySpan<byte> b, out MeterMember row)
    {
        row = default;
        if (!MeterLine.TryRead(b[8..], out var all) || !MeterLine.TryRead(b[(8 + MeterLine.Size)..], out var boss)) return false;
        long id = MeterBody.Long(b);
        b = b[(8 + 2 * MeterLine.Size)..];
        row = new(id, all, boss, MeterBody.Long(b), MeterBody.Long(b[8..]), MeterBody.Long(b[16..]), MeterBody.Int(b[24..]),
            MeterBody.Long(b[28..]), MeterBody.Long(b[36..]), MeterBody.Rate(b[44..]), MeterBody.Rate(b[46..]), MeterBody.Int(b[48..]));
        return id > 0 && row.Taken >= 0 && row.Exp >= 0 && row.Meso >= 0 && row.Kills >= 0 && row.HealSelf >= 0 && row.HealOther >= 0
            && Math.Max(row.HealShare, row.HealCritical) <= MeterSnapshot.Whole && row.HealTicks >= 0;
    }
}

static class MeterBody
{
    internal static long Long(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt64LittleEndian(b);
    internal static int Int(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32LittleEndian(b);
    internal static ushort Rate(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt16LittleEndian(b);
}

/// <summary>
/// 0xE010 from a server of the extended dialect, kind <see cref="Kind"/>: a fight as the server counts it. Body, little endian: u8 kind, u8
/// dialog (<see cref="MeterDialog"/>), i32 milliseconds of the fight, u8 whether it is over, i32 dungeon, i32 milliseconds its gains are
/// counted over, u16 rows (at most <see cref="Most"/>), and per row i64 character, the line for all enemies, the line for bosses, i64 damage
/// taken, i64 experience, i64 mesos, i32 kills, i64 healing on itself, i64 on others, u16 share of the healing, u16 its critical rate, i32
/// its ticks. A line is i64 damage, i64 a second, u16 share, u16 hit rate, u16 critical rate (each at most <see cref="Whole"/>), i32 hits,
/// i32 misses, i64 raid damage, i64 a second, i64 own damage (at most the damage, and at most the raid damage). No value but the
/// dungeon is negative and nothing follows the rows; any other body is malformed and leaves the snapshot as it was.
/// <para>A snapshot comes again and again: it is read into the same object, and reading allocates nothing.</para>
/// </summary>
public sealed class MeterSnapshot
{
    public const ushort Op = 0xE010;
    public const byte Kind = 0;
    public const int Most = 64, Whole = 10000;
    const int Head = 17;

    MeterMember[] rows = [];
    public MeterDialog Dialog { get; private set; }
    public int FightMs { get; private set; }
    public bool Ended { get; private set; }
    public int DungeonId { get; private set; }
    public int GainMs { get; private set; }
    public int Count { get; private set; }
    public ReadOnlySpan<MeterMember> Rows => rows.AsSpan(0, Count);

    /// <summary>Which dialog's snapshot a body is, before it is read; false when it is no snapshot.</summary>
    public static bool IsSnapshot(ReadOnlySpan<byte> body, out MeterDialog dialog)
    {
        dialog = body.Length >= Head ? (MeterDialog)body[1] : default;
        return body.Length >= Head && body[0] == Kind && dialog <= MeterDialog.Solo;
    }

    /// <summary>Takes over a body whole, or not at all when it is malformed.</summary>
    public bool Read(ReadOnlySpan<byte> body)
    {
        if (!IsSnapshot(body, out var dialog)) return false;
        int fight = MeterBody.Int(body[2..]), dungeon = MeterBody.Int(body[7..]), gain = MeterBody.Int(body[11..]), count = MeterBody.Rate(body[15..]);
        byte ended = body[6];
        body = body[Head..];
        if (fight < 0 || ended > 1 || gain < 0 || count > Most || body.Length != count * MeterMember.Size) return false;
        for (int i = 0; i < count; i++) if (!MeterMember.TryRead(body[(i * MeterMember.Size)..], out _)) return false;
        if (rows.Length < count) rows = new MeterMember[Math.Max(count, 10)];
        for (int i = 0; i < count; i++) MeterMember.TryRead(body[(i * MeterMember.Size)..], out rows[i]);
        (Dialog, FightMs, Ended, DungeonId, GainMs, Count) = (dialog, fight, ended == 1, dungeon, gain, count);
        return true;
    }

    /// <summary>Nothing has come yet.</summary>
    public void Empty() => (FightMs, Ended, DungeonId, GainMs, Count) = (0, false, 0, 0, 0);
}

/// <summary>What one skill, buff or pet, or healing for kills, had a part of. Any number is taken: one the data does not know has no name
/// and no icon, and that is all.</summary>
public readonly record struct MeterPiece(MeterSource Source, int Id, long Amount);

/// <summary>A part of a breakdown: its entries and the <paramref name="Other"/> that none of them names add up to its total.</summary>
public readonly record struct MeterSection(long Total, MeterPiece[] Entries, long Other);

/// <summary>What was asked to be taken apart: whose value, of which meter, and which.</summary>
public readonly record struct MeterQuestion(MeterDialog Dialog, long CharacterId, bool BossOnly, MeterTopic View);

/// <summary>
/// 0xE010 from a server of the extended dialect, kind <see cref="Kind"/>: the answer to a <see cref="MeterBreakdownRequest"/>. Body, little
/// endian: u8 kind, the question (u8 dialog, i64 character, u8 bosses only, u8 view), i32 milliseconds of the fight, i64 total, i64 a second,
/// then one section for <see cref="MeterTopic.OwnDamage"/> and two for the others: i64 total, u8 entries, per entry u8 source, i32 id, i64
/// amount, and i64 for the rest. For <see cref="MeterTopic.Damage"/> the first section is the total and the second a part of it, for the others
/// the sections add up to the total. No value but an entry's id is negative and nothing follows; any other body is malformed and ignored whole.
/// </summary>
public sealed class MeterBreakdown
{
    public const byte Kind = 1;
    const int Head = 32, EntryBytes = 13;

    public MeterQuestion Question { get; private init; }
    public int FightMs { get; private init; }
    public long Total { get; private init; }
    public long PerSecond { get; private init; }
    public MeterSection[] Sections { get; private init; }

    /// <summary>How many sections a view has.</summary>
    public static int SectionsOf(MeterTopic view) => view == MeterTopic.OwnDamage ? 1 : 2;

    public static bool TryRead(ReadOnlySpan<byte> body, out MeterBreakdown message)
    {
        message = null;
        if (body.Length < Head || body[0] != Kind) return false;
        var q = new MeterQuestion((MeterDialog)body[1], MeterBody.Long(body[2..]), body[10] == 1, (MeterTopic)body[11]);
        if (q.Dialog > MeterDialog.Solo || q.CharacterId <= 0 || body[10] > 1 || q.View > MeterTopic.Healing) return false;
        int fight = MeterBody.Int(body[12..]);
        long total = MeterBody.Long(body[16..]), second = MeterBody.Long(body[24..]);
        if (fight < 0 || total < 0 || second < 0) return false;
        body = body[Head..];
        var sections = new MeterSection[SectionsOf(q.View)];
        long left = total;
        for (int i = 0; i < sections.Length; i++)
        {
            if (!Section(ref body, out sections[i]) || sections[i].Total > left) return false;
            if (q.View != MeterTopic.Damage) left -= sections[i].Total;
        }
        if (!body.IsEmpty || (q.View == MeterTopic.Damage ? sections[0].Total != total : left != 0)) return false;
        message = new() { Question = q, FightMs = fight, Total = total, PerSecond = second, Sections = sections };
        return true;
    }

    static bool Section(ref ReadOnlySpan<byte> body, out MeterSection section)
    {
        section = default;
        if (body.Length < 9) return false;
        long total = MeterBody.Long(body), left = total;
        int count = body[8];
        body = body[9..];
        if (total < 0 || body.Length < count * EntryBytes + 8) return false;
        var entries = new MeterPiece[count];
        for (int i = 0; i < count; i++, body = body[EntryBytes..])
        {
            var e = entries[i] = new((MeterSource)body[0], MeterBody.Int(body[1..]), MeterBody.Long(body[5..]));
            if (e.Source > MeterSource.KillHeal || e.Amount < 0 || e.Amount > left) return false;
            left -= e.Amount;
        }
        if (MeterBody.Long(body) != left) return false;
        body = body[8..];
        section = new(total, entries, left);
        return true;
    }
}

/// <summary>
/// 0xE010 to a server of the extended dialect: u8 command (<see cref="Open"/>, <see cref="Close"/>, <see cref="Reset"/>), u8 dialog. Only the
/// extended profile has a number for it, so no other connection can send it.
/// </summary>
public sealed record MeterRequest(byte Command, MeterDialog Dialog) : IOutPacket
{
    public const byte Open = 0, Close = 1, Reset = 2;
    public Outbound Op => (Outbound)MeterSnapshot.Op;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        w.WriteByte((byte)Dialog);
    }
}

/// <summary>0xE010 to a server of the extended dialect, command 3: u8 dialog, i64 character, u8 bosses only, u8 view. Its answer is a
/// <see cref="MeterBreakdown"/>.</summary>
public sealed record MeterBreakdownRequest(MeterQuestion Question) : IOutPacket
{
    public const byte Command = 3;
    public Outbound Op => (Outbound)MeterSnapshot.Op;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        w.WriteByte((byte)Question.Dialog);
        w.WriteLong(Question.CharacterId);
        w.WriteBool(Question.BossOnly);
        w.WriteByte((byte)Question.View);
    }
}

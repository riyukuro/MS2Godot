using System.Buffers.Binary;
using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

/// <summary>A fight as the server would count it, for the offline shots and the checks: packets, so that they go the whole way.</summary>
public static class SnapshotMeterFixture
{
    /// <summary>A snapshot of <paramref name="characters"/>, the first the strongest; <paramref name="step"/> moves the fight on.</summary>
    public static byte[] Snapshot(MeterDialog dialog, ReadOnlySpan<long> characters, int step = 0)
    {
        int seconds = 95 + step;
        var rows = new MeterMember[characters.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            long damage = (48_250_000L - 6_310_000L * Math.Min(i, 6)) * seconds / 95, boss = damage * 7 / 10, gifts = i % 2 == 0 ? damage / 8 : damage / 40, got = i % 2 == 0 ? damage / 60 : damage / 9;
            MeterLine Line(long d, int hits) => new(d, d / seconds, (ushort)(10000 / rows.Length), (ushort)(9850 - 120 * i), (ushort)(4120 + 310 * i), hits, hits / 60, d + gifts, (d + gifts) / seconds, d - Math.Min(got, d));
            rows[i] = new(characters[i], Line(damage, 640 - 30 * i), Line(boss, 410 - 20 * i), 182_400 + 65_000 * i, 1_204_000, 35_120 - 900 * i, 42 - 3 * i,
                310_000 + 21_000 * i, i == 1 ? 5_400_000 : 0, 1000, 2500, 80);
        }
        return Write(dialog, seconds * 1000, false, 0, seconds * 1000, rows);
    }

    public static byte[] Write(MeterDialog dialog, int fightMs, bool ended, int dungeon, int gainMs, params MeterMember[] rows)
    {
        var b = new Body();
        b.Byte(MeterSnapshot.Kind); b.Byte((byte)dialog); b.Int(fightMs); b.Byte(ended ? (byte)1 : (byte)0); b.Int(dungeon); b.Int(gainMs); b.Short((ushort)rows.Length);
        foreach (var r in rows)
        {
            b.Long(r.CharacterId); Line(r.All); Line(r.Boss);
            b.Long(r.Taken); b.Long(r.Exp); b.Long(r.Meso); b.Int(r.Kills); b.Long(r.HealSelf); b.Long(r.HealOther); b.Short(r.HealShare); b.Short(r.HealCritical); b.Int(r.HealTicks);
        }
        return b.Done;

        void Line(in MeterLine l)
        {
            b.Long(l.Damage); b.Long(l.PerSecond); b.Short(l.Share); b.Short(l.Accuracy); b.Short(l.Critical); b.Int(l.Hits); b.Int(l.Misses);
            b.Long(l.RaidDamage); b.Long(l.RaidPerSecond); b.Long(l.OwnDamage);
        }
    }

    /// <summary>The answer to a question, out of these entries: the largest first, a tenth of the total named by none.</summary>
    public static byte[] Answer(MeterQuestion q, int fightMs, long total, params (MeterSource Source, int Id)[] entries)
    {
        long named = total * 9 / 10, weights = entries.Length * (entries.Length + 1L) / 2;
        var pieces = new MeterPiece[entries.Length];
        for (int i = 0; i < pieces.Length; i++) pieces[i] = new(entries[i].Source, entries[i].Id, named / Math.Max(1, weights) * (pieces.Length - i));
        // the damage view's second section is a part of the first; those of the others share the total
        int cut = MeterBreakdown.SectionsOf(q.View) == 1 ? pieces.Length : (pieces.Length + 1) / 2;
        var tail = pieces[cut..];
        long second = tail.Sum(static p => p.Amount);
        var sections = q.View switch
        {
            MeterTopic.OwnDamage => new[] { Whole(pieces, total) },
            MeterTopic.Damage => [Whole(pieces, total), Whole(tail, second)],
            _ => [Whole(pieces[..cut], total - second), Whole(tail, second)],
        };
        return WriteAnswer(q, fightMs, total, total * 1000 / Math.Max(1, fightMs), sections);
    }

    /// <summary>The first skills the data names.</summary>
    public static int[] Skills(GameTables tables, int count) =>
        [.. Enumerable.Range(10000001, 400).Concat(Enumerable.Range(10100001, 1200)).Where(id => !string.IsNullOrEmpty(tables.SkillName((uint)id))).Take(count)];

    static MeterSection Whole(MeterPiece[] pieces, long total) => new(total, pieces, total - pieces.Sum(static p => p.Amount));

    public static byte[] WriteAnswer(MeterQuestion q, int fightMs, long total, long perSecond, params MeterSection[] sections)
    {
        var b = new Body();
        b.Byte(MeterBreakdown.Kind); b.Byte((byte)q.Dialog); b.Long(q.CharacterId); b.Byte(q.BossOnly ? (byte)1 : (byte)0); b.Byte((byte)q.View);
        b.Int(fightMs); b.Long(total); b.Long(perSecond);
        foreach (var s in sections)
        {
            b.Long(s.Total); b.Byte((byte)s.Entries.Length);
            foreach (var e in s.Entries) { b.Byte((byte)e.Source); b.Int(e.Id); b.Long(e.Amount); }
            b.Long(s.Other);
        }
        return b.Done;
    }

    sealed class Body
    {
        readonly List<byte> bytes = [];
        public byte[] Done => [.. bytes];
        public void Byte(byte v) => bytes.Add(v);
        public void Short(ushort v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); bytes.AddRange(b); }
        public void Int(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); bytes.AddRange(b); }
        public void Long(long v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteInt64LittleEndian(b, v); bytes.AddRange(b); }
    }
}

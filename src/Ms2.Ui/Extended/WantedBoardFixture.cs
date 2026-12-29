using System.Buffers.Binary;
using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

/// <summary>A board as the server would post it, for the offline shots and the checks: packets, so that they go the whole way.</summary>
public static class WantedBoardFixture
{
    /// <summary>An opened board with a notice of each kind and state the data has; two are held.</summary>
    public static byte[] Body(WantedBoardTable table, int seconds = 5 * 3600 + 12 * 60 + 7) => Write(WantedBoardMessage.Open, seconds, Notices(table));

    public static WantedNotice[] Notices(WantedBoardTable table)
    {
        int[] Of(WantedKind kind, int n) => table.Posters.Where(p => p.Value.Kind == kind).Select(static p => p.Key).Order().Chunk(7).Select(static c => c[0]).Take(n).ToArray();
        var (hunts, elites, bosses, errands) = (Of(WantedKind.Hunt, 3), Of(WantedKind.Elite, 2), Of(WantedKind.FieldBoss, 1), Of(WantedKind.Errand, 2));
        return
        [
            .. hunts.Select(static (q, i) => new WantedNotice(q, (WantedState)i, 12 * i, i == 2 ? 24 : 30, 0, 0)),
            .. elites.Select(static (q, i) => new WantedNotice(q, i == 0 ? WantedState.Open : WantedState.Claimed, 0, 1, 0, 0)),
            .. bosses.Select(static q => new WantedNotice(q, WantedState.Open, 0, 1, 2000422, 4210)),
            .. errands.Select(static q => new WantedNotice(q, WantedState.Open, 0, 10, 0, 0)),
        ];
    }

    public static byte[] Write(byte kind, int seconds, params WantedNotice[] notices)
    {
        var b = new List<byte> { kind };
        Int(seconds);
        b.Add((byte)notices.Length);
        foreach (var n in notices)
        {
            Int(n.QuestId);
            b.Add((byte)n.State);
            Int(n.Progress); Int(n.Goal); Int(n.BossMapId); Int(n.BossSpawnSeconds);
        }
        return [.. b];

        void Int(int v)
        {
            Span<byte> four = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(four, v);
            b.AddRange(four);
        }
    }
}

using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>One term tag (TermTagContext::Read @0x140866900, commonfiles/termtagcontext.cpp): i32 id, unicode name, i64 start, i64 end, bool
/// (m_48: a quest of the tag needs the character's time not before the start).</summary>
public sealed record TermTagContext(int Id, string Name, long Start, long End, bool CheckCharacterTime)
{
    public static TermTagContext Read(ByteReader r) => new(r.ReadInt(), r.ReadUnicodeString(), r.ReadLong(), r.ReadLong(), r.ReadBool());

    /// <summary>IsActiveAt (@0x140866820): Start &lt;= t &lt; End.</summary>
    public bool IsActiveAt(long t) => Start <= t && t < End;
}

/// <summary>
/// Inbound TermTag (RecvOp 0x137, no GMS2 row): TermTagManagerCli::OnPacket (@0x140ad5f00) reads a u8 mode.
/// 0 (OnLoad @0x140ad5fa0): i32 finished count, i32 running count, the finished contexts, then the running ones;
/// 1 (OnStart @0x140ad63d0): i32 count, contexts that start running;
/// 2 (OnEnd @0x140ad65f0): i32 count, contexts that stop running and become finished.
/// Any other mode reads nothing.
/// </summary>
public sealed record TermTagMessage(byte Mode, IReadOnlyList<TermTagContext> Finished, IReadOnlyList<TermTagContext> Running)
{
    public static TermTagMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var finished = new List<TermTagContext>();
        var running = new List<TermTagContext>();
        switch (mode)
        {
            case 0:
            {
                int nFinished = r.ReadInt(), nRunning = r.ReadInt();
                for (int i = 0; i < nFinished; i++) finished.Add(TermTagContext.Read(r));
                for (int i = 0; i < nRunning; i++) running.Add(TermTagContext.Read(r));
                break;
            }
            case 1:
            {
                int n = r.ReadInt();
                for (int i = 0; i < n; i++) running.Add(TermTagContext.Read(r));
                break;
            }
            case 2:
            {
                int n = r.ReadInt();
                for (int i = 0; i < n; i++) finished.Add(TermTagContext.Read(r));
                break;
            }
        }
        return new TermTagMessage(mode, finished, running);
    }
}

/// <summary>TermTagManagerCli's maps by name (the running ones are also CGameRule's AddTermTag/RemoveTermTag/GetTermTag set).</summary>
public sealed class TermTagStore
{
    /// <summary>TSingleton&lt;TermTagManagerCli&gt;: one store per client; the live session fills and clears it.</summary>
    public static TermTagStore Instance { get; } = new();

    readonly Dictionary<string, TermTagContext> running = new();
    readonly Dictionary<string, TermTagContext> finished = new();

    public int RunningCount => running.Count;
    public int FinishedCount => finished.Count;

    /// <summary>True once the login list (mode 0) arrived: before it (and on a server that never sends TermTag, as the GMS2 one) the
    /// game rule's term tags are not known yet, so a scheduled quest is left undecided instead of refused.</summary>
    public bool Loaded { get; private set; }

    /// <summary>OnPacket: mode 0 adds both lists (std::map insert keeps the first of a repeated name; only the running ones reach
    /// the game rule), 1 starts, 2 ends (Unregister, erase from running, insert into finished).</summary>
    public void Apply(TermTagMessage m)
    {
        switch (m.Mode)
        {
            case 0:
                Loaded = true;
                foreach (var c in m.Finished) finished.TryAdd(c.Name, c);
                foreach (var c in m.Running) running.TryAdd(c.Name, c);
                break;
            case 1:
                foreach (var c in m.Running) running.TryAdd(c.Name, c);
                break;
            case 2:
                foreach (var c in m.Finished) { running.Remove(c.Name); finished.TryAdd(c.Name, c); }
                break;
        }
    }

    /// <summary>TermTagManagerCli::Clear (@0x140ad68a0).</summary>
    public void Clear() { running.Clear(); finished.Clear(); Loaded = false; }

    /// <summary>CGameRule::GetTermTag / HasTermTag (gamerule.cpp:1296-1328): the running tag of the name, or null.</summary>
    public TermTagContext Running(string name) => running.TryGetValue(name, out var c) ? c : null;

    /// <summary>TermTagManagerCli::GetEndTime (@0x140ad6970): the end of the running tag of the name, else of the finished one, else 0.</summary>
    public long GetEndTime(string name) =>
        running.TryGetValue(name, out var c) ? c.End : finished.TryGetValue(name, out var f) ? f.End : 0;
}

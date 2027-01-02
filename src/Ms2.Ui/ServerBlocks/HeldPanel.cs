using Ms2.Net.Packets;

namespace Ms2.Ui.ServerBlocks;

/// <summary>A panel of a server this client holds, with its values.</summary>
public sealed class HeldPanel
{
    readonly ServerBlockValue[] values;
    readonly bool[] came;

    internal HeldPanel(ServerBlockSource source, uint id, ServerBlockMessage.Show from, ServerBlockPanel now, int bytes)
    {
        (Source, Id, Number, State, ForMap, Now, Bytes) = (source, id, from.Panel, from.State, from.ForMap, now, bytes);
        values = new ServerBlockValue[now.Count];
        came = new bool[now.Count];
    }

    public ServerBlockSource Source { get; }
    /// <summary>One number over all sources, the same while the source only renews the panel: the owner of its buttons in <see cref="ServerBlockState.Looks"/>.</summary>
    public uint Id { get; }
    /// <summary>The source's own number for it.</summary>
    public uint Number { get; }
    public uint State { get; }
    public bool ForMap { get; }
    public ServerBlockPanel Now { get; }
    /// <summary>Counts when the values are to be drawn again: at most four times a second, however often they come.</summary>
    public int ValuesVersion { get; internal set; }
    /// <summary>It is of the connection before this one and stands until the new server shows its own; it takes no press.</summary>
    public bool HeldOver { get; internal set; }

    internal readonly int Bytes;
    internal double DrawAt = double.NegativeInfinity;
    internal bool Fresh;                        // values came that ValuesVersion does not count yet
    internal ServerBlockFlood Flood = new();
    internal bool Seen = true, ToldSeen = true; // what the player sees, and what the server was told of it
    internal double ToldAt = double.NegativeInfinity;

    /// <summary>The value of a declared name, at its place when there are several; false when none came yet.</summary>
    public bool Value(string name, int index, out ServerBlockValue value)
    {
        value = default;
        return Now.Values.TryGetValue(name, out var at) && index >= 0 && index < at.Count && Value(at.First + index, out value);
    }

    public bool Value(int number, out ServerBlockValue value)
    {
        bool there = (uint) number < (uint) values.Length && came[number];
        value = there ? values[number] : default;
        return there;
    }

    internal bool Set(in ServerBlockValue value)
    {
        if (value.Number >= values.Length) return false;
        (values[value.Number], came[value.Number]) = (value, true);
        return Fresh = true;
    }
}

/// <summary>A mark of a server this client holds.</summary>
public sealed class HeldMark
{
    public ServerBlockSource Source { get; internal init; }
    public uint Id { get; internal init; }
    public ServerBlockMarkBody Now { get; internal init; }
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>Seen through walls: only so many of all marks are.</summary>
    public bool Through { get; internal init; }
    internal double Ends = double.PositiveInfinity;
    internal bool HeldOver;
}

/// <summary>What came in the last five seconds, by the second.</summary>
internal sealed class ServerBlockFlood
{
    readonly int[] packets = new int[ServerBlockLimits.FloodIn], bytes = new int[ServerBlockLimits.FloodIn];
    long second = long.MinValue;

    /// <summary>Counts a packet; true when there were more of them, or more bytes, than one may send.</summary>
    public bool Add(double now, int size, int mostPackets, int mostBytes)
    {
        long at = (long) now;
        if (at - second >= ServerBlockLimits.FloodIn || second == long.MinValue) Clear();
        else for (long s = second + 1; s <= at; s++) packets[Slot(s)] = bytes[Slot(s)] = 0;
        second = at;
        packets[Slot(at)]++;
        bytes[Slot(at)] += size;
        int p = 0, b = 0;
        for (int i = 0; i < packets.Length; i++) { p += packets[i]; b += bytes[i]; }
        return p > mostPackets || b > mostBytes;
    }

    public void Clear()
    {
        Array.Clear(packets);
        Array.Clear(bytes);
    }

    static int Slot(long second) => (int) (second % ServerBlockLimits.FloodIn);
}

/// <summary>An allowance that fills up again by the second. What is taken over it is owed, but never more than it holds.</summary>
internal sealed class ServerBlockAllowance(double perSecond, double atOnce)
{
    double left = atOnce, at = double.NegativeInfinity;

    public void Fill()
    {
        left = atOnce;
        at = double.NegativeInfinity;
    }

    public double Left(double now)
    {
        if (now > at)
        {
            left = Math.Min(atOnce, left + (double.IsFinite(at) ? (now - at) * perSecond : 0));
            at = now;
        }
        return left;
    }

    public void Take(double now, double much) => left = Math.Max(-atOnce, Left(now) - much);

    /// <summary>Takes one when there is one.</summary>
    public bool One(double now)
    {
        if (Left(now) < 1) return false;
        left--;
        return true;
    }
}

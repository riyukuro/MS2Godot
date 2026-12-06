using Ms2.Net.Wire;

namespace Ms2.Ui;

/// <summary>
/// g_packetThrottle (0x143ab0ab0, commonfiles/packet.cpp:223): one table for the whole client, (send type, key) to the earliest tick
/// of the next send. It does not belong to the dialog that sends, so a dialog closed and opened again keeps its wait.
/// </summary>
public sealed class PacketThrottle
{
    /// <summary>The client's one table (a global); the HUD's senders share it.</summary>
    public static readonly PacketThrottle Global = new();

    readonly Dictionary<(int Type, int Key), uint> next = new();

    /// <summary>SendPacketThrottled @0x1407105c0 (packet.cpp:238-251): a (type, key) whose next tick is still ahead sends nothing;
    /// else its next tick becomes now + the delay and the packet goes.</summary>
    public bool Send(IOutPacket packet, int key, int delayMsec, long nowMsec, Action<IOutPacket> send)
    {
        uint now = unchecked((uint)nowMsec);
        var id = ((int)packet.Op, key);
        if (next.TryGetValue(id, out uint at) && at > now) return false;
        next[id] = unchecked(now + (uint)delayMsec);
        send(packet);
        return true;
    }

    /// <summary>ClearPacketThrottle @0x1407106d0 (packet.cpp:253-257).</summary>
    public void Clear(Ms2.Net.Outbound type, int key) => next.Remove(((int)type, key));
}

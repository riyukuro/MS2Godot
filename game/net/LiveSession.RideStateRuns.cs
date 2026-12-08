#if MS2_TESTHOOKS
using System.Collections.Generic;
using System.Linq;

namespace Ms2Godot.Net;

/// <summary>The live run's raw packets for the riding pc's given states (the ridestate step).</summary>
public partial class LiveSession
{
    /// <summary>
    /// The live run's raw Trigger of the Ui type's sub 7 (CTriggerService FUN_141863e50, triggerservice.cpp:1013-1031): the
    /// count, then each name as a unicode string, which puts the own pc in StateTriggerEmotion with the list
    /// (<see cref="Ms2.Net.Packets.TriggerObjects.ReadUi"/>). The type byte is the data set's (GMS2 numbers it one lower).
    /// </summary>
    internal string OwnTriggerEmotionBytes(IReadOnlyList<string> names)
    {
        var b = new List<byte>();
        ushort op = game.Profile.Number(Ms2.Net.Inbound.Trigger);
        b.Add((byte)op); b.Add((byte)(op >> 8));
        b.Add(game.Profile.IsGms2 ? (byte)(Ms2.Net.Packets.TriggerObjects.Ui - 1) : Ms2.Net.Packets.TriggerObjects.Ui);
        b.Add(Ms2.Net.Packets.TriggerObjects.UiEmotions);
        int n = names.Count;
        b.Add((byte)n); b.Add((byte)(n >> 8)); b.Add((byte)(n >> 16)); b.Add((byte)(n >> 24));
        foreach (var name in names)
        {
            b.Add((byte)name.Length); b.Add((byte)(name.Length >> 8));
            foreach (char ch in name) { b.Add((byte)ch); b.Add((byte)(ch >> 8)); }
        }
        return string.Join(" ", b.Select(x => x.ToString("X2")));
    }
}
#endif

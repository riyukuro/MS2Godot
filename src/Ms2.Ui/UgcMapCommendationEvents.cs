using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's m_a08: the GM's UgcMapCommendation events by their key (m_d0). GameEventUgcMapCommendationGM's OnStart
/// (@0x1403c9a70, gameevent.cpp:3945) calls SetUgcMapCommendationEvent (@0x1404784b0, gamerule.cpp:1068-1080), which replaces the
/// key's slot; its vfunc_6 (@0x1403c9af0, :3949) calls RemoveUgcMapCommendationEvent (@0x140478640, gamerule.cpp:1083-1090), which
/// empties the key's slot even when a later event set it. GetUgcMapCommendationEvent (@0x1404786b0, gamerule.cpp:1093-1101) reads it.
/// </summary>
public sealed class UgcMapCommendationEvents
{
    readonly HeldEventContexts<UgcMapCommendationEvent> held = new(e => e.Id);
    readonly Dictionary<int, UgcMapCommendationEvent> byKey = new();

    public UgcMapCommendationEvents()
    {
        held.Started += e => byKey[e.Key] = e;
        held.Ended += e => byKey.Remove(e.Key);
    }

    /// <summary>GetUgcMapCommendationEvent(key): the event in the key's slot, or null.</summary>
    public UgcMapCommendationEvent Get(int key) => byKey.TryGetValue(key, out var e) ? e : null;

    public void Apply(GameEventMessage m) => held.Apply(m);

    /// <summary>A new game scene: the held events and their slots go.</summary>
    public void Clear()
    {
        held.Clear();
        byKey.Clear();
    }
}

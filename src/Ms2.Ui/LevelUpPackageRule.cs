using System.Collections.Generic;
using System.Globalization;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// CGameRule's level up package (gamerule.cpp:2123-2155): the package number m_b40 and the quest ids m_b48, set by the
/// GameEventLevelUpPackage event of the game event list (gameevent.cpp:2560, OnStart: SetLevelUpPackage @0x14047c740, which
/// splits the event's string on "," into unsigned ids) and cleared by its vfunc_6 (:2564, ClearLevelUpPackage @0x14047c7c0).
/// <see cref="Ids"/> is GetLevelUpPackageIds (@0x14047c870), <see cref="Package"/> FUN_14047c820.
/// </summary>
public sealed class LevelUpPackageRule
{
    readonly Dictionary<int, LevelUpPackageEvent> held = new();
    readonly List<uint> ids = new();

    /// <summary>The package number (m_b40), 0 without an event.</summary>
    public int Package { get; private set; }

    /// <summary>The package's quest ids (m_b48), in the event's order.</summary>
    public IReadOnlyList<uint> Ids => ids;

    /// <summary>Raised after every change of the held package (the game menu's count and the dialog follow it).</summary>
    public event System.Action Changed;

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        bool changed = false;
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (gameeventmanagercli.cpp:211-220): an id already held is not added again, else OnStart
                foreach (var e in m.LevelUpPackageEvents)
                    if (held.TryAdd(e.Id, e)) { Set(e); changed = true; }
                break;
            case 2:
                // Packet2 (:223-233): a held id's Remove, vfunc_6 (ClearLevelUpPackage clears whatever package is set)
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id)) { Reset(); changed = true; }
                break;
            case 3:
                // Update (:236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.LevelUpPackageEvents)
                {
                    if (held.Remove(e.Id)) Reset();
                    held[e.Id] = e;
                    Set(e);
                    changed = true;
                }
                break;
        }
        if (changed) Changed?.Invoke();
    }

    /// <summary>GameEventManagerCli::Clear (:98-107): every event's vfunc_6.</summary>
    public void Clear()
    {
        bool had = held.Count != 0 || Package != 0 || ids.Count != 0;
        held.Clear();
        Reset();
        if (had) Changed?.Invoke();
    }

    void Set(LevelUpPackageEvent e)
    {
        Package = e.Package;
        ids.Clear();
        // FUN_140274fc0(str, &m_b48, L","): each piece an unsigned number
        foreach (string piece in (e.QuestIds ?? "").Split(','))
            if (uint.TryParse(piece.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id)) ids.Add(id);
    }

    void Reset()
    {
        Package = 0;
        ids.Clear();
    }
}

using System;
using System.Collections.Generic;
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

    /// <summary>SetLevelUpPackage: m_b40 is set and FUN_140274fc0(str, &amp;m_b48, L",") (commonstruct_wc.cpp:188-196) adds
    /// each non-empty piece's _wtoi to the ids without clearing them first, so a second OnStart without a vfunc_6 between
    /// (another event id, or an Update of an id not held) appends its ids to the first one's.</summary>
    void Set(LevelUpPackageEvent e)
    {
        Package = e.Package;
        foreach (string piece in (e.QuestIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            ids.Add(unchecked((uint)WToi(piece)));
    }

    /// <summary>_wtoi (FUN_140274f40): leading white space, an optional sign, then digits up to the first other
    /// character; no digits gives 0, a value past the int range is clamped.</summary>
    internal static int WToi(string s)
    {
        int i = 0;
        while (i < s.Length && (s[i] == ' ' || (s[i] >= '\t' && s[i] <= '\r'))) i++;
        bool negative = false;
        if (i < s.Length && (s[i] == '+' || s[i] == '-')) negative = s[i++] == '-';
        long v = 0;
        for (; i < s.Length && s[i] >= '0' && s[i] <= '9'; i++)
            if ((v = v * 10 + (s[i] - '0')) > (long)int.MaxValue + 1) v = (long)int.MaxValue + 1;
        if (negative) v = -v;
        return (int)Math.Clamp(v, int.MinValue, int.MaxValue);
    }

    void Reset()
    {
        Package = 0;
        ids.Clear();
    }
}

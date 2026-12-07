using System;
using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// GameEventManagerCli's held events by id and m_states, the count of held events per type name (gameeventmanagercli.cpp): Add
/// (@0x140ceb730, :211) holds an id not held yet and counts its name up, Remove (@0x140ceb880, :225) counts it down; kinds 0 and 1
/// add, 2 removes the ids it lists, 3 replaces the held event of the id (Update). <see cref="IsEnabled"/> is
/// GameEventManagerCli::IsEnabled (@0x140cead80, :121): a name with a count above 0.
/// </summary>
public sealed class GameEventStates
{
    readonly Dictionary<int, string> held = new();
    readonly Dictionary<string, int> counts = new();

    /// <summary>GameEventManagerCli::Find (gameeventmanagercli.cpp): whether the event of this id is held (CAchieve::CheckRequire
    /// type 2, achievecondition.cpp:266-285).</summary>
    public bool Has(int id) => held.ContainsKey(id);

    /// <summary>NotifyGameEventChanged (gameeventmanagercli.cpp:163, :184, :201): (eventId, typeName, changeType) where
    /// changeType is 0 added, 1 removed, 2 updated.</summary>
    public event Action<int, string, int> Changed;

    /// <summary>CQuestManager::OnNotifyGameEventChanged (@0x1416ca7c0, questmanager_2.cpp:756-762): sets m_availableDirty
    /// for add (0) and update (2), ignoring remove (1).</summary>
    public static bool MarksQuestAvailableDirty(int changeType) => changeType != 1;

    public bool IsEnabled(string name) => name != null && counts.TryGetValue(name, out int n) && n > 0;

    public void Clear()
    {
        held.Clear();
        counts.Clear();
    }

    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // GameEventManagerCli::Packet0 (gameeventmanagercli.cpp:131-149) adds without notifying;
                // Packet1 (:152-164) posts NotifyGameEventChanged(id, strName, 0) when Add returns true.
                foreach (var (id, name) in m.Names)
                    if (held.TryAdd(id, name))
                    {
                        counts[name] = counts.GetValueOrDefault(name) + 1;
                        if (m.Kind == 1) Changed?.Invoke(id, name, 0);
                    }
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (Remove(id, out var name)) Changed?.Invoke(id, name, 1);
                break;
            case 3:
                foreach (var (id, name) in m.Names)
                {
                    if (held.ContainsKey(id))      // Update replaces a held event; an id not held stays unheld (gameeventmanagercli.cpp:238)
                    {
                        Remove(id, out _);
                        held[id] = name;
                        counts[name] = counts.GetValueOrDefault(name) + 1;
                    }
                    Changed?.Invoke(id, name, 2);  // gameeventmanagercli.cpp:201 posts type 2 after Update(gameEvent)
                }
                break;
        }
    }

    bool Remove(int id, out string name)
    {
        if (!held.Remove(id, out name)) return false;
        counts[name] = counts.GetValueOrDefault(name) - 1;
        return true;
    }
}

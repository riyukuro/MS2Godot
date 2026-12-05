using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The game rule's lapenshard upgrade sale rates (CGameRule m_f38, an Unk_GameRuleRateMap under key 0, commonfiles/gamerule.h:53-100)
/// as GameEventManagerCli (gameeventmanagercli.cpp) fills them from GameEventSaleLapenshardUpgradeRGB (gameevent.cpp:6906-6926):
/// OnStart sets the event's rate (SetLapenshardUpgradeSaleRate @0x14047f8f0), vfunc_6 removes it (RemoveLapenshardUpgradeSaleRate
/// @0x14047f960), and <see cref="Rate"/> is GetLapenshardUpgradeSaleRate (@0x14047f880): the largest rate of the running events, 0
/// with none (Get(0, 0), Recompute @0x1404a6e40).
/// <para>The manager keys its events by id across every type; this holder only sees this type, so an id it shares with another
/// type's event is not skipped or replaced as in the client.</para>
/// </summary>
public sealed class LapenshardUpgradeSaleRule
{
    readonly Dictionary<int, int> rates = new();

    /// <summary>GetLapenshardUpgradeSaleRate: the largest running rate, 0 with no event.</summary>
    public int Rate { get; private set; }

    /// <summary>GameEventManagerCli::Dispatch (:77-95) for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again; else OnStart
                foreach (var e in m.LapenshardUpgradeSaleEvents) rates.TryAdd(e.Id, e.Rate);
                break;
            case 2:
                // Remove (@0x140ceb2a0, :223-233): a held id's vfunc_6
                foreach (int id in m.RemovedIds) rates.Remove(id);
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.LapenshardUpgradeSaleEvents) rates[e.Id] = e.Rate;
                break;
        }
        Recompute();
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every event's vfunc_6.</summary>
    public void Clear()
    {
        rates.Clear();
        Rate = 0;
    }

    void Recompute()
    {
        // Unk_GameRuleRateMap::Recompute: the largest of the rates (unsigned long), none: the key is erased and Get gives 0
        uint max = 0;
        foreach (int r in rates.Values) max = Math.Max(max, (uint)r);
        Rate = (int)max;
    }
}

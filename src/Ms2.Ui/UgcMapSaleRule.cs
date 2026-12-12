using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The game rule's housing sale rates (CGameRule m_6b0 contract and m_6d0 extension, each an Unk_GameRuleRateMap&lt;unsigned
/// long&gt; under key 0, commonfiles/gamerule.h:460-461) as GameEventManagerCli fills them from GameEventUGCMapContractSale and
/// GameEventUGCMapExtensionSale (commonfiles/gameevent.cpp:3617-3712): OnStart sets the event's rate (SetUgcMapContractSaleRate
/// @0x140479640, SetUgcMapExtensionSaleRate @0x140479790), vfunc_6 removes it (@0x1404796b0, @0x140479800), and the getters
/// (GetUgcMapContractSaleRate @0x140479720, GetUgcMapExtensionSaleRate @0x140479870, gamerule.cpp:1389-1440) give the largest
/// rate of the running events, 0 with none (Get(0, 0)). The price takes it as price * rate / 10000 (ugcmapdata_1.cpp:191).
/// <para>The manager keys its events by id across every type; this holder only sees these two types, so an id it shares with
/// another type's event is not skipped or replaced as in the client.</para>
/// </summary>
public sealed class UgcMapSaleRule
{
    readonly Dictionary<int, int> contract = new(), extension = new();

    /// <summary>GetUgcMapContractSaleRate: the largest running contract rate, 0 with no event.</summary>
    public uint ContractRate { get; private set; }

    /// <summary>GetUgcMapExtensionSaleRate: the largest running extension rate, 0 with no event.</summary>
    public uint ExtensionRate { get; private set; }

    /// <summary>GameEventManagerCli::Dispatch (:77-95) for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again; else OnStart
                foreach (var e in m.UgcMapSaleEvents) (e.Extension ? extension : contract).TryAdd(e.Id, e.Rate);
                break;
            case 2:
                // Remove (@0x140ceb2a0, :223-233): a held id's vfunc_6
                foreach (int id in m.RemovedIds) { contract.Remove(id); extension.Remove(id); }
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): the held event's vfunc_6, then OnStart
                foreach (var e in m.UgcMapSaleEvents) (e.Extension ? extension : contract)[e.Id] = e.Rate;
                break;
        }
        ContractRate = Max(contract);
        ExtensionRate = Max(extension);
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every event's vfunc_6.</summary>
    public void Clear()
    {
        contract.Clear();
        extension.Clear();
        ContractRate = ExtensionRate = 0;
    }

    // Unk_GameRuleRateMap::Recompute (@0x1404a6e40): the largest of the rates (unsigned long); none: the key is erased, Get gives 0
    static uint Max(Dictionary<int, int> rates)
    {
        uint max = 0;
        foreach (int r in rates.Values) max = Math.Max(max, (uint)r);
        return max;
    }
}

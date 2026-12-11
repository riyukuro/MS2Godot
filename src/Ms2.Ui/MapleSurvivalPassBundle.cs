using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// s_passBundle of the restored client's maplesurvival.cpp (ported from the GMS 2019 client: GameEventMapleSurvivalPassBundle OnStart
/// GMS 0x4e76d0, the end 0x4e7710) as GameEventManagerCli fills it: one slot, set by an event's OnStart and cleared by any held one's
/// end, then MushkingUI::BuyBundle_OnBundle (<see cref="Changed"/>). <see cref="Get"/> is GetMapleSurvivalPassBundle.
/// <para>The manager keys its events by id across every type; this holder only sees this type, so an id it shares with another
/// type's event is not skipped or replaced as in the client.</para>
/// </summary>
public sealed class MapleSurvivalPassBundle
{
    readonly HashSet<int> held = new();
    long defaultPrice, bundlePrice;
    int bonusItemId;
    bool on;

    /// <summary>MushkingUI::BuyBundle_OnBundle: raised after each OnStart and each end.</summary>
    public event Action Changed;

    /// <summary>GetMapleSurvivalPassBundle(a, b, c): the prices and the bonus item, and whether the slot is set.</summary>
    public bool Get(out long defaultPrice, out long bundlePrice, out int bonusItemId)
    {
        defaultPrice = this.defaultPrice;
        bundlePrice = this.bundlePrice;
        bonusItemId = this.bonusItemId;
        return on;
    }

    /// <summary>Whether the slot is set (GetMapleSurvivalPassBundle's result).</summary>
    public bool On => on;

    /// <summary>GameEventManagerCli::Dispatch for one GameEvent message: kinds 0 and 1 start an id not held, 2 ends the held ids it
    /// lists, 3 ends the held event of the id and starts the new one.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                foreach (var e in m.EventContexts)
                    if (e is MapleSurvivalPassBundleEvent b && held.Add(b.Id)) Start(b);
                break;
            case 2:
                foreach (int id in m.RemovedIds)
                    if (held.Remove(id)) End();
                break;
            case 3:
                foreach (var e in m.EventContexts)
                    if (e is MapleSurvivalPassBundleEvent b)
                    {
                        if (held.Remove(b.Id)) End();
                        held.Add(b.Id);
                        Start(b);
                    }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear: every held event's end.</summary>
    public void Clear()
    {
        if (held.Count == 0) return;
        held.Clear();
        End();
    }

    void Start(MapleSurvivalPassBundleEvent e)
    {
        defaultPrice = e.DefaultPrice;
        bundlePrice = e.BundlePrice;
        bonusItemId = e.BonusItemId;
        on = true;
        Changed?.Invoke();
    }

    void End()
    {
        defaultPrice = bundlePrice = 0;
        bonusItemId = 0;
        on = false;
        Changed?.Invoke();
    }
}

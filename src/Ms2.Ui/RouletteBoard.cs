using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui;

/// <summary>
/// What UIRouletteDialog (0x4e6d, uirewardnotify.cpp) keeps between its packets: the twelve slots of the last RecvOp::BonusGame mode 1 (m_itemIds,
/// m_rarities, m_counts, the flag m_1e0 and the value m_178) and the spins of the last mode 2 (m_spins, m_spinIndex). The client's dialog is a
/// singleton that is registered for the packet whether it is open or not, so the slots are held here and the dialog reads them when it opens.
/// </summary>
public sealed class RouletteBoard
{
    /// <summary>The dialog has twelve slots (FUN_141ac5a30).</summary>
    public const int SlotCount = 12;

    /// <summary>FUN_141924630: the dialog is open (UIDialog::vfunc_55 is closed and finished, the opposite). Null sets it back to closed, so
    /// a packet or a talk button between two HUDs reads "closed" instead of calling a missing hook.</summary>
    public Func<bool> DialogOpen { get => dialogOpen; set => dialogOpen = value ?? Closed; }
    Func<bool> dialogOpen = Closed;
    static bool Closed() => false;

    /// <summary>A HUD's teardown: the hook goes back to closed when <paramref name="owner"/> set it; a later HUD's hook stays.</summary>
    public void Unbind(object owner)
    {
        if (owner != null && ReferenceEquals(dialogOpen.Target, owner)) dialogOpen = Closed;
    }
    public Action<IOutPacket> Send = _ => { };

    readonly List<RouletteItem> items = new();
    readonly List<RouletteSpin> spins = new();

    /// <summary>m_itemIds, m_rarities and m_counts of mode 1.</summary>
    public IReadOnlyList<RouletteItem> Items => items;
    /// <summary>m_1e0 and m_178 of mode 1.</summary>
    public byte Flag { get; private set; }
    public int Extra { get; private set; }
    /// <summary>m_spins of mode 2 and m_spinIndex, the spin whose result is on its way.</summary>
    public IReadOnlyList<RouletteSpin> Spins => spins;
    public int SpinIndex { get; set; }

    /// <summary>
    /// OnRoulettePacket (@0x141ac5e70). Mode 1 while the dialog is open is dropped; otherwise the slots are replaced and the talk's
    /// OpenOrQueueDialog("RouletteDialog") is the caller's (returns true). Mode 2 without the dialog open is dropped; otherwise the spins are
    /// replaced and the index reset (returns true when there is a first spin to start).
    /// </summary>
    public bool Apply(RouletteMessage m)
    {
        if (m.Mode == RouletteMessage.Open)
        {
            if (DialogOpen()) return false;
            items.Clear();
            items.AddRange(m.Items);
            Flag = m.Flag;
            Extra = m.Extra;
            return true;
        }
        if (m.Mode != RouletteMessage.Spin || !DialogOpen()) return false;
        SpinIndex = 0;
        spins.Clear();
        spins.AddRange(m.Spins);
        return spins.Count > 0;
    }

    /// <summary>The talk action RouletteDialog (uitalkcinematic.cpp:1133): BonusGame 0 and the action's argument as an atoi.</summary>
    public void SendStart(string argument) => Send(new BonusGameRequest(BonusGameRequest.LoadCommand, Ms2.Formats.World.ReservedWords.Atoi(argument ?? "")));

    /// <summary>The last spin's end (vfunc_28 "onSpinComplete"): BonusGame 3.</summary>
    public void SendEnd() => Send(new BonusGameRequest(BonusGameRequest.EndCommand));
}

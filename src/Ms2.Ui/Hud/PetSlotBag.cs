namespace Ms2.Ui.Hud;

/// <summary>
/// PetCardSlotBag / PetConsumeSlotBag (petcardslot.cpp): a named bag of the pet window's pages, registered as a binding
/// (Unk_NotifyContext::RegisterBinding) under its name. CreatePetCardSlotBag (@0x140b773a0) takes item uids, CreatePetConsumeSlotBag
/// (@0x140b77cf0) (uid, count) entries; both size the bag to min(max(n, 15), the pet tab's slot count GetSlotCount(9)). vfunc_15
/// names slot i "&lt;bag&gt;.PETCARD&lt;i&gt;"; vfunc_16 has no slot past the entries. The card bag's release (FUN_140b77500) drops only a
/// card bag, the consume bag's (FUN_140b77e50) only a consume bag (the AsPetCardSlotBag / AsPetConsumeSlotBag casts).
/// </summary>
public sealed class PetSlotBag
{
    public const int MinSlots = 15;
    public const int PetTab = 9;

    public readonly string Name;
    /// <summary>A PetConsumeSlotBag (the seal and the count) rather than a PetCardSlotBag.</summary>
    public readonly bool Consume;
    public readonly IReadOnlyList<(long Uid, int Count)> Entries;
    public readonly int Slots;

    public PetSlotBag(string name, bool consume, IReadOnlyList<(long Uid, int Count)> entries, int petTabSlots)
    {
        Name = name;
        Consume = consume;
        Entries = entries;
        Slots = SlotsFor(entries.Count, petTabSlots);
    }

    /// <summary>min(max(n, 15), the pet tab's slot count).</summary>
    public static int SlotsFor(int n, int petTabSlots) => Math.Min(Math.Max(n, MinSlots), petTabSlots);

    /// <summary>vfunc_15: "%s.PETCARD%d".</summary>
    public string SlotName(int i) => Name + ".PETCARD" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public IEnumerable<string> Bindings()
    {
        for (int i = 0; i < Slots; i++) yield return SlotName(i);
    }

    /// <summary>The slot index of one of this bag's slot names, -1 for any other name.</summary>
    public int IndexOf(string binding)
    {
        string prefix = Name + ".PETCARD";
        if (binding == null || !binding.StartsWith(prefix, StringComparison.Ordinal)) return -1;
        if (!int.TryParse(binding.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int i) || i >= Slots) return -1;
        return i;
    }

    /// <summary>vfunc_16: the entry of a slot, false past the entries.</summary>
    public bool TryEntry(int index, out (long Uid, int Count) entry)
    {
        entry = index >= 0 && index < Entries.Count ? Entries[index] : default;
        return index >= 0 && index < Entries.Count;
    }
}

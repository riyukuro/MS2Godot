namespace Ms2.Ui.Hud;

/// <summary>What the page shows that changes a pet's talents: the pets and the locking items, the price, the talents with their locks,
/// and after a change the old and the new ones to choose from.</summary>
public sealed record PetRemakeLook
{
    public const int Nothing = 0, Picked = 1, Choosing = 2, Chosen = 3;
    /// <summary>How many talents have a lock in the original.</summary>
    public const int LockRows = 4;

    public int Phase { get; init; }
    public IReadOnlyList<PetCell> Cards { get; init; } = [];
    public IReadOnlyList<PetCell> Food { get; init; } = [];
    /// <summary>The items that lock talents have a list of their own in the versions that have them.</summary>
    public bool HasFood { get; init; }
    public int Mark { get; init; } = -1;
    public int FoodMark { get; init; } = -1;
    public PetCell Target { get; init; }
    public string Name { get; init; } = "";
    public string Count { get; init; } = "";
    /// <summary>What one change costs, with how much of it is there.</summary>
    public IReadOnlyList<(PetCell Item, string Count)> Price { get; init; } = [];
    public string Fee { get; init; } = "";
    public string Sale { get; init; } = "";
    /// <summary>The talents, one in a line; while choosing the old ones and the new ones with their heads.</summary>
    public string Options { get; init; } = "";
    public string NewOptions { get; init; } = "";
    public int OptionCount { get; init; }
    public bool CanLock { get; init; }
    public uint MaxLock { get; init; }
    public string Button { get; init; } = "";
    public bool CanSubmit { get; init; }
}

public sealed partial class PetSystemView
{
    public PetRemakeLook Remake { get; private set; } = new();
    readonly SortedSet<int> locks = new();
    /// <summary>The talents that stay as they are.</summary>
    public IReadOnlyCollection<int> Locks => locks;
    /// <summary>0 the old talents, 1 the new ones.</summary>
    public int Choice { get; private set; }

    public void SetRemake(PetRemakeLook look)
    {
        cells.Clear();
        Known(look.Cards); Known(look.Food); Known(look.Target);
        foreach (var (item, _) in look.Price) Known(item);
        if (look.Phase != PetRemakeLook.Picked || Uid(look) != Uid(Remake) || !look.CanLock) locks.Clear();
        // a lock item that holds fewer lets the last ones go
        while (locks.Count > look.MaxLock) locks.Remove(locks.Max);
        if (look.Phase != PetRemakeLook.Choosing || Remake.Phase != PetRemakeLook.Choosing) Choice = 0;
        Remake = look;
        Moved(PetChange.Page);
    }
    static long Uid(PetRemakeLook look) => look.Target?.Slot?.Item?.Uid ?? 0;

    public void PickRemade(int i) { if (!Waits && Holds(Remake.Cards, i)) Tell("OnSelectPetCard", i); }
    public void PickLockItem(int i) { if (!Waits && Holds(Remake.Food, i)) Tell("OnSelectPetIngredient", i); }

    /// <summary>A press on a talent's lock: it opens, or it closes as long as the lock item holds one more; else the client says why.</summary>
    public void PressLock(int i)
    {
        if (Waits || !Remake.CanLock || Remake.Phase != PetRemakeLook.Picked || i < 0 || i >= Remake.OptionCount) return;
        if (!locks.Remove(i))
        {
            if (Remake.MaxLock <= locks.Count) { Tell("GetEnableLockOption", locks.Count, (int)Remake.MaxLock); return; }
            locks.Add(i);
        }
        Moved(PetChange.Page);
    }

    public void Choose(int i)
    {
        if (Waits || Remake.Phase != PetRemakeLook.Choosing || i is not (0 or 1) || Choice == i) return;
        Choice = i;
        Moved(PetChange.Page);
    }

    public void ChangeTalents()
    {
        if (Waits || !Remake.CanSubmit) return;
        switch (Remake.Phase)
        {
            case PetRemakeLook.Picked: Tell("OnPetRemakeOption"); break;
            case PetRemakeLook.Choosing: Tell("OnClickApply", Choice); break;
            case PetRemakeLook.Chosen: Tell("OnClickRetry"); break;
        }
    }
}

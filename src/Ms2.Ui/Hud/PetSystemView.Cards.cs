namespace Ms2.Ui.Hud;

/// <summary>What the pages show that use up pets and items (fusion and evolution): the pets that can be picked, what can be used
/// for the picked one, what is put in, and what comes of it. The texts are ready to be drawn.</summary>
public sealed record PetWorkLook
{
    public IReadOnlyList<PetCell> Cards { get; init; } = [];
    public IReadOnlyList<PetCell> Food { get; init; } = [];
    public IReadOnlyList<PetCell> Put { get; init; } = [];
    /// <summary>The picked one of <see cref="Cards"/>, -1 for none.</summary>
    public int Mark { get; init; } = -1;
    /// <summary>The picked pet and, on the evolution page, what it becomes.</summary>
    public PetCell Target { get; init; }
    public PetCell Result { get; init; }
    public string Name { get; init; } = "";
    public string ResultName { get; init; } = "";
    public string Note { get; init; } = "";
    public string BarText { get; init; } = "";
    /// <summary>How far the bar is filled, 0 to 1.</summary>
    public double Part { get; init; }
    /// <summary>The bar says that nothing more goes in.</summary>
    public bool Full { get; init; }
    /// <summary>Said in the place of the slots.</summary>
    public string Message { get; init; } = "";
    /// <summary>The pet has just evolved: only it and the message show.</summary>
    public bool Done { get; init; }
    public string Sale { get; init; } = "";
    public string Cost { get; init; } = "";
    public bool CanSubmit { get; init; }
}

public sealed partial class PetSystemView
{
    public PetWorkLook Work { get; private set; } = new();

    public void SetWork(PetWorkLook look)
    {
        cells.Clear();
        Known(look.Cards); Known(look.Food); Known(look.Put); Known(look.Target); Known(look.Result);
        Work = look;
        Moved(PetChange.Page);
    }

    static bool Holds(IReadOnlyList<PetCell> list, int i) => (uint)i < (uint)list.Count && list[i].Slot != null;

    /// <summary>A press on the pet that is picked already leaves it and what was put in for it.</summary>
    public void PickCard(int i) { if (!Waits && (i != Work.Mark || Work.Done) && Holds(Work.Cards, i)) Tell("OnSelectPetCard", i); }
    public void PickFood(int i) { if (!Waits && Holds(Work.Food, i)) Tell("OnSelectPetIngredient", i); }
    public void TakeBack(int i) { if (!Waits && Holds(Work.Put, i)) Tell("OnSelectPetEnchant", i); }
    public void Submit() { if (!Waits && Work.CanSubmit) Tell("OnPetEnchant"); }

    /// <summary>What came of the last request, which shows for a moment, and how many there were.</summary>
    public string Said { get; private set; } = "";
    public int SaidNo { get; private set; }

    public void Play(string text)
    {
        Said = text;
        SaidNo++;
        Moved(PetChange.Page);
    }
}

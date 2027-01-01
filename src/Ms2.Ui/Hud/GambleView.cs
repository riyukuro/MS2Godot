using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>One thing that came out of the box.</summary>
/// <param name="Slot">Its item, null for none.</param>
/// <param name="Name">What it is and how many, with the marks of the game's texts: a currency's has its picture in it.</param>
/// <param name="Money">The text is a currency's amount, about which nothing more is told.</param>
public readonly record struct GambleResult(ItemInfoSlot Slot, string Name, bool Money)
{
    /// <summary>What a tooltip explains: the item, null for money.</summary>
    public ItemInfoSlot Told => Money ? null : Slot;
}

/// <summary>What <see cref="GambleDialogController"/> tells the window of a talk's gamble. The window has nothing to press.</summary>
public sealed class GambleView : WindowView
{
    /// <summary>The controller's clock.</summary>
    public GambleFilm Film { get; private set; } = new();
    public IReadOnlyList<GambleResult> Results { get; private set; } = [];
    /// <summary>Where the talk's lower part begins, as a part of the screen's height; 0 without a talk.</summary>
    public double Cut { get; private set; }

    /// <summary>What it shows changed.</summary>
    public Action Moved = static () => { };

    public void Take(GambleFilm film) { Film = film; Moved(); }
    public void Show(IReadOnlyList<GambleResult> results) { Results = results; Moved(); }
    public void SetCut(double cut)
    {
        if (cut == Cut) return;
        Cut = cut;
        Moved();
    }
}

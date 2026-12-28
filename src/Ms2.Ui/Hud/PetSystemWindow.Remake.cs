namespace Ms2.Ui.Hud;

/// <summary>The page that changes a pet's talents: the pets and the lock items at the right, the pet with the price and its talents at
/// the left. One press picks a pet or a lock item, closes a lock or chooses between the old and the new talents.</summary>
public sealed partial class PetSystemWindow
{
    /// <summary>Its two dark bars: four rows of pets, two of lock items.</summary>
    public const double PetsBarHeight = 249, LocksBarHeight = 123;
    const double LocksY = 479.8;
    public const double RemakeX = 256.5, RemakeY = 155, RemakeAloneY = 240, RemakeChosenY = 244, PriceX = 157, PriceY = 277, PriceStep = 100,
        LockX = 90, LockSize = 22, OldY = 302, NewY = 431, ChoiceX = 62, ChoiceWidth = 452, ChoiceHeight = 128;
    /// <summary>The tops of the locks, each beside its line.</summary>
    public static readonly double[] LockY = [432, 454, 477, 500];
    /// <summary>Where larger texts put the lines: the middle of the first one, and the way from one to the next (0: the movie's places).</summary>
    double firstLine, lineStep;
    public double LockTop(int i) => lineStep > 0 ? firstLine + i * lineStep - LockSize / 2 : LockY[i];

    /// <summary>The talents were drawn: at a larger text size (<paramref name="step"/> above 0) their locks stand beside their lines.</summary>
    public void TalentsDrawn(double first, double step)
    {
        if (step <= 0) first = step = 0;
        if ((first, step) == (firstLine, lineStep)) return;
        (firstLine, lineStep) = (first, step);
        Relay(PlacedMarks.States);
    }

    bool RemakePage => Page == PetRemakeOptionPage.Frame;
    public (double X, double Y) RemakeTargetAt => (RemakeX, View.Remake.Phase switch { PetRemakeLook.Nothing => RemakeAloneY, PetRemakeLook.Chosen => RemakeChosenY, _ => RemakeY });

    void RemakeLists()
    {
        PlaceDark(CardList, CardY, 4 * CellStep, PetsBarHeight);
        if (View.Remake.HasFood) PlaceDark(FoodList, LocksY, 2 * CellStep, LocksBarHeight);
    }

    void MovedRemake(bool turned)
    {
        var r = View.Remake;
        if (r.HasFood && Food.Hidden) PlaceDark(FoodList, LocksY, 2 * CellStep, LocksBarHeight);
        Fill(Cards, RowsOf(r.Cards.Count), CellStep);
        if (r.HasFood) Fill(Food, RowsOf(r.Food.Count), CellStep);
        if (turned) { Cards.Bar.MoveTo(0); Food.Bar.MoveTo(0); }
        Said();
    }

    PetCell RemakeCell(PlaceHit hit) => (PetSpot)hit.Part switch
    {
        PetSpot.Card => At(View.Remake.Cards, hit.Index),
        PetSpot.Food => At(View.Remake.Food, hit.Index),
        PetSpot.Target => View.Remake.Target,
        PetSpot.Price => (uint)hit.Index < (uint)View.Remake.Price.Count ? View.Remake.Price[hit.Index].Item : null,
        _ => null,
    };

    void LayRemake(PlaceList into)
    {
        var r = View.Remake;
        LayCells(into, CardList, PetSpot.Card, r.Cards);
        if (r.HasFood) LayCells(into, FoodList, PetSpot.Food, r.Food);
        into.Begin();
        if (r.Target != null)
        {
            var (x, y) = RemakeTargetAt;
            Put(into, PetSpot.Target, 0, x, y, SlotSize, SlotSize, Uid(r.Target));
        }
        if (r.Phase == PetRemakeLook.Choosing)
            for (int i = 0; i < 2; i++) Put(into, PetSpot.Choice, i, ChoiceX, i == 0 ? OldY : NewY, ChoiceWidth, ChoiceHeight, off: View.Waits);
        if (r.Phase == PetRemakeLook.Picked)
        {
            for (int i = 0; i < r.Price.Count; i++) Put(into, PetSpot.Price, i, PriceX + i * PriceStep, PriceY, SlotSize, SlotSize);
            if (r.CanLock)
                for (int i = 0; i < Math.Min(r.OptionCount, PetRemakeLook.LockRows); i++) Put(into, PetSpot.Lock, i, LockX, LockTop(i), LockSize, LockSize, off: View.Waits);
        }
        Put(into, PetSpot.Submit, 0, SubmitX, SubmitY, SubmitWidth, SubmitHeight, off: !r.CanSubmit || View.Waits);
    }

    void ClickRemake(PlaceHit hit)
    {
        switch ((PetSpot)hit.Part)
        {
            case PetSpot.Card: View.PickRemade(hit.Index); break;
            case PetSpot.Food: View.PickLockItem(hit.Index); break;
            case PetSpot.Lock: View.PressLock(hit.Index); break;
            case PetSpot.Choice: View.Choose(hit.Index); break;
            case PetSpot.Submit: View.ChangeTalents(); break;
        }
    }

    (int, int) RemakeFirst => View.Remake.Cards.Count == 0 ? ((int)PetSpot.Close, 0) : ((int)PetSpot.Card, Math.Max(0, View.Remake.Mark));
}

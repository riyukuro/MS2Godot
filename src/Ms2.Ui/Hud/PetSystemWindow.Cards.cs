namespace Ms2.Ui.Hud;

/// <summary>The pages that use up pets and items: the pets to pick from and what can be used stand at the right, the picked pet, what
/// is put in and the button at the left. One press picks, puts in or takes back.</summary>
public sealed partial class PetSystemWindow
{
    public const int CardList = 3, FoodList = 4, CardsInRow = 5, PutInRow = 6;
    /// <summary>The dark bar of these pages: how wide it is, how high its arrows, and how high it stands.</summary>
    public const double DarkWide = 24, DarkArrow = 25, WorkBarHeight = 187;
    const double CardX = 566, CardY = 162, FoodY = 425, CardsWidth = CardsInRow * CellStep, CardsHeight = 3 * CellStep, DarkX = 882;
    /// <summary>The picked pet: alone in the middle, over what is put in, and beside what it becomes.</summary>
    public const double AloneX = 257, AloneY = 240, ChosenX = 257, ChosenY = 161, BeforeX = 103, AfterX = 411, TurnY = 151;
    public const double SubmitX = 203, SubmitY = 565, SubmitWidth = 168, SubmitHeight = 54;

    public RowList Cards => Lists[CardList];
    public RowList Food => Lists[FoodList];
    bool CardPage => Page is PetComposePage.Frame or PetEvolutionPage.Frame;
    /// <summary>Where the first slot of what is put in stands.</summary>
    public static (double X, double Y) PutAt(string page) => page == PetComposePage.Frame ? (101, 367) : (105, 391);
    /// <summary>Where the picked pet stands.</summary>
    public (double X, double Y) TargetAt => View.Work.Target == null || View.Work.Done ? (AloneX, AloneY)
        : Page == PetComposePage.Frame || View.Work.Result == null ? (ChosenX, Page == PetComposePage.Frame ? ChosenY : AloneY) : (BeforeX, TurnY);

    void PlaceDark(int i, double y, double height, double bar)
    {
        Lists[i].Place(CardX, y, CardsWidth, height);
        Lists[i].Bar.Place(DarkX, y, DarkWide, DarkArrow, bar - 2 * DarkArrow);
    }

    void CardLists()
    {
        PlaceDark(CardList, CardY, CardsHeight, WorkBarHeight);
        PlaceDark(FoodList, FoodY, CardsHeight, WorkBarHeight);
    }

    int mark = -1, said;
    void MovedCards(bool turned)
    {
        var w = View.Work;
        Fill(Cards, RowsOf(w.Cards.Count), CellStep);
        Fill(Food, RowsOf(w.Food.Count), CellStep);
        if (turned) { Cards.Bar.MoveTo(0); Food.Bar.MoveTo(0); }
        if (w.Mark >= 0 && w.Mark != mark && turned) Cards.Show(w.Mark / CardsInRow, CellStep);
        mark = w.Mark;
        Said();
    }

    void Said()
    {
        if (said == View.SaidNo) return;
        said = View.SaidNo;
        Saying = 0;
    }
    static int RowsOf(int count) => (count + CardsInRow - 1) / CardsInRow;

    // ---- what came of a request

    /// <summary>For how long the result has been showing, in seconds, less than 0 when none shows.</summary>
    public double Saying { get; private set; } = -1;
    /// <summary>How long it shows, and how long it takes to go.</summary>
    public const double SayingFor = 2.4, SayingFade = .5;

    void Hush() { if (Saying < 0) return; Saying = -1; Relay(PlacedMarks.Own); }

    void RunSaying(double dt)
    {
        if (Saying < 0) return;
        Saying += dt;
        if (Saying >= SayingFor) Saying = -1;
        Relay(PlacedMarks.Own);
    }

    // ---- the places

    PetCell CardCell(PlaceHit hit) => (PetSpot)hit.Part switch
    {
        PetSpot.Card => At(View.Work.Cards, hit.Index),
        PetSpot.Food => At(View.Work.Food, hit.Index),
        PetSpot.Put => At(View.Work.Put, hit.Index),
        PetSpot.Target => View.Work.Target,
        PetSpot.Result => View.Work.Result,
        _ => null,
    };
    static PetCell At(IReadOnlyList<PetCell> list, int i) => (uint)i < (uint)list.Count ? list[i] : null;

    void LayCards(PlaceList into)
    {
        var w = View.Work;
        LayCells(into, CardList, PetSpot.Card, w.Cards);
        LayCells(into, FoodList, PetSpot.Food, w.Food);
        into.Begin();
        if (w.Target != null)
        {
            var (x, y) = TargetAt;
            Put(into, PetSpot.Target, 0, x, y, SlotSize, SlotSize, Uid(w.Target));
            if (w.Result != null && !w.Done) Put(into, PetSpot.Result, 0, AfterX, TurnY, SlotSize, SlotSize, Uid(w.Result));
        }
        if (w.Target != null && !w.Done)    // drawn only then
        {
            var (x, y) = PutAt(Page);
            for (int i = 0; i < w.Put.Count; i++)
                Put(into, PetSpot.Put, i, x + i % PutInRow * CellStep, y + i / PutInRow * CellStep, SlotSize, SlotSize, Uid(w.Put[i]));
        }
        Put(into, PetSpot.Submit, 0, SubmitX, SubmitY, SubmitWidth, SubmitHeight, off: !w.CanSubmit || View.Waits);
    }

    void LayCells(PlaceList into, int list, PetSpot part, IReadOnlyList<PetCell> cells)
    {
        into.Begin(list);
        var rows = Lists[list];
        for (int i = 0; i < cells.Count; i++)
        {
            into.In(i / CardsInRow);
            Put(into, part, i, rows.XOf(i / CardsInRow) + i % CardsInRow * CellStep, rows.YOf(i / CardsInRow), SlotSize, SlotSize, Uid(cells[i]));
        }
    }

    void ClickCards(PlaceHit hit)
    {
        switch ((PetSpot)hit.Part)
        {
            case PetSpot.Card: View.PickCard(hit.Index); break;
            case PetSpot.Food: View.PickFood(hit.Index); break;
            case PetSpot.Put: View.TakeBack(hit.Index); break;
            case PetSpot.Submit: View.Submit(); break;
        }
    }

    (int, int) CardFirst => View.Work.Cards.Count == 0 ? ((int)PetSpot.Close, 0) : ((int)PetSpot.Card, Math.Max(0, View.Work.Mark));
}

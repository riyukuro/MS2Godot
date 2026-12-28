namespace Ms2.Ui.Hud;

public enum LearningSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Row, Start, Accept, Complete,
}

/// <summary>
/// The window of the learning quests for a mouse, in the places of the original's: the chapters and their quests left, the movie of the
/// chosen one with its rewards right. What it shows and reports is <see cref="LearningQuestView"/>'s.
/// </summary>
public sealed class LearningQuestWindow : PlacedWindow
{
    public const double W = 1035, H = 823;
    public const double ListX = 34, ListY = 100, ListWidth = 256, ListHeight = 620, RowHigh = 31, BarX = 295, BarY = 101, BarWide = 24, Arrow = 25, BarTrack = 566;
    public const double FilmX = 427, FilmY = 185, FilmWidth = 489, FilmHeight = 275;
    /// <summary>The rewards of taking a quest and of ending it, and the slots of each from its corner.</summary>
    public const double AcceptX = 385, CompleteX = 697, RewardY = 566, ItemX = -1, ItemY = 30, ItemStep = 53, ItemSize = 49;
    /// <summary>So many slots each of them has.</summary>
    public const int Slots = 5;

    static readonly PressSounds sounds = PressSounds.Of(
        (LearningSpot.None, "nothing"), (LearningSpot.Body, "the panel"), (LearningSpot.Bar, "the title bar"), (LearningSpot.Track, "the bar's groove"),
        (LearningSpot.Accept, "an item's tooltip"), (LearningSpot.Complete, "an item's tooltip"));

    public LearningQuestView View { get; }

    public LearningQuestWindow(LearningQuestView view) : base(1)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        List.Place(ListX, ListY, ListWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = 25;
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 90;
    public override PressSounds Sounds => sounds;

    bool placed;
    void Moved(LearningChange what)
    {
        if ((what & LearningChange.Tree) != 0)
        {
            int at = List.Bar.First;
            List.SetRows(View.Rows.Count, RowHigh);
            List.Bar.MoveTo(at);
            if (!placed && View.Row >= 0) { placed = true; List.Show(View.Row, RowHigh); }
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            into.Add((int)LearningSpot.Row, i, ListX, List.YOf(i), ListWidth, RowHigh, View.IdOf(i));
        }
        into.Begin();
        into.Add((int)LearningSpot.Start, 0, 556, 477, 229, 60, off: !View.CanStart);
        into.Add((int)LearningSpot.Close, 0, 976, 50.15, 40, 40);
        into.Begin();
        for (int i = 0; i < Math.Min(Slots, View.Accept.Count); i++) into.Add((int)LearningSpot.Accept, i, AcceptX + ItemX + i * ItemStep, RewardY + ItemY, ItemSize, ItemSize, View.Accept[i].Item?.Data.Id ?? 0);
        for (int i = 0; i < Math.Min(Slots, View.Complete.Count); i++) into.Add((int)LearningSpot.Complete, i, CompleteX + ItemX + i * ItemStep, RewardY + ItemY, ItemSize, ItemSize, View.Complete[i].Item?.Data.Id ?? 0);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((LearningSpot)hit.Part)
        {
            case LearningSpot.Row: View.PickRow(hit.Index); break;
            case LearningSpot.Start: View.PickStart(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (LearningSpot)hit.Part is LearningSpot.Accept or LearningSpot.Complete ? null : "ok";
    public override (int Part, int Index) PadFirst => View.CanStart || View.Row < 0 ? ((int)LearningSpot.Start, 0) : ((int)LearningSpot.Row, View.Row);
}

namespace Ms2.Ui.Hud;

/// <summary>The parts of the character list's window.</summary>
public enum CharacterListSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Row, MoveUp, MoveDown, FinalDelete, Restore, CancelDelete, Delete, ServerList, RegionList, Start, Option, Exit, Burning, Health,
}

/// <summary>
/// The character list at the right edge of the screen, drawn by the engine (the movie uicharacterlistdialog's places), with the buttons
/// at the lower left, which stand outside of the panel. The panel is higher than most screens and reaches over both ends of it.
/// </summary>
public sealed class CharacterListWindow : PlacedWindow
{
    public const double PanelWidth = 471, PanelHeight = 1200;
    public const double ListX = 29, ListY = 216, RowWidth = 402, RowHeight = 92, RowStep = 93, ListHeight = 8 * RowStep;
    public const double BarX = 434, BarY = 214, BarWide = 24, Arrow = 25, BarTrack = ListHeight + 1 - 2 * Arrow;
    public const double MoveX = -32, MoveUpY = 20, MoveDownY = 46, MoveWidth = 24, MoveHeight = 25;
    public const double LeftButtonX = 222, RightButtonX = 309, RowButtonY = 57, RowButtonWidth = 85, RowButtonHeight = 29;
    public const double DeleteX = 59, ServersX = 378, SmallY = 986, SmallSize = 46, StartX = 134, StartY = 975, StartWidth = 218, StartHeight = 69;
    public const double CornerSize = 75, CornerStep = 82, CornerX = 20.6, CornerY = 19.9, BurningX = -145, BurningWidth = 86, BurningHeight = 96;
    /// <summary>The health advice and the three words in it that open a page, as they stand on its picture.</summary>
    public const double HealthX = 344, HealthY = 18;
    static readonly (double X, double Y, double W, double H)[] health = { (82.1, 159.4, 53.8, 9.4), (76.2, 170.9, 64.6, 9.4), (68.5, 181.8, 80.7, 9.4) };

    static readonly PressSounds sounds = PressSounds.Of(
        (CharacterListSpot.None, "nothing"), (CharacterListSpot.Body, "the panel"), (CharacterListSpot.Bar, "there is no title bar to drag"), (CharacterListSpot.Track, "the bar's groove"));

    public CharacterListView View { get; }

    public CharacterListWindow(CharacterListView view) : base(1)
    {
        View = view;
        view.Moved = Moved;
        List.Place(ListX, ListY, RowWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = 44;
    }

    public RowList List => Lists[0];
    public override double Width => PanelWidth;
    public override double Height => PanelHeight;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    void Moved(CharacterListChange what, int row)
    {
        if ((what & CharacterListChange.Row) != 0 && row >= 0) List.Mark(row);
        if ((what & CharacterListChange.List) != 0) { List.SetRows(View.Count, RowStep, end: -1); List.MarkAll(); }
        else if ((what & CharacterListChange.Picked) != 0) List.MarkAll();
        if ((what & CharacterListChange.Picked) != 0 && View.Picked >= 0) List.Show(View.Picked, RowHeight);
        Relay(PlacedMarks.All);
        if ((what & (CharacterListChange.Stage | CharacterListChange.Buttons)) != 0) StageMoved();
    }
    /// <summary>The buttons at the lower left stand elsewhere in the window's own units.</summary>
    public Action StageMoved = static () => { };

    // ---- the buttons at the edges of the stage

    /// <summary>The upper left of the stage in the window's units.</summary>
    public (double X, double Y) StageAt => (PanelWidth - View.Stage.Width, (PanelHeight - View.Stage.Height) / 2);
    public (double X, double Y) Corner(int i) => (StageAt.X + CornerX + i * CornerStep, StageAt.Y + View.Stage.Height - CornerY - CornerSize);
    /// <summary>How many buttons stand at the lower left: leave, options, and the regions where the lobby has them. The deletion of a
    /// whole account (feature DeleteAccount) is on in no version of the data, so it has no button here.</summary>
    public int Corners => View.RegionList ? 3 : 2;
    public double BurningY => Math.Max(41, StageAt.Y + 12);
    public (double X, double Y) HealthAt => (StageAt.X + 20, StageAt.Y + HealthY);

    static void Put(PlaceList into, CharacterListSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, pad: pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            double y = List.YOf(row);
            long thing = Thing(row);
            Put(into, CharacterListSpot.Row, row, ListX, y, RowWidth, RowHeight, thing, !View.CanPick(row), View.CanPick(row));
            if (!View.IsCharacter(row)) continue;
            switch (View.Rows[row].Delete)
            {
                case CharacterDelete.Waiting:
                    Put(into, CharacterListSpot.CancelDelete, row, ListX + RightButtonX, y + RowButtonY, RowButtonWidth, RowButtonHeight, thing);
                    break;
                case CharacterDelete.Ready:
                    Put(into, CharacterListSpot.FinalDelete, row, ListX + LeftButtonX, y + RowButtonY, RowButtonWidth, RowButtonHeight, thing);
                    Put(into, CharacterListSpot.Restore, row, ListX + RightButtonX, y + RowButtonY, RowButtonWidth, RowButtonHeight, thing);
                    break;
            }
        }
        into.Begin();
        if (MoveAt is { } at)
        {
            Put(into, CharacterListSpot.MoveUp, 0, ListX + MoveX, at + MoveUpY, MoveWidth, MoveHeight, View.Picked, !View.CanMove(-1));
            Put(into, CharacterListSpot.MoveDown, 0, ListX + MoveX, at + MoveDownY, MoveWidth, MoveHeight, View.Picked, !View.CanMove(1));
        }
        Put(into, CharacterListSpot.Delete, 0, DeleteX, SmallY, SmallSize, SmallSize, off: !View.CanDelete);
        Put(into, CharacterListSpot.Start, 0, StartX, StartY, StartWidth, StartHeight, off: !View.Creates && !View.CanStart);
        if (View.ServerList) Put(into, CharacterListSpot.ServerList, 0, ServersX, SmallY, SmallSize, SmallSize);
        into.Begin();
        for (int i = 0; i < Corners; i++)
        {
            var (x, y) = Corner(i);
            Put(into, i switch { 0 => CharacterListSpot.Exit, 1 => CharacterListSpot.Option, _ => CharacterListSpot.RegionList }, 0, x, y, CornerSize, CornerSize);
        }
        if (View.Burning) Put(into, CharacterListSpot.Burning, 0, BurningX, BurningY, BurningWidth, BurningHeight);
        if (View.Health)
            for (int i = 0; i < health.Length; i++) Put(into, CharacterListSpot.Health, i, HealthAt.X + health[i].X, HealthAt.Y + health[i].Y, health[i].W, health[i].H);
    }

    long Thing(int row) => View.IsCharacter(row) && long.TryParse(View.Rows[row].Sn, out long sn) ? sn : -1 - row;

    /// <summary>Where the two order arrows stand: beside the picked character while its row is in sight.</summary>
    public double? MoveAt
    {
        get
        {
            if (View.Character == null) return null;
            double y = List.YOf(View.Picked);
            return y > ListY - RowHeight / 4 && y + RowHeight < ListY + ListHeight + RowHeight / 4 ? y : null;
        }
    }

    static int RowOf(PlaceHit hit) => (CharacterListSpot)hit.Part is CharacterListSpot.Row or CharacterListSpot.FinalDelete or CharacterListSpot.Restore or CharacterListSpot.CancelDelete ? hit.Index : -1;
    public int RowUnder => RowOf(Hover);
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to)
    {
        if (RowOf(from) == RowOf(to)) return PlacedMarks.None;
        if (RowOf(from) >= 0) List.Mark(RowOf(from));
        if (RowOf(to) >= 0) List.Mark(RowOf(to));
        return PlacedMarks.Scrolled;
    }

    /// <summary>Two clicks on a character this close together begin the game (milliseconds).</summary>
    const uint TwoClicks = 300;
    uint clickedAt;
    int clicked = -1;

    protected override void Click(PlaceHit hit, bool shift)
    {
        int last = clicked;
        clicked = -1;
        switch ((CharacterListSpot)hit.Part)
        {
            case CharacterListSpot.Row: PickRow(hit.Index, last); break;
            case CharacterListSpot.MoveUp: View.Move(-1); break;
            case CharacterListSpot.MoveDown: View.Move(1); break;
            case CharacterListSpot.FinalDelete: View.FinalDelete(hit.Index); break;
            case CharacterListSpot.Restore: View.Restore(hit.Index); break;
            case CharacterListSpot.CancelDelete: View.CancelDelete(hit.Index); break;
            case CharacterListSpot.Delete: View.Delete(); break;
            case CharacterListSpot.ServerList: View.PickServers(); break;
            case CharacterListSpot.RegionList: View.PickRegions(); break;
            case CharacterListSpot.Start: View.Start(); break;
            case CharacterListSpot.Option: View.Options(); break;
            case CharacterListSpot.Exit: View.Exit(); break;
            case CharacterListSpot.Burning: View.PickBurning(); break;
            case CharacterListSpot.Health: View.PickHealth(hit.Index); break;
        }
    }

    void PickRow(int row, int last)
    {
        if (row != View.Picked) View.Pick(row);
        else if (ByPad || last == row && View.IsCharacter(row) && Now() - clickedAt < TwoClicks) { View.Start(); return; }
        (clicked, clickedAt) = (row, Now());
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (CharacterListSpot)hit.Part switch
    {
        CharacterListSpot.Row when hit.Index == View.Picked => StartWord,
        CharacterListSpot.Start => StartWord,
        CharacterListSpot.Delete => "$s_charselect_delete_char",
        _ => "ok",
    };
    /// <summary>What the big button says.</summary>
    public string StartWord => View.Creates ? "$s_charselect_create_char" : "$s_charselect_start_game";
    public override (int Part, int Index) PadFirst => View.Picked >= 0 ? ((int)CharacterListSpot.Row, View.Picked) : ((int)CharacterListSpot.Start, 0);
    readonly object page = new();
    public override object PadPage => page;
}

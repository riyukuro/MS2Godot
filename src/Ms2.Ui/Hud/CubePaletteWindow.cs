using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>What the build mode's list of pieces shows (<see cref="UgcCubePaletteDialogController"/>), read from its controller when it is drawn.</summary>
public sealed class CubePaletteView : WindowView, INativeCubePalette
{
    public enum Change { Controls, List, ListShown, Row, Preview, Steps }

    readonly UgcCubePaletteDialogController c;
    public CubePaletteView(UgcCubePaletteDialogController controller) => c = controller;

    public Action<Change> Moved = static _ => { };
    /// <summary>The first piece in sight, from 0.</summary>
    public Func<int> FirstShown = static () => 0;
    public NativeTextField Line { get; private set; }
    public void TakeLine(NativeTextField line) { Line = line; ShowSearched(); }
    /// <summary>A window that takes another's place shows what was searched for there.</summary>
    void ShowSearched() { if (Line is { Focused: false } line && c.Filter.Text is { Length: > 0 } text && text != line.Text) line.SetText(text); }

    // ---- the calls of the controller

    void INativeCubePalette.ControlsChanged() => Moved(Change.Controls);
    void INativeCubePalette.ListChanged(bool show) { ShowSearched(); Moved(show ? Change.ListShown : Change.List); }
    void INativeCubePalette.RowSelected() => Moved(Change.Row);
    void INativeCubePalette.PreviewChanged() => Moved(Change.Preview);
    void INativeCubePalette.RecentChanged() { }
    int INativeCubePalette.FirstRow => FirstShown();
    string INativeCubePalette.SearchText => Line?.Text ?? "";
    bool INativeCubePalette.SearchFocused { get => Line is { Focused: true }; set => Line?.Focus(value); }
    void INativeCubePalette.Stand(Action<double, double> own, double stageW, double stageH) => Layout(c, own, stageW, stageH);
    (int Width, int Height) INativeCubePalette.Size => ((int)(CubePaletteWindow.StandsWide * Fit), (int)(CubePaletteWindow.H * Fit));

    // ---- what shows

    public IReadOnlyList<CubeChoice> Types => c.Types;
    public IReadOnlyList<CubeChoice> Mains => c.MainCategories;
    public IReadOnlyList<CubeChoice> Subs => c.SubCategories;
    public IReadOnlyList<CubeChoice> Orders => c.Sorts;
    public bool IsType(int i) => Types[i].Id == c.Filter.Category && Types[i].Box == c.Filter.Box;
    public int Main => c.MainCategory;
    public int Sub => At(Subs, c.Filter.Tag);
    public int Order => At(Orders, c.Filter.SortType);
    static int At(IReadOnlyList<CubeChoice> of, int id)
    {
        for (int i = 0; i < of.Count; i++) if (of[i].Id == id) return i;
        return -1;
    }
    public bool UsableOnly => c.Filter.UsableOnly;
    public bool OwnedOnly => c.Filter.OwnedOnly;
    /// <summary>A helper in the owner's house sees nothing of what the owner has.</summary>
    public bool CanAskOwned => c.OwnedCanBeChosen;

    static readonly List<UgcCube> none = new();
    public IReadOnlyList<UgcCube> Pieces => c.Holder?.Cubes ?? none;
    public int Row => c.ShownRow;
    public CubePreview? Preview => c.Preview;
    public string SaleOf(UgcCube piece) => c.SaleTag(piece);
    /// <summary>The tooltip of the piece in a row.</summary>
    public IDictionary<string, object> TipOf(int row) => c.GetUserData("getTooltipFromItemID", new object[] { (uint)row });

    // ---- undo and redo (ours: the original has neither)

    void INativeCubePalette.StepsChanged() => Moved(Change.Steps);
    public bool CanUndo => c.CanUndoStep();
    public bool CanRedo => c.CanRedoStep();
    public void PickUndo() { if (CanUndo) c.UndoStep(); }
    public void PickRedo() { if (CanRedo) c.RedoStep(); }
    public string StepTip(bool redo) => c.StepTip(redo, key: true);

    // ---- what is clicked, by the names the movie has for it. What is chosen already reports nothing

    public void PickType(int i) { if (!IsType(i)) Tell("onCubeTypeChange", (uint)Types[i].Id, (uint)Types[i].Box); }
    public void PickMain(int i) { if (i != Main) Tell("onMainCategoryChange", Mains[i].Id); }
    public void PickSub(int i) { if (i != Sub) Tell("onSubCategoryChange", (uint)Subs[i].Id); }
    public void PickOrder(int i) { if (i != Order) Tell("onSortCategoryChange", (uint)Orders[i].Id); }
    public void PickUsable() => Tell("onUseableCube", !UsableOnly);
    public void PickOwned() { if (CanAskOwned) Tell("onOwnershipCube", !OwnedOnly); }
    public void PickSearch() => Tell("onSearchCubeItem", Line?.Text ?? "");
    public void PickPiece(int row) { if (row != Row) Tell("onItemChange", row); }
    public void PickTwice(int row) => Tell("onDoubleClickCube", (uint)row);
    public void PickPreview(int row) => Tell("onClickPreview", (uint)row);
    public void PickDestroy() { if (Preview is { Destroy: true }) Tell("onDestroyCubeItem"); }
}

public enum CubePaletteSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Type, Main, Sub, Order, Usable, Owned, Search, Magnifier, Piece, Picture, Destroy, Choice, Undo, Redo }

/// <summary>The build mode's list of pieces for a mouse, in the places of the original's. Only the two or three rows of pieces in sight have places
/// and pictures. The lists of its three choices open upwards, over what is above the window.</summary>
public sealed class CubePaletteWindow : PlacedWindow
{
    public const double W = 1289, H = 252, Shown = 1272;
    /// <summary>The width the original is placed by: its frame's, which has two empty units at the right.</summary>
    public const double StandsWide = 1291;
    public const int Columns = 10, ShownRows = 2, TypesShown = 7, OrdersShown = 5, ChoicesShown = 15;
    public const double Cell = 94, ListX = 312, ListY = 51, ListHigh = ShownRows * Cell, BarX = 1254, BarWide = 24, Arrow = 25;
    public const double TypeX = 7, TypeY = 8, TypeWidth = 113, TypeHigh = 31, TypeStep = 31, TypesHigh = 186, TypeBarX = 120, TypeBarHigh = 218;
    public const double MainX = 151, SubX = 309, OrderX = 467, DropY = 9, DropWidth = 154, DropHigh = 30, ChoiceHigh = 26, BoxBottom = 7;
    public const double UsableX = 628, OwnedX = 851, CheckY = 13, CheckWidth = 160, CheckHigh = 23;
    /// <summary>Undo and redo stand in the gap between the two checks.</summary>
    public const double UndoX = 791, RedoX = 818, StepY = 12, StepWidth = 24, StepHigh = 25;
    public const double SearchX = 1018, SearchY = 9, SearchWidth = 264, SearchHigh = 30, TextX = 5, TextY = 5, GoX = 1255, GoY = 12, GoWidth = 24, GoHigh = 25;
    public const double PreviewX = 153, PreviewY = 51, PreviewWidth = 150, PreviewHigh = 188, DestroyX = 121, DestroyY = 159, DestroyWidth = 22, DestroyHigh = 23;
    const double BoxBarX = 130, BoxBarWide = 23;

    static readonly PressSounds sounds = PressSounds.Of(
        (CubePaletteSpot.None, "nothing"), (CubePaletteSpot.Body, "the panel"), (CubePaletteSpot.Bar, "it is not dragged"), (CubePaletteSpot.Track, "the bar's groove"), (CubePaletteSpot.Close, "it has no such button"),
        (CubePaletteSpot.Search, "a field to write in"), (CubePaletteSpot.Picture, "a picture that explains itself"));

    public CubePaletteView View { get; }

    public CubePaletteWindow(CubePaletteView view) : base(3)
    {
        View = view;
        // the stage of the smallest screen cuts the window's empty left edge, as it does the original's
        view.CentredSize = (Shown, H);
        view.Moved = Moved;
        view.FirstShown = () => Pieces.First * Columns;
        Pieces.Place(ListX, ListY, Columns * Cell, ListHigh);
        Pieces.Bar.Place(BarX, ListY, BarWide, Arrow, ListHigh - 2 * Arrow);
        Types.Place(TypeX, TypeY, TypeWidth, TypesHigh);
        Types.Bar.Place(TypeBarX, TypeY, BarWide, Arrow, TypeBarHigh - 2 * Arrow);
        Pieces.Bar.MinThumb = 10;
        Pieces.SetRows(ShownRows, Cell);
        Types.SetRows(0, TypeStep);
        Box.Hide();
    }

    public RowList Pieces => Lists[0];
    /// <summary>The rows of the open choice.</summary>
    public RowList Box => Lists[1];
    public RowList Types => Lists[2];

    public override double Width => W;
    public override double Height => H;
    /// <summary>It stays where it is.</summary>
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    void Moved(CubePaletteView.Change what)
    {
        switch (what)
        {
            case CubePaletteView.Change.Steps: Relay(PlacedMarks.States); break;
            case CubePaletteView.Change.Controls:
                if (Types.Count != View.Types.Count) Types.SetRows(View.Types.Count, TypeStep);
                if (Dropped != CubePaletteSpot.None && ChoicesOf(Dropped).Count != Box.Count) Shut();
                Relay();
                break;
            case CubePaletteView.Change.List or CubePaletteView.Change.ListShown:
                Pieces.SetRows(Math.Max(ShownRows, (View.Pieces.Count + Columns - 1) / Columns), Cell);
                shownRow = View.Row;
                if (what == CubePaletteView.Change.ListShown) Pieces.Show(Math.Max(0, shownRow) / Columns, Cell);
                (clicked, clickedAt) = (-1, 0);
                Relay();
                break;
            case CubePaletteView.Change.Row:
                if (shownRow >= 0) Pieces.Mark(shownRow / Columns);
                shownRow = View.Row;
                if (shownRow >= 0) { Pieces.Mark(shownRow / Columns); Pieces.Show(shownRow / Columns, Cell); }
                Relay(PlacedMarks.Scrolled | PlacedMarks.States);
                break;
            case CubePaletteView.Change.Preview: Relay(); break;
        }
    }
    int shownRow = -1;

    // ---- the open choice

    /// <summary>Which of the three choices is open.</summary>
    public CubePaletteSpot Dropped { get; private set; }

    public IReadOnlyList<CubeChoice> ChoicesOf(CubePaletteSpot spot) => spot switch { CubePaletteSpot.Main => View.Mains, CubePaletteSpot.Sub => View.Subs, _ => View.Orders };
    public int ChosenOf(CubePaletteSpot spot) => spot switch { CubePaletteSpot.Main => View.Main, CubePaletteSpot.Sub => View.Sub, _ => View.Order };
    /// <summary>The box with the choices: its lower edge stays, so it reaches as far up as it has rows.</summary>
    public (double X, double Y, double High) DropBox { get; private set; }
    /// <summary>The box came or went.</summary>
    public Action BoxMoved = static () => { };

    void Drop(CubePaletteSpot what)
    {
        if (Dropped == what || ChoicesOf(what).Count == 0) { CloseOver(); return; }
        Dropped = what;
        int count = ChoicesOf(what).Count, shows = Math.Min(count, what == CubePaletteSpot.Order ? OrdersShown : ChoicesShown);
        double x = what switch { CubePaletteSpot.Main => MainX, CubePaletteSpot.Sub => SubX, _ => OrderX }, high = shows * ChoiceHigh + 2;
        DropBox = (x, BoxBottom - high, high);
        Box.Place(x + 1, DropBox.Y + 1, DropWidth - 2, high - 2);
        Box.Bar.Place(x + BoxBarX, DropBox.Y + 1, BoxBarWide, Arrow, high - 2 - 2 * Arrow);
        Box.SetRows(count, ChoiceHigh);
        Box.Bar.MoveTo(0);
        if (ChosenOf(what) is >= 0 and var at) Box.Show(at, ChoiceHigh);
        BoxMoved();
        Relay();
    }

    void Shut()
    {
        Dropped = CubePaletteSpot.None;
        Box.Hide();
        BoxMoved();
    }

    protected override bool CloseOver()
    {
        if (Dropped == CubePaletteSpot.None) return false;
        Shut();
        Relay();
        return true;
    }

    void Choose(int i)
    {
        var from = Dropped;
        CloseOver();
        switch (from)
        {
            case CubePaletteSpot.Main: View.PickMain(i); break;
            case CubePaletteSpot.Sub: View.PickSub(i); break;
            case CubePaletteSpot.Order: View.PickOrder(i); break;
        }
    }

    // ---- the places

    protected override void Lay(PlaceList into)
    {
        into.Begin(2);
        for (int i = Types.First; i < Types.End; i++)
        {
            into.In(i);
            Put(CubePaletteSpot.Type, i, TypeX, Types.YOf(i), TypeWidth, TypeHigh, (long)View.Types[i].Id << 8 | (uint)View.Types[i].Box);
        }
        into.Begin();
        Put(CubePaletteSpot.Main, 0, MainX, DropY, DropWidth, DropHigh, off: View.Mains.Count == 0);
        Put(CubePaletteSpot.Sub, 0, SubX, DropY, DropWidth, DropHigh, off: View.Subs.Count == 0);
        Put(CubePaletteSpot.Order, 0, OrderX, DropY, DropWidth, DropHigh, off: View.Orders.Count == 0);
        Put(CubePaletteSpot.Usable, 0, UsableX, CheckY, CheckWidth, CheckHigh);
        Put(CubePaletteSpot.Owned, 0, OwnedX, CheckY, CheckWidth, CheckHigh, off: !View.CanAskOwned);
        Put(CubePaletteSpot.Undo, 0, UndoX, StepY, StepWidth, StepHigh, off: !View.CanUndo);
        Put(CubePaletteSpot.Redo, 0, RedoX, StepY, StepWidth, StepHigh, off: !View.CanRedo);
        Put(CubePaletteSpot.Search, 0, SearchX, SearchY, SearchWidth, SearchHigh);
        Put(CubePaletteSpot.Magnifier, 0, GoX, GoY, GoWidth, GoHigh);
        if (View.Preview is { } shown)
        {
            Put(CubePaletteSpot.Picture, 0, PreviewX, PreviewY, PreviewWidth, PreviewHigh, shown.Cube.ItemId, pad: false);
            if (shown.Destroy) Put(CubePaletteSpot.Destroy, 0, PreviewX + DestroyX, PreviewY + DestroyY, DestroyWidth, DestroyHigh, ThingOf(shown.Cube));
        }
        into.Begin(0);
        var pieces = View.Pieces;
        for (int row = Pieces.First; row < Pieces.End; row++)
        {
            into.In(row);
            for (int i = row * Columns; i < Math.Min(pieces.Count, (row + 1) * Columns); i++)
                Put(CubePaletteSpot.Piece, i, ListX + i % Columns * Cell, Pieces.YOf(row), Cell, Cell, ThingOf(pieces[i]));
        }
        if (Dropped == CubePaletteSpot.None) return;
        var choices = ChoicesOf(Dropped);
        into.Above(false);
        into.Begin(1);
        for (int i = Box.First; i < Math.Min(Box.End, choices.Count); i++)
        {
            into.In(i);
            Put(CubePaletteSpot.Choice, i, Box.X, Box.YOf(i), Box.Width, ChoiceHigh, (long)Dropped << 32 | (uint)choices[i].Id);
        }

        void Put(CubePaletteSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true) => into.Add((int)part, index, x, y, w, h, thing, off, pad: pad);
    }

    static long ThingOf(UgcCube piece) => piece.InstanceId != 0 ? piece.InstanceId : piece.ItemId;

    /// <summary>The place of a type in the window while its row shows.</summary>
    public (double X, double Y)? TypeAt(int id)
    {
        for (int i = Types.First; i < Types.End; i++) if (View.Types[i].Id == id) return (TypeX, Types.YOf(i));
        return null;
    }

    // ---- the mouse

    /// <summary>The piece the mouse is on, -1 for none.</summary>
    public int Under => UnderOf(Hover);
    static int UnderOf(PlaceHit hit) => hit.Part == (int)CubePaletteSpot.Piece ? hit.Index : -1;
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to)
    {
        var (a, b) = (UnderOf(from), UnderOf(to));
        if (a == b) return PlacedMarks.None;
        if (a >= 0) Pieces.Mark(a / Columns);
        if (b >= 0) Pieces.Mark(b / Columns);
        return PlacedMarks.Scrolled;
    }

    /// <summary>Within so many ms a second click is a double one, as in the player of the movies.</summary>
    const uint Twice = 400;
    int clicked = -1;
    uint clickedAt;

    protected override void Click(PlaceHit hit, bool shift)
    {
        int i = hit.Index;
        switch ((CubePaletteSpot)hit.Part)
        {
            case CubePaletteSpot.Type: View.PickType(i); break;
            case CubePaletteSpot.Main or CubePaletteSpot.Sub or CubePaletteSpot.Order: Drop((CubePaletteSpot)hit.Part); break;
            case CubePaletteSpot.Usable: View.PickUsable(); break;
            case CubePaletteSpot.Owned: View.PickOwned(); break;
            case CubePaletteSpot.Undo: View.PickUndo(); break;
            case CubePaletteSpot.Redo: View.PickRedo(); break;
            case CubePaletteSpot.Magnifier: View.PickSearch(); break;
            case CubePaletteSpot.Destroy: View.PickDestroy(); break;
            case CubePaletteSpot.Choice: Choose(i); break;
            case CubePaletteSpot.Piece:
                uint now = Now();
                bool twice = clicked == i && now - clickedAt <= Twice;
                (clicked, clickedAt) = (twice ? -1 : i, now);
                View.PickPiece(i);
                if (twice) View.PickTwice(i);
                break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => hit.Part == (int)CubePaletteSpot.Piece;
    protected override void RightClick(PlaceHit hit, double x, double y) => View.PickPreview(hit.Index);

    protected override int FieldPart => (int)CubePaletteSpot.Search;

    // ---- the pad

    public override (int Part, int Index) PadFirst => Dropped != CubePaletteSpot.None ? ((int)CubePaletteSpot.Choice, Math.Max(0, ChosenOf(Dropped))) : ((int)CubePaletteSpot.Piece, Math.Max(View.Row, Pieces.First * Columns));
    /// <summary>The open choice takes the focus.</summary>
    public override object PadPage => pages[(int)Dropped];
    static readonly object[] pages = Enumerable.Range(0, (int)CubePaletteSpot.Order + 1).Select(static _ => new object()).ToArray();
    public override bool HasTabs => View.Types.Count > 1;
    public override bool StepTab(int by)
    {
        int n = View.Types.Count, at = 0;
        if (n == 0) return false;
        for (int i = 0; i < n; i++) if (View.IsType(i)) at = i;
        View.PickType(((at + by) % n + n) % n);
        return true;
    }
}

/// <summary>The list of pieces drawn by the engine, on the stage of the dialogs. What it reports reaches
/// <see cref="UgcCubePaletteDialogController"/> as the movie's callbacks do.</summary>
public sealed class CubePaletteWindowHost : PlacedWindowHost
{
    /// <summary>The housing guide's arrow asks by this name where the search field is.</summary>
    const string SearchName = "m_cubeSearch";
    const int SearchChars = 50;

    public readonly CubePaletteWindow Window;

    public CubePaletteWindowHost(UgcCubePaletteDialogController c) : this(c, new CubePaletteWindow(new CubePaletteView(c))) { }

    CubePaletteWindowHost(UgcCubePaletteDialogController c, CubePaletteWindow window) : base(c.Movie, window)
    {
        Window = window;
        INativeCubePalette view = window.View;
        Join(window.View, () =>
        {
            window.View.Report = static (_, _) => null;
            if (c.Native == view) (c.Native, c.BackInside, c.TypePlace) = (null, null, null);
        });
        c.Native = view;
        c.BackInside = window.Back;
        c.TypePlace = type => Entity is { } e && window.TypeAt(type) is var (x, y) ? (e.x + x * e.scaleX, e.y + y * e.scaleY) : null;
    }

    protected override bool Fits => true;
    /// <summary>The pad builds while the list shows: its focus comes to the list only when it is asked for.</summary>
    protected override bool PadEntersByItself => false;

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        // the list of a choice stands above the window: the mouse is on the window there too
        var over = Box(e, "m_choices", 1, 1);
        over.visible = false;
        Window.BoxMoved = () =>
        {
            over.visible = Window.Dropped != CubePaletteSpot.None;
            if (over.visible) (over.x, over.y, over.width, over.height) = (Window.DropBox.X, Window.DropBox.Y, CubePaletteWindow.DropWidth, Window.DropBox.High);
        };
        AddField(e, SearchName, SearchChars, CubePaletteWindow.SearchX + CubePaletteWindow.TextX, CubePaletteWindow.SearchY + CubePaletteWindow.TextY,
            CubePaletteWindow.GoX - 4 - CubePaletteWindow.SearchX - CubePaletteWindow.TextX, 21);
        Window.View.TakeLine(Window.Field);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((CubePaletteSpot)at.Part is CubePaletteSpot.Undo or CubePaletteSpot.Redo)
        {
            if (!at.Off) TextTooltip(Window.View.StepTip((CubePaletteSpot)at.Part == CubePaletteSpot.Redo), at.X, at.Y, at.Width, at.Height, 2);
            return;
        }
        int row = (CubePaletteSpot)at.Part switch
        {
            CubePaletteSpot.Piece => at.Index,
            CubePaletteSpot.Picture when Window.View.Preview is { } shown => shown.Row,
            _ => -1,
        };
        if (row >= 0 && Window.View.TipOf(row) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

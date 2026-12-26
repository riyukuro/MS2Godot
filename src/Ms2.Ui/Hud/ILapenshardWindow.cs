using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Where the fusion page of the lapenshard window stands: nothing put in, a lapenshard put in, and the two results.</summary>
public enum LapenMoment { Start, Chosen, Success, Fail }

/// <summary>What the fusion page shows beside its lists. Every text is ready to draw; an empty one is not shown.</summary>
public sealed record LapenBoard
{
    public static readonly LapenBoard Empty = new();
    public LapenMoment Moment { get; init; }
    /// <summary>The lapenshard put in, by its key in the lists (<see cref="LapenshardSystemController.KeyOf"/>).</summary>
    public long Key { get; init; }
    public string Binding { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>What it becomes.</summary>
    public string NextBinding { get; init; } = "";
    public string NextName { get; init; } = "";
    /// <summary>The lapenshards that go into it, then the crystals.</summary>
    public IReadOnlyList<BoardLine> Lines { get; init; } = Array.Empty<BoardLine>();
    public string Chance { get; init; } = "";
    public string Fee { get; init; } = "";
    /// <summary>With a result: the lapenshard as it was put in, which the film works on until it tells the result.</summary>
    public string Before { get; init; } = "";
    public string BeforeName { get; init; } = "";
    /// <summary>The result is of the last tier.</summary>
    public bool Last { get; init; }

    /// <summary>The same lapenshard at the same price: a bag change makes a new board of what still stands as it did.</summary>
    public bool SameOffer(LapenBoard other) => (Moment, Key, Name, NextName, Chance, Fee) == (other.Moment, other.Key, other.Name, other.NextName, other.Chance, other.Fee)
        && Lines.SequenceEqual(other.Lines);
}

/// <summary>A list of a page: the bag its slots bind to, how many it holds, the one put in and those that go into it.</summary>
public readonly record struct LapenList(string Bag, int Count, int Selected, IReadOnlyList<int> Picked);

/// <summary>A drawn lapenshard window, for the controller.</summary>
public interface ILapenshardWindow
{
    AsObject Open(UiHost host);
    bool CoversStage { get; }
    /// <summary>The size the window is centred by.</summary>
    (double Width, double Height) CentredSize { get; }
    /// <summary>The page was turned to, or the window has just come up.</summary>
    void ShowPage(int tab);
    /// <summary>The fusion page's board changed; <paramref name="film"/>: with the movement to it, else at rest.</summary>
    void Show(LapenBoard board, bool film);
    /// <summary>The items or marks of the page's lists changed, or what is worn.</summary>
    void ListsChanged();
    /// <summary>The slots that take the lapenshard picked up are lit, or no longer.</summary>
    void LightsChanged();
    void SlotChanged(string binding);
    /// <summary>The window is opened for a lapenshard of the bag: it is picked where the window has a place that says what can be done with it.</summary>
    void Point(long uid);
    /// <summary>Back or Esc: true when something inside the window was closed by it.</summary>
    bool StepBack();
}

/// <summary>What a drawn lapenshard window asks of its controller.</summary>
public interface ILapenshardController
{
    string Movie { get; }
    ILapenshardWindow Native { get; set; }
    int CurrentTab { get; }
    LapenBoard Board { get; }
    BoardWait Waits { get; }
    /// <summary>The kind (1 red, 2 blue, 4 green) whose slots are lit, 0 for none.</summary>
    int SelectedKind { get; }
    int ListCount { get; }
    LapenList List(int list);
    Item ItemAt(string binding);
    bool SlotMembers(string name, List<(string, object)> members);
    IDictionary<string, object> GetSlotTooltip(string name);
    int WornItemId(int slot);
    void ChooseTab(int tab);
    /// <summary>The fusion page: puts a lapenshard in, or gives one of the second list to it and takes it back.</summary>
    void ChooseItem(int list, long key);
    /// <summary>The large button of the fusion page, for the board it stands on.</summary>
    void PressButton(LapenBoard board);
    /// <summary>The film of the fusion is over and its result stands there.</summary>
    void FilmDone();
    /// <summary>The equip page: puts a lapenshard of the bag on.</summary>
    void PutOn(long uid);
    /// <summary>Puts a lapenshard of the bag on a slot (1 to 6), as dropping it there does.</summary>
    void PutInto(long uid, int slot);
    /// <summary>The kind (1 red, 2 blue, 4 green) of a lapenshard of the bag, 0 for none.</summary>
    int KindOf(long uid);
    void TakeOff(int slot);
    /// <summary>Puts the skill of a worn lapenshard on a quick slot.</summary>
    void UseWorn(int slot);
    void Close();
}

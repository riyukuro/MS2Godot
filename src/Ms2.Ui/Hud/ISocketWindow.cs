using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Where a page of the socket window stands: nothing put in, an item put in, and the two results.</summary>
public enum SocketMoment { Start, Chosen, Success, Fail }

/// <summary>One socket of an item as a page shows it: its slot binding, locked or open, and the text beside it.</summary>
public readonly record struct SocketHole(string Binding, bool Locked, string Text);

/// <summary>One side of the exchange page: the item put in and its open sockets.</summary>
public sealed record SocketSide(long Uid, string Binding, string Name, IReadOnlyList<SocketHole> Holes);

/// <summary>What a page of the socket window shows beside its lists. Every text is ready to draw; an empty one is not shown.</summary>
public sealed record SocketBoard
{
    public static readonly SocketBoard Empty = new();
    public SocketMoment Moment { get; init; }
    /// <summary>The item put in.</summary>
    public long Uid { get; init; }
    public string Binding { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>The second item: the gem of the next tier, or the equipment that takes the sockets.</summary>
    public string OtherBinding { get; init; } = "";
    public string OtherName { get; init; } = "";
    /// <summary>The equipment an unlock uses up: its slot, how many are put in and how many it takes (0: none).</summary>
    public string EquipBinding { get; init; } = "";
    public string EquipCount { get; init; } = "";
    public int EquipNeed { get; init; }
    /// <summary>The unlock uses up materials alone, no second piece.</summary>
    public bool NoPieces { get; init; }
    public IReadOnlyList<BoardLine> Lines { get; init; } = Array.Empty<BoardLine>();
    public IReadOnlyList<SocketHole> Holes { get; init; } = Array.Empty<SocketHole>();
    /// <summary>The socket an unlock opens or opened (-1: none).</summary>
    public int Opening { get; init; } = -1;
    public string Chance { get; init; } = "";
    public string Fee { get; init; } = "";
    public string Sale { get; init; } = "";
    /// <summary>Said in place of the materials: the last tier, every socket open.</summary>
    public string Notice { get; init; } = "";
    /// <summary>The line under the sockets (gemstone page).</summary>
    public string Hint { get; init; } = "";
    /// <summary>The exchange page's two sides, null while a side is empty.</summary>
    public SocketSide Source { get; init; }
    public SocketSide Dest { get; init; }
}

/// <summary>A list of a page: the bag its slots bind to, how many items it holds, and what is marked in it. A list with
/// <see cref="Picks"/> above 1 takes several items.</summary>
public readonly record struct SocketList(string Bag, int Count, int Selected, int Fresh, int Picks, IReadOnlyList<int> Picked);

/// <summary>A drawn socket window, for the controller.</summary>
public interface ISocketWindow
{
    AsObject Open(UiHost host);
    bool CoversStage { get; }
    /// <summary>The size the window is centred by.</summary>
    (double Width, double Height) CentredSize { get; }
    /// <summary>The pages there are, and the first one shown.</summary>
    void Start(IReadOnlyList<int> tabs, int tab);
    /// <summary>Another page: its lists and its board.</summary>
    void ShowPage(int tab);
    /// <summary>The page's board changed; <paramref name="film"/>: with the movement to it, else at rest.</summary>
    void Show(SocketBoard board, bool film);
    /// <summary>The items or marks of the page's lists changed.</summary>
    void ListsChanged();
    void SlotChanged(string binding);
    /// <summary>Back or Esc: true when something inside the window was closed by it.</summary>
    bool StepBack();
}

/// <summary>What a drawn socket window asks of its controller.</summary>
public interface ISocketController
{
    string Movie { get; }
    ISocketWindow Native { get; set; }
    int CurrentTab { get; }
    /// <summary>The client has the page that moves gemstones from one item to another.</summary>
    bool Swaps { get; }
    SocketBoard Board { get; }
    BoardWait Waits { get; }
    /// <summary>The text of the page's button, empty where the page has none.</summary>
    string ButtonLabel { get; }
    bool ButtonOn { get; }
    int ListCount { get; }
    SocketList List(int list);
    Item ItemAt(string binding);
    bool SlotMembers(string name, List<(string, object)> members);
    IDictionary<string, object> GetSlotTooltip(string name);
    void ChooseTab(int tab);
    void ChooseItem(int list, long uid);
    void PressButton(long uid);
    /// <summary>The gemstone page: take the gemstone out of a socket of the item shown.</summary>
    void TakeOut(long uid, int socket);
    void Close();
}

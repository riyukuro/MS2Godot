using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The two windows with a list of items and one board: the limit break and the enchant transfer.</summary>
public enum BoardKind { LimitBreak, Transfer }

/// <summary>The answer such a window waits for: none, the one to a chosen item, the one that was paid for.</summary>
public enum BoardWait { None, Choose, Pay }

/// <summary>A slot of the board and the text with it: a material with its count, or an item that comes out with its name.</summary>
public readonly record struct BoardLine(string Binding, string Text);

/// <summary>What the board shows of the chosen item.</summary>
public sealed class BoardInfo
{
    public long Uid;
    /// <summary>The slot and the name of the item, and of what it becomes (the limit break only).</summary>
    public string Binding, Name, ResultBinding, ResultName;
    public string Fee;
    /// <summary>The materials of a limit break, or the items of a transfer.</summary>
    public List<BoardLine> Lines = new();
}

/// <summary>The limit break or transfer window drawn without its movie: what its controller tells it.</summary>
public interface IBoardWindow
{
    /// <summary>Makes the window on its host's stage and gives the clip the dialog's placing, layer and drag work on.</summary>
    AsObject Open(UiHost host);
    /// <summary>The window covers the whole stage (a phone's), also with a talk open.</summary>
    bool CoversStage => false;
    /// <summary>The window is empty and waits for an item.</summary>
    void Start();
    /// <summary>The items that can be put in, by their slot bindings.</summary>
    void SetItems(IReadOnlyList<string> bindings);
    /// <summary>An item is on the board.</summary>
    void Show(BoardInfo info);
    /// <summary>What is held of the materials has changed.</summary>
    void Update(BoardInfo info);
    /// <summary>The server has done it: the film starts.</summary>
    void Result();
    /// <summary>The item is taken out.</summary>
    void Reset();
    /// <summary>A slot's item is filled again.</summary>
    void SlotChanged(string binding);
    /// <summary>The key that closes windows: true when the window has taken it.</summary>
    bool StepBack() => false;
}

/// <summary>What a layout needs of the controller behind it, the same for the limit break and the transfer.</summary>
public interface IBoardController
{
    string Movie { get; }
    BoardKind Board { get; }
    IBoardWindow Native { get; set; }
    BoardWait Waits { get; }
    /// <summary>The members of a slot's object; false for an empty slot.</summary>
    bool SlotMembers(string name, List<(string, object)> members);
    /// <summary>The item in a slot of the list, 0 for none.</summary>
    long ItemAt(string binding);
    IDictionary<string, object> GetSlotTooltip(string name);
    void ChooseItem(long uid);
    /// <summary>The work is paid for, when this item is still the one on the board.</summary>
    void PayFor(long uid);
    /// <summary>On from the result of this item.</summary>
    void NextAfter(long uid);
    void Close();
    /// <summary>The words on the button, or their key in the movie's string table; <paramref name="done"/> with a result out.</summary>
    string ButtonLabel(bool done);
}

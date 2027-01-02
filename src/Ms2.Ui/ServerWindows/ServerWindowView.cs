using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The window a server described, as it is on the screen: what its texts say, which choice is open and what a press does. The window with
/// a mouse and the page of a phone both hold one; neither knows the packets.
/// </summary>
public sealed class ServerWindowView : WindowView
{
    public const string FromKey = "$s_ms2godot_server_window_from", PasswordKey = "$s_ms2godot_server_window_password", NewerKey = "$s_ms2godot_server_window_part",
        RefusedKey = "$s_ms2godot_server_window_refused";

    /// <summary>What it shows; null before the first one and after the last.</summary>
    public HeldWindow Held { get; private set; }
    public IServerWindowNames Names { get; private set; }
    /// <summary>The client's own words by their keys.</summary>
    public Func<string, string> Words = static key => key;
    /// <summary>The clock the countdowns go by, in seconds.</summary>
    public Func<double> Clock = static () => 0;
    /// <summary>A button is pressed: its part, its row or "", and its id.</summary>
    public Action<string, string, string> Pressed = static (_, _, _) => { };
    /// <summary>The slot of an item cell, made when it is first shown; null while the item's data is not there yet.</summary>
    public Func<ServerItem, ItemInfoSlot> SlotOf = static _ => null;
    /// <summary>The address of a picture: a file of the data, or "movie#symbol". Null for one the game does not have, or not yet.</summary>
    public Func<ServerPicture, string> PictureOf = static _ => null;
    /// <summary>What it shows is not what it showed; true: it is another window, or another tab of it, and begins at its top.</summary>
    public Action<bool> Moved = static _ => { };

    string open;        // the choice whose options show
    int tab = -1, version = -1;

    public string Title => Held?.Now.Title.Line(Names, WindowLimits.ShortText) ?? "";
    /// <summary>The client's own word that a server speaks here; "" in a window of the client's own.</summary>
    public string From => Held is { IsOwn: true } ? "" : Words(FromKey);
    /// <summary>The client's own line under the parts of a window that takes a number.</summary>
    public string Warning => Held is { IsOwn: false, Now.HasNumber: true } ? Words(PasswordKey) : "";
    /// <summary>What the client puts in place of the parts it does not draw.</summary>
    public string Newer => Words(NewerKey);
    /// <summary>The line that lies over the end of the column for a while, or "".</summary>
    public string Line => Held?.Line is { } l ? l.Text?.In(Names) ?? Words(RefusedKey) : "";
    public bool LineIsGood => Held?.Line is { Done: true };

    public int Tabs => Held?.Now.Tabs.Count ?? 0;
    public int Tab => Held?.Tab ?? 0;
    public string TabTitle(int i) => Held.Now.Tabs[i].Title.Line(Names, WindowLimits.ShortText);
    public IReadOnlyList<ServerButton> Foot => Held?.Now.Foot ?? [];

    /// <summary>Shows a window; the same one again keeps where the player is in it.</summary>
    public void Show(HeldWindow held, IServerWindowNames names)
    {
        bool other = held != Held;
        (Held, Names) = (held, names);
        if (other) open = null;
        Follow(other);
    }

    /// <summary>Each frame, after what changed was taken over: the clocks go on.</summary>
    public Action Ticked = static () => { };

    /// <summary>Each frame.</summary>
    public void Tick()
    {
        Follow();
        if (Held != null) Ticked();
    }

    /// <summary>Takes over what changed since the last time.</summary>
    public void Follow(bool anew = false)
    {
        if (Held == null || !anew && version == Held.Version) return;
        bool other = anew || tab != Held.Tab;
        (version, tab) = (Held.Version, Held.Tab);
        if (other || open != null && !Held.Has(open)) open = null;
        Moved(other);
    }

    /// <summary>A name, a picture or the letters are others: everything is written anew at its place.</summary>
    public void Again()
    {
        if (Held != null) Moved(false);
    }

    public bool IsOpen(string choice) => open != null && open == choice;

    public void ShowTab(int i)
    {
        if (Held == null) return;
        Held.ShowTab(i);
        Follow();
    }

    /// <summary>Closes the options of the open choice; whether there was one.</summary>
    public bool CloseChoice()
    {
        if (open == null) return false;
        open = null;
        Moved(false);
        return true;
    }

    /// <summary>What a press on a piece does. <paramref name="steps"/>: how many steps of a number one press takes.</summary>
    public void Press(ServerBlock block, ServerPiece piece, int steps = 1)
    {
        if (Held == null || block.Part == null) return;
        switch (piece.Kind)
        {
            case ServerPieceKind.Button: PressButton(block.Part, block.Row, piece.Button); break;
            case ServerPieceKind.Field:
                open = IsOpen(block.Part) ? null : block.Part;
                Moved(false);
                break;
            case ServerPieceKind.Option:
                open = null;
                int before = Held.Version;
                Held.Enter(block.Part, piece.Index);
                if (Held.Version == before) Moved(false); else Follow();
                break;
            case ServerPieceKind.Less or ServerPieceKind.More when NumberOf(block.Part) is { } n:
                Enter(block.Part, Held.ValueOf(n) + (long) n.Step * (piece.Kind == ServerPieceKind.Less ? -steps : steps));
                break;
        }
    }

    public ServerPart.Number NumberOf(string part) => Held?.Now.Entries.FirstOrDefault(e => e.Id == part) as ServerPart.Number;

    public void Enter(string part, long value)
    {
        Held?.Enter(part, value);
        Follow();
    }

    /// <summary>The track of a number is held or pressed at a share of its length.</summary>
    public void Slide(string part, double share)
    {
        if (NumberOf(part) is { } n) Enter(part, ServerWindowLayout.At(n, share));
    }

    /// <summary>A button is pressed; one that is off says why instead.</summary>
    public void PressButton(string part, string row, string button)
    {
        if (Held?.Now.Button(part, row, button) is not { } b) return;
        if (Held.Takes(part, row, b)) Pressed(part, row, button);
        else if (WhyOff(part, row, button) != null) Held.Say(new(b.Why, false), Clock() + ServerWindowState.LineStands);
        Follow();
    }

    /// <summary>The server's reason why a button is off, or null.</summary>
    public string WhyOff(string part, string row, string button) =>
        Held?.Now.Button(part, row, button) is { On: false, Why: { } why } ? why.In(Names) is { Length: > 0 } s ? s : null : null;
}

/// <summary>The blocks of a window at one width, and which of them look different after a change.</summary>
public sealed class ServerWindowColumn(ServerWindowSizes sizes, IServerWindowInk ink)
{
    public readonly ServerWindowLayout Layout = new(sizes, ink);
    public ServerWindowSizes Sizes => sizes;

    public List<ServerBlock> Blocks { get; private set; } = [];
    /// <summary>The blocks that look different since the last <see cref="Place"/>, when their count and heights are the same.</summary>
    public readonly List<int> Changed = [];
    /// <summary>The height of all blocks with the room between them.</summary>
    public double Height { get; private set; }
    readonly List<(int Block, ServerPiece Piece, bool Ran, long Showed)> clocks = [];

    /// <summary>Places the window's parts anew; false when only the blocks of <see cref="Changed"/> are to be drawn again.</summary>
    public bool Place(ServerWindowView view, double width)
    {
        var next = view.Held == null ? [] : Layout.Place(view.Held, view.Names, width, view.Clock(), view.IsOpen, view.Newer);
        Changed.Clear();
        bool moved = next.Count != Blocks.Count;
        for (int i = 0; i < next.Count && !moved; i++)
        {
            moved = !next[i].Fills(Blocks[i]);
            if (!next[i].Looks(Blocks[i])) Changed.Add(i);
        }
        Blocks = next;
        Height = 0;
        clocks.Clear();
        for (int i = 0; i < next.Count; i++)
        {
            Height += next[i].Beside ? 0 : next[i].Height + (i < next.Count - 1 ? next[i].Gap : 0);
            foreach (var p in next[i].Pieces)
                if (p.Kind == ServerPieceKind.Time) clocks.Add((i, p, Left(view, i, p) > 0, Seconds(view, i, p)));
        }
        return moved;
    }

    /// <summary>The seconds left on a countdown.</summary>
    public double Left(ServerWindowView view, int block, ServerPiece clock) =>
        view.Held?.Left(Blocks[block].Part, Blocks[block].Row.Length == 0 ? null : Blocks[block].Row, clock.Seconds, view.Clock()) ?? 0;
    long Seconds(ServerWindowView view, int block, ServerPiece clock) => (long) Math.Ceiling(Left(view, block, clock));

    /// <summary>Whether time passes on it.</summary>
    public bool Counts => clocks.Count > 0;

    /// <summary>The blocks that show another second since the last <see cref="Tick"/>.</summary>
    public readonly List<int> Ran = [];

    /// <summary>Each frame of a window with countdowns: fills <see cref="Ran"/>. True when one ended, so that the text for its end takes its place.</summary>
    public bool Tick(ServerWindowView view)
    {
        Ran.Clear();
        bool ended = false;
        for (int i = 0; i < clocks.Count; i++)
        {
            var (block, piece, ran, showed) = clocks[i];
            long now = Seconds(view, block, piece);
            if (now == showed) continue;
            clocks[i] = (block, piece, now > 0, now);
            ended |= ran && now == 0;
            if (!Ran.Contains(block)) Ran.Add(block);
        }
        return ended;
    }
}

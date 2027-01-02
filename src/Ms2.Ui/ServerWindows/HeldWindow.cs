using System.Text.Json.Nodes;

namespace Ms2.Ui.ServerWindows;

/// <summary>A yes or no the client asks before it sends a press.</summary>
/// <param name="Revision">The revision the player pressed in: the server refuses the press when the button's meaning changed since.</param>
/// <param name="Amount">How many are bought when the price is for one; null when the price is the whole price.</param>
/// <param name="Values">The window's numbers and choices as they stood then: a yes is a yes to these, whatever the server changed since.</param>
/// <param name="Of">The button's row of a list as the player read it; null outside one.</param>
public sealed record ServerQuestion(string Part, string Row, ServerButton Button, uint Revision, int? Amount, IReadOnlyList<(string Part, int Value)> Values, ServerRow Of = null)
{
    public decimal Total => Button.Cost is { } cost ? (decimal) cost.Each * (Amount ?? 1) : 0;

    /// <summary>The window still has the button, and it still means what the player is asked about. A row that only counts, or whose clock
    /// runs, means the same.</summary>
    internal bool StandsIn(WindowDescription now) => now.Button(Part, Row, Button.Id) is { On: true } b && b.Cost == Button.Cost
        && ServerText.Same(b.Text, Button.Text) && ServerText.Same(b.Ask, Button.Ask) && (Of == null || now.Row(Part, Row) is { } row && Of.SaysWhat(row));
}

/// <summary>A line the window shows for a while: the server's answer, or why a button is off. <c>Text</c> null is a refusal without a
/// reason.</summary>
public sealed record ServerLine(ServerText Text, bool Done);

/// <summary>A button of a window of the client's own is pressed, with the value of every number and choice of it.</summary>
public delegate void OwnPress(string part, string row, string button, IReadOnlyList<(string Part, int Value)> values);

/// <summary>
/// A window this client holds: shown, or waiting as a notice. The tree of the server's JSON is the truth; a change is made in it and
/// the whole window is read and checked again, so a changed window obeys the same rules as a new one.
/// </summary>
public sealed class HeldWindow
{
    readonly Dictionary<string, double> arrivals = [];
    readonly Dictionary<string, int> numbers = [];
    readonly Dictionary<string, string> choices = [];
    readonly Dictionary<(string Part, string Row, string Button), (uint Act, double Until)> presses = [];
    JsonObject tree;
    double arrived;
    int size;        // of the tree, never below what it has
    string tab;

    internal HeldWindow(uint number, uint revision, JsonObject tree, int bytes, double now, OwnPress own = null)
    {
        (Number, Own) = (number, own);
        Renew(revision, tree, WindowReader.Window(tree, IsOwn), bytes, now);
    }

    public uint Number { get; }
    /// <summary>Who takes the presses of a window the client made itself; null for a server's, whose presses go to the server.</summary>
    internal OwnPress Own { get; }
    /// <summary>The client's own window: no server knows its number, and nothing in it is marked as a server's word.</summary>
    public bool IsOwn => Own != null;
    public uint Revision { get; private set; }
    public WindowDescription Now { get; private set; }
    /// <summary>Counts what changes the picture: a server's change, a press that went out or came back, a line, an entered value.</summary>
    public int Version { get; private set; }
    /// <summary>A change did not fit: the window stays as it is until the server sends it whole.</summary>
    public bool Stale { get; internal set; }
    /// <summary>It could take a password or a PIN, now or at some time since it opened: what the client says about that does not go away
    /// under a player who has begun to enter one.</summary>
    public bool CouldTakeAPin { get; private set; }
    /// <summary>The menu entry it was asked for by, or null.</summary>
    public string Entry { get; internal set; }
    public ServerQuestion Question { get; private set; }
    public ServerLine Line { get; private set; }
    double lineUntil;

    /// <summary>The place of the tab on the screen.</summary>
    public int Tab => Math.Max(0, tab == null ? Now.FirstTab : Now.Tabs.ToList().FindIndex(t => t.Id == tab));

    public void ShowTab(int index)
    {
        if (index < 0 || index >= Now.Tabs.Count || index == Tab) return;
        tab = Now.Tabs[index].Id;
        Version++;
    }

    internal void Renew(uint revision, JsonObject from, WindowDescription read, int bytes, double now)
    {
        (tree, Now, Revision, arrived, size, Stale) = (from, read, revision, now, bytes, false);
        arrivals.Clear();
        Settle();
    }

    /// <summary>Forgets what the player entered: the window shows its own values again.</summary>
    internal void Afresh()
    {
        numbers.Clear();
        choices.Clear();
        Version++;
    }

    /// <summary>Makes a change of the server; throws InvalidDataException when it does not fit, and the window is stale then.</summary>
    internal void Change(uint revision, byte[] json, double now)
    {
        if (Stale || revision != Revision + 1) { Stale = true; throw WindowReader.Bad("a change of another revision"); }
        Stale = true;       // until the changed window has read
        var change = WindowReader.Tree(json);
        var came = new List<string>();
        Now = WindowReader.Guarded(() =>
        {
            WindowChange.Make(tree, change, came);
            // fields the page does not name are kept, so the tree is measured when the changes could have brought it over the limit
            if ((size += json.Length) > Net.Packets.ServerWindowMessage.MaxBody)
                if ((size = WindowChange.Size(tree)) > Net.Packets.ServerWindowMessage.MaxBody) throw WindowReader.Bad("more bytes than one may have");
            var next = WindowReader.Window(tree);
            return next.Lacks == null ? next : throw WindowReader.Bad("a need that came later");
        });
        Revision = revision;
        Stale = false;
        foreach (string address in came)
        {
            if (address.StartsWith(WindowChange.ValueMark))
            {
                numbers.Remove(address[1..]);
                choices.Remove(address[1..]);
                continue;
            }
            if (!address.Contains('/'))
                foreach (string row in arrivals.Keys.Where(k => k.StartsWith(address + "/", StringComparison.Ordinal)).ToArray()) arrivals.Remove(row);
            arrivals[address] = now;
        }
        Settle();
    }

    // what the player did stays, unless what it belongs to is gone
    void Settle()
    {
        CouldTakeAPin |= Now.CouldTakeAPin;
        if (Question?.StandsIn(Now) == false) Question = null;
        foreach (string id in numbers.Keys.Where(id => !Now.Entries.Any(e => e is ServerPart.Number && e.Id == id)).ToArray()) numbers.Remove(id);
        foreach (string id in choices.Keys.Where(id => !Now.Entries.Any(e => e is ServerPart.Choice && e.Id == id)).ToArray()) choices.Remove(id);
        if (tab != null && !Now.Tabs.Any(t => t.Id == tab)) tab = null;
        Version++;
    }

    /// <summary>The seconds left of a countdown: of a part, or of a list's row.</summary>
    public double Left(string part, string row, long seconds, double now)
    {
        double from = arrived;
        if (part != null && (row != null && arrivals.TryGetValue(part + "/" + row, out double at) || arrivals.TryGetValue(part, out at))) from = at;
        return Math.Max(0, seconds - (now - from));
    }

    public int ValueOf(ServerPart.Number part) => part.Near(numbers.TryGetValue(part.Id, out int own) ? own : part.Value);

    public int ValueOf(ServerPart.Choice part)
    {
        if (choices.TryGetValue(part.Id, out string own))
            for (int i = 0; i < part.Options.Count; i++)
                if (part.Options[i].Id == own) return i;
        return part.Value;
    }

    /// <summary>Whether a choice that stands beside another has nothing to say, with what is chosen there.</summary>
    public static bool Rests(ServerPart.Choice part, int before) => part.RestsAt >= 0 && part.RestsAt == before;

    /// <summary>Whether the window has a number or a choice with this id.</summary>
    public bool Has(string part)
    {
        for (int i = 0; i < Now.Entries.Count; i++)
            if (Now.Entries[i].Id == part) return true;
        return false;
    }

    /// <summary>The player enters a number or chooses an option by its place; nothing is sent before a press.</summary>
    public void Enter(string part, long value)
    {
        switch (Now.Entries.FirstOrDefault(e => e.Id == part))
        {
            case ServerPart.Number n when n.Near(value) != ValueOf(n): numbers[part] = n.Near(value); break;
            case ServerPart.Choice c when value >= 0 && value < c.Options.Count && value != ValueOf(c): choices[part] = c.Options[(int) value].Id; break;
            default: return;
        }
        Version++;
    }

    /// <summary>The value of every number and choice, as a press carries them.</summary>
    internal (string Part, int Value)[] Values() =>
        Now.Entries.Select(e => (e.Id, e is ServerPart.Number n ? ValueOf(n) : ValueOf((ServerPart.Choice) e))).ToArray();

    /// <summary>A press of this button is out and has no answer yet.</summary>
    public bool IsOut(string part, string row, string button) => presses.ContainsKey((part, row, button));

    /// <summary>The button can be pressed now.</summary>
    public bool Takes(string part, string row, ServerButton button) => button.On && !IsOut(part, row, button.Id);

    internal void Ask(string part, string row, ServerButton button)
    {
        int? amount = button.Cost?.Times is { } times && Now.Entries.FirstOrDefault(e => e.Id == times) is ServerPart.Number n ? ValueOf(n) : null;
        Question = new(part, row, button, Revision, amount, Values(), Now.Row(part, row));
        Version++;
    }

    internal ServerQuestion TakeQuestion()
    {
        var asked = Question;
        if (asked == null) return null;
        Question = null;
        Version++;
        return asked;
    }

    internal void Out(string part, string row, string button, uint act, double until)
    {
        presses[(part, row, button)] = (act, until);
        Version++;
    }

    /// <summary>Takes the answer to a press; false when none with this number is out.</summary>
    internal bool Answered(uint act)
    {
        foreach (var (key, press) in presses)
            if (press.Act == act)
            {
                presses.Remove(key);
                Version++;
                return true;
            }
        return false;
    }

    internal void Say(ServerLine line, double until)
    {
        (Line, lineUntil) = (line, until);
        Version++;
    }

    internal void Tick(double now)
    {
        if (Line != null && now >= lineUntil)
        {
            Line = null;
            Version++;
        }
        if (presses.Count == 0) return;
        foreach (var (key, press) in presses)
            if (now >= press.Until)
            {
                presses.Remove(key);        // allowed while a dictionary is walked
                Version++;
            }
    }
}

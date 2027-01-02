using System.Text;

namespace Ms2.Ui.ServerWindows;

/// <summary>What the texts of a description take from the client (docs/server-windows.md, "Texts and pictures"). Every answer may be
/// null: the client does not have it.</summary>
public interface IServerWindowNames
{
    /// <summary>A text of the game's string tables with its arguments in.</summary>
    string Key(string key, IReadOnlyList<string> args);
    string Item(int id);
    string Npc(int id);
    string Map(int id);
    /// <summary>A player's name as this player may see it: streamer mode puts a label in its place.</summary>
    string Player(string name);
    string Number(long value);
    /// <summary>A text of the server's data pack.</summary>
    string Pack(string key);
}

/// <summary>A text of a description, not yet in the player's language.</summary>
public abstract record ServerText
{
    public sealed record Plain(string Value) : ServerText;
    public sealed record Key(string Name, IReadOnlyList<ServerText> Args) : ServerText;
    public sealed record Item(int Id) : ServerText;
    public sealed record Npc(int Id) : ServerText;
    public sealed record Map(int Id) : ServerText;
    public sealed record Player(string Name) : ServerText;
    public sealed record Number(long Value) : ServerText;
    public sealed record Pack(string Name, string Fallback) : ServerText;

    /// <summary>Both say the same. Two readings of one text are not equal as records: each has its own list of arguments.</summary>
    public static bool Same(ServerText a, ServerText b) => a is Key x && b is Key y
        ? x.Name == y.Name && x.Args.Count == y.Args.Count && x.Args.Zip(y.Args).All(t => Same(t.First, t.Second)) : Equals(a, b);

    /// <summary>The text as the player reads it, at most <paramref name="most"/> characters: a text of the game or a pack may be longer
    /// than one a server can send.</summary>
    public string In(IServerWindowNames names, int most = WindowLimits.LongText) => WindowLimits.Cut(this switch
    {
        Plain p => p.Value,
        Key k => names.Key(k.Name, k.Args.Select(a => a.In(names)).ToArray()) ?? k.Name,
        Item i => names.Item(i.Id) ?? i.Id.ToString(),
        Npc n => names.Npc(n.Id) ?? n.Id.ToString(),
        Map m => names.Map(m.Id) ?? m.Id.ToString(),
        Player p => names.Player(p.Name) ?? p.Name,
        Number n => names.Number(n.Value) ?? n.Value.ToString(),
        Pack p => names.Pack(p.Name) is { Length: > 0 } own ? own : p.Fallback,
        _ => "",
    }, most);

    /// <summary>The same for a place of one line: a line break is a space there.</summary>
    public string Line(IServerWindowNames names, int most = WindowLimits.LongText) => In(names, most).Replace("\r", "").Replace('\n', ' ');
}

/// <summary>The signs a server can name.</summary>
public enum ServerSign : byte { None, Quest, Done, Gift, Mesos, Merets, Star, Lock, Clock }

/// <summary>A picture of a description: exactly one of the four is set, or none when this client does not know what it names (its place
/// stays empty).</summary>
public sealed record ServerPicture(int Item = 0, int Npc = 0, ServerSign Sign = ServerSign.None, string Pack = null);

public readonly record struct ServerItem(int Id, int Rank, int Count);

public enum ServerCostKind : byte { Mesos, Merets, Item }

/// <summary>What a server says a button costs. With <paramref name="Times"/>, a number part of the window, <paramref name="Each"/> is
/// the price of one.</summary>
public sealed record ServerCost(ServerCostKind Kind, int Item, long Each, string Times);

public sealed record ServerButton(string Id, ServerText Text, bool On, ServerText Why, ServerText Ask, ServerCost Cost)
{
    /// <summary>A yes or no comes before the press.</summary>
    public bool Asks => Ask != null || Cost != null;
}

/// <summary>One part of a window. <c>Id</c> is null for a part nothing refers to.</summary>
public abstract record ServerPart(string Id)
{
    public enum TextStyle : byte { Normal, Heading, Small }

    /// <summary>Its buttons, each with its row, which is empty outside a list.</summary>
    public virtual IEnumerable<(string Row, ServerButton Button)> Pressable => [];

    public sealed record Words(string Id, ServerText Text, TextStyle Style) : ServerPart(Id);
    public sealed record Image(string Id, ServerPicture Picture, ServerText Text) : ServerPart(Id);
    public sealed record Items(string Id, IReadOnlyList<ServerItem> Cells) : ServerPart(Id);
    public sealed record Bar(string Id, ServerText Text, long Value, long Of) : ServerPart(Id);
    public sealed record Countdown(string Id, ServerText Text, ServerText Over, long Seconds) : ServerPart(Id);
    public sealed record Buttons(string Id, IReadOnlyList<ServerButton> Each) : ServerPart(Id)
    {
        public override IEnumerable<(string Row, ServerButton Button)> Pressable => Each.Select(b => ("", b));
    }
    public sealed record List(string Id, IReadOnlyList<ServerRow> Rows, ServerText Empty) : ServerPart(Id)
    {
        public override IEnumerable<(string Row, ServerButton Button)> Pressable => Rows.Where(r => r.Button != null).Select(r => (r.Id, r.Button));
    }
    public sealed record Table(string Id, IReadOnlyList<ServerColumn> Columns, IReadOnlyList<ServerTableRow> Rows, ServerText Empty) : ServerPart(Id);
    public sealed record Choice(string Id, ServerText Text, IReadOnlyList<(string Id, ServerText Text)> Options, int Value) : ServerPart(Id)
    {
        /// <summary>In a window of the client's own: it stands right of the choice before it, in one line with it.</summary>
        public bool Beside { get; init; }
        /// <summary>The option of that choice with which this one has nothing to say, or -1: it is off then and shows <see cref="Rest"/>.</summary>
        public int RestsAt { get; init; } = -1;
        public string Rest { get; init; } = "";
    }
    public sealed record Number(string Id, ServerText Text, int Min, int Max, int Step, int Value) : ServerPart(Id)
    {
        /// <summary>The nearest number the part allows: whole steps from the smallest one.</summary>
        public int Near(long value)
        {
            value = Math.Clamp(value, Min, Max);
            return (int) (Min + (value - Min) / Step * Step);
        }
    }
}

/// <summary>A row of a list. <c>Of</c> 0 has no bar, <c>Seconds</c> below 0 no countdown.</summary>
public sealed record ServerRow(string Id, ServerPicture Picture, ServerText Title, ServerText Text, IReadOnlyList<ServerItem> Items,
    long Value, long Of, long Seconds, ServerButton Button, bool Mark)
{
    /// <summary>The other row says the same of what it is: its title, text, picture and items. Its numbers and its button are not looked at.</summary>
    public bool SaysWhat(ServerRow other) => ServerText.Same(Title, other.Title) && ServerText.Same(Text, other.Text) && Picture == other.Picture
        && (Items ?? []).SequenceEqual(other.Items ?? []);
}

public sealed record ServerColumn(ServerText Title, bool Right, int Wide);
public sealed record ServerTableRow(string Id, IReadOnlyList<ServerText> Cells, bool Mark);
public sealed record ServerTab(string Id, ServerText Title, IReadOnlyList<ServerPart> Parts);

/// <summary>A window as a server describes it, checked against the page's rules and limits.</summary>
/// <param name="FirstTab">The place of the tab shown first.</param>
/// <param name="Entries">Every number and choice of the window, in its order: what a press carries.</param>
/// <param name="Unknown">A kind of part this client does not draw was left out.</param>
/// <param name="Lacks">A part the window needs and this client does not draw: it must not open.</param>
public sealed record WindowDescription(ServerText Title, IReadOnlyList<ServerPart> Parts, IReadOnlyList<ServerTab> Tabs, int FirstTab,
    IReadOnlyList<ServerButton> Foot, IReadOnlyList<ServerPart> Entries, bool Unknown, string Lacks)
{
    /// <summary>The name the foot's buttons go by in a press and in a change.</summary>
    public const string FootName = "foot";
    /// <summary>The name of the window's own fields in a change.</summary>
    public const string WindowName = "window";

    /// <summary>The kinds of part this client draws: what it says in its hello.</summary>
    public static readonly IReadOnlyList<string> Kinds =
        ["text", "picture", "items", "bar", "countdown", "buttons", "list", "table", "choice", "number"];

    /// <summary>So many things to press could be the keys of a number pad.</summary>
    public const int PadKeys = 10;

    /// <summary>A password or a PIN could be entered in it: it has a number, or as many things to press as a number pad has. The buttons of
    /// every tab count, also those that are off, and each answer of a choice.</summary>
    public bool CouldTakeAPin => Entries.Any(e => e is ServerPart.Number)
        || Foot.Count + All.Sum(p => p is ServerPart.Choice c ? c.Options.Count : p.Pressable.Count()) >= PadKeys;

    public IEnumerable<ServerPart> All => Tabs.Aggregate((IEnumerable<ServerPart>) Parts, (all, tab) => all.Concat(tab.Parts));

    /// <summary>The row of a list, or null.</summary>
    public ServerRow Row(string part, string row) => row.Length == 0 ? null : (All.FirstOrDefault(p => p.Id == part) as ServerPart.List)?.Rows.FirstOrDefault(r => r.Id == row);

    /// <summary>The button of a press, or null: <paramref name="row"/> is empty outside a list.</summary>
    public ServerButton Button(string part, string row, string button)
    {
        if (part == FootName) return row.Length == 0 ? Foot.FirstOrDefault(b => b.Id == button) : null;
        return All.FirstOrDefault(p => p.Id == part)?.Pressable.FirstOrDefault(p => p.Row == row && p.Button.Id == button).Button;
    }
}

/// <summary>The limits of the page (docs/server-windows.md, "What the client holds the server to").</summary>
public static class WindowLimits
{
    public const int Depth = 16, PartsEach = 40, Tabs = 6, Foot = 3, ButtonsEach = 3, ItemsEach = 8, Columns = 5, Rows = 200, Options = 20, OwnOptions = 40,
        MenuEntries = 8, NumbersAndChoices = 20, Args = 8, ShortText = 40, LongText = 500, Id = 40, Key = 64, PackPath = 200, Marks = 4;
    /// <summary>The largest number of a description: the largest one every JSON writer keeps exactly.</summary>
    public const long Most = 9007199254740991;

    /// <summary>At most <paramref name="most"/> characters of a text; the last one is a "…" when some went. Never half of a pair.</summary>
    public static string Cut(string text, int most)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (text.Length <= most || Length(text) <= most) return text;
        var cut = new StringBuilder(most * 2);
        int left = most - 1;
        foreach (var rune in text.EnumerateRunes())
        {
            if (left-- == 0) break;
            cut.Append(rune);
        }
        return cut.Append('…').ToString();
    }

    /// <summary>The characters of a text, a pair as one.</summary>
    public static int Length(string text)
    {
        int n = 0;
        foreach (var _ in text.EnumerateRunes()) n++;
        return n;
    }
}

namespace Ms2.Ui.Hud;

/// <summary>One room of a picker's list: its id, its line, whether it can be entered now, and the words of its tooltip (null for none).</summary>
/// <param name="Front">What does not fit loses its front, not its end: a site's name.</param>
public readonly record struct RoomPickRow(uint Id, string Text, bool Open, string Tip = null, bool Front = false);

/// <summary>
/// What a picker of dungeon rooms shows: the rooms with their ticks and either the groups to choose from
/// (UIDungeonSearchSettingDialog) or the "recommended" button (UIDungeonSearchSelectDialog). The list of web sites
/// (<see cref="WebSitesController"/>) is shown the same way, with a button of its own words.
/// </summary>
public sealed class RoomPickModel : PlainModel
{
    static readonly Func<uint, bool> none = static _ => false;

    /// <summary>The key of the title and, for the picker with groups, of the words beside them.</summary>
    public string Title { get; private set; } = "";
    public string Note { get; private set; } = "";
    /// <summary>The groups' names; none for the picker with the "recommended" button.</summary>
    public IReadOnlyList<string> Groups { get; private set; } = Array.Empty<string>();
    public bool HasGroups => Groups.Count > 0;
    public int Group { get; private set; }
    /// <summary>The "recommended" button is chosen: every room counts.</summary>
    public bool All { get; private set; }
    public const string Recommended = "$s_dungeonSearchSelect_radio_recommend";
    /// <summary>What the "recommended" button says.</summary>
    public string AllText { get; private set; } = Recommended;
    public IReadOnlyList<RoomPickRow> Rows { get; private set; } = Array.Empty<RoomPickRow>();

    /// <summary>What the controller hears.</summary>
    public Func<uint, bool> Ticked = none;
    public Action<int> TickAsked = static _ => { }, GroupAsked = static _ => { };
    public Action AllAsked = static () => { }, OkAsked = static () => { };

    public bool IsTicked(int row) => row >= 0 && row < Rows.Count && Ticked(Rows[row].Id);

    public void SetTitle(string title, string note = "")
    {
        if (Title == title && Note == note) return;
        (Title, Note) = (title, note);
        Changed(PlainDirty.Content);
    }

    public void SetGroups(IReadOnlyList<string> names, int group)
    {
        (Groups, Group) = (names, group);
        Changed(PlainDirty.Content | PlainDirty.Look);
    }

    public void SetAllText(string text)
    {
        if (AllText == text) return;
        AllText = text;
        Changed(PlainDirty.All);
    }

    public void SetAll(bool all)
    {
        if (All == all) return;
        All = all;
        Changed(PlainDirty.Look);
    }

    public void SetRows(IReadOnlyList<RoomPickRow> rows)
    {
        Rows = rows;
        Changed(PlainDirty.Rows | PlainDirty.Look);
    }

    /// <summary>A tick or a room's colour is another one now.</summary>
    public void Look() => Changed(PlainDirty.Look);
}

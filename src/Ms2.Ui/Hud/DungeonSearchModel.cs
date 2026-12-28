namespace Ms2.Ui.Hud;

/// <summary>One of the search window's two pages.</summary>
/// <param name="Enabled">Whether the player may look for a dungeon: free, or a party's leader.</param>
/// <param name="Waits">A search or its end is asked for and not answered yet.</param>
public readonly record struct SearchPage(string Title, bool Searching, bool Enabled, bool Waits);

/// <summary>What the dungeon search shows: the two pages, which buttons of the other contents there are, and the weekly rewards.</summary>
public sealed class DungeonSearchModel : PlainModel
{
    public const int Pages = 2, Subs = 12;
    readonly SearchPage[] pages = new SearchPage[Pages];
    readonly bool[] subs = new bool[Subs];
    public readonly PopupRewardModel Reward = new();
    /// <summary>Whether the version shows the weekly rewards here.</summary>
    public bool RewardShown { get; private set; } = true;
    /// <summary>The presses. A page is 0 or 1.</summary>
    public Action<int> Find = static _ => { }, Setting = static _ => { }, Sub = static _ => { };
    public Action Cancel = static () => { };

    public DungeonSearchModel()
    {
        subs[2] = subs[3] = true;   // the dungeon list and the party search belong to no feature
        Reward.Changed = what => Changed(what);
    }

    public SearchPage PageOf(int page) => pages[page];
    public bool HasSub(int i) => subs[i];

    public void SetPage(int page, in SearchPage to)
    {
        if (pages[page] == to) return;
        pages[page] = to;
        Changed(PlainDirty.Content);
    }

    public void SetSub(int i, bool shown)
    {
        if (subs[i] == shown) return;
        subs[i] = shown;
        Changed(PlainDirty.Content | PlainDirty.Rows);
    }

    public void SetRewardShown(bool shown)
    {
        if (RewardShown == shown) return;
        RewardShown = shown;
        Changed(PlainDirty.Content | PlainDirty.Rows);
    }
}

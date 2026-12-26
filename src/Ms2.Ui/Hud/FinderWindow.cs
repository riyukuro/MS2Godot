using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>A room of the dungeon finder's list.</summary>
public sealed record FinderRoom(uint Id, string Banner, string Title);

/// <summary>A heading of the list with its rooms: the recommended ones, or a group of the shown tab.</summary>
public sealed record FinderGroup(bool Recommended, string Name, uint GroupType, bool HasLobby, IReadOnlyList<FinderRoom> Rooms)
{
    /// <summary>The rows its tiles stand in. The recommended rooms are one block.</summary>
    public int TileRows => Recommended ? 1 : (Rooms.Count + FinderLayout.Columns - 1) / FinderLayout.Columns;
}

/// <summary>What the weekly reward's box shows. Texts that were not set stay as they were, as in the movie.</summary>
public sealed record FinderReward(string Weekly = "", string Daily = "", string Count = "", string Meso = "", string Exp = "", string Binding = "", bool Complete = false);

/// <summary>What the dungeon finder shows, for the desktop window and the phone's page.</summary>
public sealed class FinderModel : PlainModel
{
    public const int LevelTab = 0, EventTab = 1;

    public int Tab { get; private set; }
    /// <summary>The level button in use.</summary>
    public int Level { get; private set; }
    /// <summary>The lowest level of every level button.</summary>
    public IReadOnlyList<int> Levels { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<FinderGroup> Groups { get; private set; } = Array.Empty<FinderGroup>();
    public FinderReward Reward { get; private set; } = new();
    /// <summary>A search for a party is on.</summary>
    public bool Matching { get; private set; }
    public bool FindEnabled { get; private set; } = true;
    public bool SearchEnabled { get; private set; } = true;
    /// <summary>The start or the end of a search was asked for and the answer is not there yet.</summary>
    public bool MatchWaits { get; private set; }
    /// <summary>A lobby was asked for and nothing came back yet.</summary>
    public bool LobbyWaits { get; private set; }

    public Action<int> AskTab = static _ => { }, AskLevel = static _ => { }, AskLobby = static _ => { };
    public Action<uint> OpenRoom = static _ => { };
    public Action Bookmarks = static () => { }, Search = static () => { }, Match = static () => { }, CancelMatch = static () => { },
        Setting = static () => { }, Detail = static () => { };

    public void SetList(int tab, int level, IReadOnlyList<int> levels, IReadOnlyList<FinderGroup> groups)
    {
        (Tab, Level, Levels, Groups) = (tab, level, levels, groups);
        Changed(PlainDirty.Rows | PlainDirty.Content);
    }

    public void SetReward(FinderReward reward)
    {
        if (reward == Reward) return;
        Reward = reward;
        Changed(PlainDirty.Values);
    }

    public void SetFind(bool matching, bool find, bool search, bool matchWaits, bool lobbyWaits)
    {
        if ((matching, find, search, matchWaits, lobbyWaits) == (Matching, FindEnabled, SearchEnabled, MatchWaits, LobbyWaits)) return;
        (Matching, FindEnabled, SearchEnabled, MatchWaits, LobbyWaits) = (matching, find, search, matchWaits, lobbyWaits);
        Changed(PlainDirty.Look);
    }
}

public enum FinderTile { Big, Small, Medium }

/// <summary>Where the headings and tiles of the finder's list stand. A step of the scroll bar takes one whole row of tiles away from the
/// topmost heading that still has one; the headings themselves stay, one below the other.</summary>
public sealed class FinderLayout
{
    public const int Columns = 3;
    public const double Head = 45, Gap = 1, RecommendedHeight = 191, RowHeight = 165;
    const int BigTiles = 2;

    public readonly record struct Header(int Group, double Y);
    public readonly record struct Tile(int Index, int Group, FinderTile Kind, ChatRect Box);

    public readonly List<Header> Headers = new();
    public readonly List<Tile> Tiles = new();
    /// <summary>The last step of the scroll bar.</summary>
    public int Last { get; private set; }

    /// <summary>The place of a room's tile inside its group, and its look.</summary>
    static (FinderTile Kind, ChatRect Box) Place(FinderGroup g, int i)
    {
        if (!g.Recommended) return (FinderTile.Medium, new ChatRect(10 + 438 * (i % Columns), Head + RowHeight * (i / Columns), 430, 160));
        return i < BigTiles ? (FinderTile.Big, new ChatRect(10 + 512 * i, Head, 500, 186))
            : (FinderTile.Small, new ChatRect(10 + 1024, Head + 96 * (i - BigTiles), 280, 90));
    }

    /// <summary>The rows of a group that are gone after <paramref name="step"/> steps.</summary>
    static int Hidden(FinderGroup g, ref int step) { int h = Math.Min(g.TileRows, step); step -= h; return h; }

    static double HeightOf(FinderGroup g, int hidden) =>
        hidden >= g.TileRows ? Head : Head + (g.Recommended ? RecommendedHeight : RowHeight * (g.TileRows - hidden)) + Gap;

    static double End(IReadOnlyList<FinderGroup> groups, int step)
    {
        double y = 0;
        foreach (var g in groups) y += HeightOf(g, Hidden(g, ref step));
        return y - Gap;
    }

    /// <summary>The number of steps after which the rest fits.</summary>
    public void Measure(IReadOnlyList<FinderGroup> groups, double view)
    {
        int rows = 0;
        foreach (var g in groups) rows += g.TileRows;
        for (Last = 0; Last < rows && End(groups, Last) > view; Last++) { }
    }

    public void Lay(IReadOnlyList<FinderGroup> groups, int step, double x, double top, double view)
    {
        Headers.Clear();
        Tiles.Clear();
        double y = 0;
        int index = 0;
        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            int hidden = Hidden(group, ref step);
            if (y < view) Headers.Add(new(g, top + y));
            for (int i = 0; i < group.Rooms.Count; i++)
            {
                var (kind, box) = Place(group, i);
                int row = group.Recommended ? 0 : i / Columns;
                double at = y + box.Y - (group.Recommended ? 0 : hidden * RowHeight);
                if (row < hidden || at >= view) continue;
                Tiles.Add(new(index + i, g, kind, box with { X = x + box.X, Y = top + at }));
            }
            index += group.Rooms.Count;
            y += HeightOf(group, hidden);
        }
    }
}

public enum FinderPart
{
    None, Panel, Bar, Close, ScrollUp, ScrollDown, ScrollThumb, ScrollTrack, LevelTab, EventTab, Level, Bookmark, Search, Match, CancelMatch, Setting,
    Detail, Info, Slot, Lobby, Tile,
}

/// <summary>The dungeon finder on the desktop: hits, presses and the scroll bar.</summary>
public sealed class FinderWindow : PlainWindow<FinderModel>
{
    public const double Width = 1375.1, Height = 1035.9, ListX = 11;
    /// <summary>The picture beside the title stands out above the window, which the movie counts for its place.</summary>
    public const double SignHeight = 9;
    const double BarX = 1337, BarWidth = 24, BarArrow = 25;

    static readonly ChatRect CloseBox = new(1336, 16, 26, 27), LevelTabBox = new(11, 177, 288, 52), EventTabBox = new(299, 177, 273, 46),
        BookmarkBox = new(1261, 187, 100, 31), SearchBox = new(133, 88, 244, 70), MatchBox = new(377, 88, 243, 70), SettingBox = new(620, 88, 70, 72),
        DetailBox = new(1331, 76, 20.8, 21.6), InfoBox = new(904, 77, 22, 22), SlotPlace = new(1116, 90, 60, 60);

    public readonly FinderLayout Layout = new();
    readonly List<object> rooms = new();
    int lit;

    /// <summary>Whether the reward box has its info sign: the global version's file makes it too small to see.</summary>
    public readonly bool HasInfo;

    public FinderWindow(FinderModel model = null, bool info = true) : base(model, new ListScroll())
    {
        HasInfo = info;
        Model.Above = SignHeight;
        LayOut(true);
        lit = FirstMedium();
    }

    /// <summary>The first tile under the recommended ones: the movie has it selected in a new list.</summary>
    int FirstMedium()
    {
        int index = 0;
        foreach (var g in Model.Groups)
        {
            if (!g.Recommended && g.Rooms.Count > 0) return index;
            index += g.Rooms.Count;
        }
        return -1;
    }

    /// <summary>The recommended tiles have no chosen look; a press on one leaves the mark where it is.</summary>
    bool Recommended(int index)
    {
        foreach (var g in Model.Groups)
        {
            if (index < g.Rooms.Count) return g.Recommended;
            index -= g.Rooms.Count;
        }
        return false;
    }

    public bool LevelTab => Model.Tab == FinderModel.LevelTab;
    public double ListTop => LevelTab ? 412 : 230;
    public double ListView => LevelTab ? 608 : 793;
    /// <summary>The room the tile with this number shows, null outside the list.</summary>
    public FinderRoom RoomOf(int index) => index >= 0 && index < rooms.Count ? (FinderRoom)rooms[index] : null;
    public static ChatRect LevelBox(int i) => new(234.5 + 233 * i, 268, 208, 141);
    public static ChatRect LobbyBox(double headerY) => new(ListX + 1245, headerY + 4, 70, 31);

    public override (double Width, double Height) Extent => (Width, Height);
    public override (double Width, double Height) BarExtent => (1375, 55);

    void LayOut(bool fromTop)
    {
        rooms.Clear();
        foreach (var g in Model.Groups) rooms.AddRange(g.Rooms);
        Layout.Measure(Model.Groups, ListView);
        double track = LevelTab ? 557 : 741;
        // A press beside the thumb goes one row on, and the thumb is always half the track.
        Scroll.Place(BarX, LevelTab ? 413 : 232, BarWidth, BarArrow, track);
        (Scroll.MinThumb, Scroll.MaxThumb) = (track / 2, track / 2);
        Scroll.SetRows(Layout.Last + 1, 1);
        if (fromTop) Scroll.MoveTo(0);
        Layout.Lay(Model.Groups, Scroll.First, ListX, ListTop, ListView);
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Rows) != 0) { LayOut(true); lit = FirstMedium(); }
        if ((what & (PlainDirty.Rows | PlainDirty.Values)) != 0) HoverAgain();
    }

    protected override void ScrollMoved() => Layout.Lay(Model.Groups, Scroll.First, ListX, ListTop, ListView);

    protected override bool OnRows(double x, double y) => x >= ListX && x < Width - 10 && y >= ListTop && y < ListTop + ListView;
    protected override double RowStep => FinderLayout.RowHeight;

    static PlainHit At(FinderPart part, int index = 0) => new((int)part, index);

    public override PlainHit HitTest(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return default;
        if (CloseBox.Has(x, y)) return At(FinderPart.Close);
        if (y < BarExtent.Height) return At(FinderPart.Bar);
        if (LevelTabBox.Has(x, y)) return At(FinderPart.LevelTab);
        if (EventTabBox.Has(x, y)) return At(FinderPart.EventTab);
        if (BookmarkBox.Has(x, y)) return At(FinderPart.Bookmark);
        if (SearchBox.Has(x, y)) return At(FinderPart.Search);
        if (MatchBox.Has(x, y)) return At(MatchPart);
        if (SettingBox.Has(x, y)) return At(FinderPart.Setting);
        if (DetailBox.Has(x, y)) return At(FinderPart.Detail);
        if (HasInfo && InfoBox.Has(x, y)) return At(FinderPart.Info);
        if (SlotPlace.Has(x, y)) return At(FinderPart.Slot);
        if (LevelTab)
            for (int i = 0; i < Model.Levels.Count; i++) if (LevelBox(i).Has(x, y)) return At(FinderPart.Level, i);
        if (BarPartAt(x, y) is var bar && bar != 0) return new(bar, 0);
        if (y < ListTop || y >= ListTop + ListView) return At(FinderPart.Panel);
        foreach (var t in Layout.Tiles) if (t.Box.Has(x, y)) return At(FinderPart.Tile, t.Index);
        foreach (var h in Layout.Headers) if (Model.Groups[h.Group].HasLobby && LobbyBox(h.Y).Has(x, y)) return At(FinderPart.Lobby, h.Group);
        return At(FinderPart.Panel);
    }

    /// <summary>One place, two buttons: the search is started or given up.</summary>
    public FinderPart MatchPart => Model.Matching ? FinderPart.CancelMatch : FinderPart.Match;

    protected override bool TakesOwn(PlainHit hit) => (FinderPart)hit.Part switch
    {
        FinderPart.Search => Model.SearchEnabled,
        FinderPart.Match or FinderPart.CancelMatch => hit.Part == (int)MatchPart && Model.FindEnabled && !Model.MatchWaits,
        FinderPart.Setting => Model.FindEnabled,
        FinderPart.Level => LevelTab && hit.Index < Model.Levels.Count,
        FinderPart.Slot => Model.Reward.Binding.Length > 0,
        FinderPart.Lobby => hit.Index < Model.Groups.Count && Model.Groups[hit.Index].HasLobby && !Model.LobbyWaits,
        FinderPart.Tile => RoomOf(hit.Index) != null,
        _ => true,
    };

    protected override bool Chosen(PlainHit hit) => (FinderPart)hit.Part switch
    {
        FinderPart.LevelTab => LevelTab,
        FinderPart.EventTab => !LevelTab,
        FinderPart.Level => hit.Index == Model.Level,
        FinderPart.Tile => hit.Index == lit,
        _ => false,
    };

    /// <summary>What a press is for: it does nothing when another room or group stands there on the release.</summary>
    protected override object For(PlainHit hit) => (FinderPart)hit.Part switch
    {
        FinderPart.Tile => RoomOf(hit.Index),
        FinderPart.Lobby => hit.Index < Model.Groups.Count ? Model.Groups[hit.Index] : null,
        _ => null,
    };

    protected override void Click(PlainHit hit)
    {
        switch ((FinderPart)hit.Part)
        {
            case FinderPart.LevelTab: if (!LevelTab) Model.AskTab(FinderModel.LevelTab); break;
            case FinderPart.EventTab: if (LevelTab) Model.AskTab(FinderModel.EventTab); break;
            case FinderPart.Level: if (hit.Index != Model.Level) Model.AskLevel(hit.Index); break;
            case FinderPart.Bookmark: Model.Bookmarks(); break;
            case FinderPart.Search: Model.Search(); break;
            case FinderPart.Match: Model.Match(); break;
            case FinderPart.CancelMatch: Model.CancelMatch(); break;
            case FinderPart.Setting: Model.Setting(); break;
            case FinderPart.Detail: Model.Detail(); break;
            case FinderPart.Lobby: Model.AskLobby((int)Model.Groups[hit.Index].GroupType); break;
            case FinderPart.Tile: if (!Recommended(hit.Index)) { lit = hit.Index; Mark(PlainDirty.Look); } Model.OpenRoom(RoomOf(hit.Index).Id); break;
        }
    }

    public static ChatRect SlotBox => SlotPlace;
    public override string SlotOf(PlainHit hit) => hit.Part == (int)FinderPart.Slot && Model.Reward.Binding.Length > 0 ? Model.Reward.Binding : null;

    static readonly PressSounds PartSounds = PressSounds.Of((FinderPart.None, "no part"), (FinderPart.Panel, "the window's picture"),
        (FinderPart.Bar, "the window follows the mouse"), (FinderPart.ScrollUp, "scroll bar"), (FinderPart.ScrollDown, "scroll bar"),
        (FinderPart.ScrollThumb, "scroll bar"), (FinderPart.ScrollTrack, "scroll bar"), (FinderPart.Slot, "shows its item only"));
    public override PressSounds Sounds => PartSounds;

    public override void PadPlaces(PadParts into)
    {
        into.Begin(Scroll.First > 0, Scroll.First < Scroll.Last);
        void Add(FinderPart part, ChatRect b, int index = 0) => into.Add(part, index, b.X, b.Y, b.W, b.H);
        Add(FinderPart.Close, CloseBox);
        Add(FinderPart.Search, SearchBox);
        Add(MatchPart, MatchBox);
        Add(FinderPart.Setting, SettingBox);
        if (Model.Reward.Binding.Length > 0) Add(FinderPart.Slot, SlotPlace);
        Add(FinderPart.Detail, DetailBox);
        Add(FinderPart.LevelTab, LevelTabBox);
        Add(FinderPart.EventTab, EventTabBox);
        Add(FinderPart.Bookmark, BookmarkBox);
        if (LevelTab) for (int i = 0; i < Model.Levels.Count; i++) Add(FinderPart.Level, LevelBox(i), i);
        foreach (var h in Layout.Headers) if (Model.Groups[h.Group].HasLobby) Add(FinderPart.Lobby, LobbyBox(h.Y), h.Group);
        foreach (var t in Layout.Tiles) Add(FinderPart.Tile, t.Box with { H = Math.Min(t.Box.H, ListTop + ListView - t.Box.Y) }, t.Index);
    }
    public override PlainHit PadFirst => Layout.Tiles.Count > 0 ? At(FinderPart.Tile, Layout.Tiles[0].Index) : At(FinderPart.Close);
}

public sealed class FinderWindowHost(DungeonControlCenterController controller, FinderModel model = null, bool info = true)
    : PlainWindowHost<FinderWindow, FinderModel>(controller, new(model, info))
{
    protected override ChatRect SlotBox(PlainHit hit) => FinderWindow.SlotBox;
    /// <summary>The start of a search and a lobby go out at once.</summary>
    protected override bool Risky(PlainHit hit) => (FinderPart)hit.Part is FinderPart.Match or FinderPart.CancelMatch or FinderPart.Lobby;
}

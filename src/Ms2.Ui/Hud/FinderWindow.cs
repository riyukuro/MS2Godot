using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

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
    None, Body, Bar, Close, Up, Down, Thumb, Track, LevelTab, EventTab, Level, Bookmark, Search, Match, CancelMatch, Setting,
    Detail, Info, Slot, Lobby, Tile,
}

/// <summary>The dungeon finder on the desktop: its places, presses and the scroll bar.</summary>
public sealed class FinderWindow : PlainWindow<FinderModel>
{
    public const double W = 1375.1, H = 1035.9, ListX = 11, ListWidth = 1325.1;
    /// <summary>The picture beside the title stands out above the window, which the movie counts for its place.</summary>
    public const double SignHeight = 9;
    const double BarX = 1337, BarWide = 22, BarArrow = 25;

    static readonly ChatRect CloseBox = new(1336, 16, 26, 27), LevelTabBox = new(11, 177, 288, 52), EventTabBox = new(299, 177, 273, 46),
        BookmarkBox = new(1261, 187, 100, 31), SearchBox = new(133, 88, 244, 70), MatchBox = new(377, 88, 243, 70), SettingBox = new(620, 88, 70, 72),
        DetailBox = new(1331, 76, 20.8, 21.6), InfoBox = new(904, 77, 22, 22);
    public static readonly ChatRect SlotBox = new(1116, 90, 60, 60);

    readonly FinderLayout layout = new();
    readonly List<FinderRoom> rooms = new();
    int lit;

    /// <summary>Whether the reward box has its info sign: the global version's file makes it too small to see.</summary>
    public readonly bool HasInfo;

    public FinderWindow(FinderModel model = null, bool info = true) : base(model, 1)
    {
        HasInfo = info;
        Model.Above = SignHeight;
        LayOut();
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
    public FinderRoom RoomOf(int index) => index >= 0 && index < rooms.Count ? rooms[index] : null;
    public static ChatRect LevelBox(int i) => new(234.5 + 233 * i, 268, 208, 141);
    public static ChatRect LobbyBox(double headerY) => new(ListX + 1245, headerY + 4, 70, 31);

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 55;

    /// <summary>The list's steps: each takes one row of tiles away (<see cref="FinderLayout"/>), so the list itself has no rows.</summary>
    public ListScroll Scroll => Lists[0].Bar;
    /// <summary>The headings and tiles as they stand now.</summary>
    public FinderLayout Layout { get { _ = Places; return layout; } }

    /// <summary>A new list starts from its top.</summary>
    void LayOut()
    {
        rooms.Clear();
        foreach (var g in Model.Groups) rooms.AddRange(g.Rooms);
        lit = FirstMedium();
        layout.Measure(Model.Groups, ListView);
        double track = LevelTab ? 557 : 741;
        Lists[0].Place(ListX, ListTop, ListWidth, ListView);
        Lists[0].SetRows(0, 1);
        // A press beside the thumb goes one row on, and the thumb is always half the track.
        Scroll.Place(BarX, LevelTab ? 413 : 232, BarWide, BarArrow, track);
        (Scroll.MinThumb, Scroll.MaxThumb) = (track / 2, track / 2);
        Scroll.SetRows(layout.Last + 1, 1);
    }

    protected override void Refreshed(PlainDirty what) { if ((what & PlainDirty.Rows) != 0) LayOut(); }

    protected override void Lay(PlaceList into)
    {
        var m = Model;
        void Add(FinderPart part, in ChatRect box, int index = 0, bool off = false, long thing = 0, FingerHit finger = FingerHit.Target, bool pad = true) =>
            Put(into, (int)part, index, box, off, thing, finger, pad);
        into.Begin();
        Add(FinderPart.Search, SearchBox, off: !m.SearchEnabled);
        // the start of a search and a lobby go out at once: a finger has to hit them itself
        Add(MatchPart, MatchBox, off: !m.FindEnabled || m.MatchWaits, finger: FingerHit.Risky);
        Add(FinderPart.Setting, SettingBox, off: !m.FindEnabled);
        if (HasInfo) Add(FinderPart.Info, InfoBox, pad: false);
        Add(FinderPart.Slot, SlotBox, off: m.Reward.Binding.Length == 0);
        Add(FinderPart.Detail, DetailBox);
        Add(FinderPart.LevelTab, LevelTabBox);
        Add(FinderPart.EventTab, EventTabBox);
        Add(FinderPart.Bookmark, BookmarkBox);
        if (LevelTab) for (int i = 0; i < m.Levels.Count; i++) Add(FinderPart.Level, LevelBox(i), i);
        layout.Lay(m.Groups, Scroll.First, ListX, ListTop, ListView);
        into.Begin(0);
        foreach (var h in layout.Headers)
            if (m.Groups[h.Group] is { HasLobby: true } g) Add(FinderPart.Lobby, LobbyBox(h.Y), h.Group, m.LobbyWaits, g.GroupType, FingerHit.Risky);
        foreach (var t in layout.Tiles) Add(FinderPart.Tile, t.Box, t.Index, thing: rooms[t.Index].Id);
        into.Begin();
        Add(FinderPart.Close, CloseBox);
    }

    /// <summary>One place, two buttons: the search is started or given up.</summary>
    public FinderPart MatchPart => Model.Matching ? FinderPart.CancelMatch : FinderPart.Match;

    public override bool Chosen(PlaceHit hit) => (FinderPart)hit.Part switch
    {
        FinderPart.LevelTab => LevelTab,
        FinderPart.EventTab => !LevelTab,
        FinderPart.Level => hit.Index == Model.Level,
        FinderPart.Tile => hit.Index == lit,
        _ => false,
    };

    protected override void Click(PlaceHit hit, bool shift)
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
            case FinderPart.Tile: if (!Recommended(hit.Index)) { lit = hit.Index; Mark(PlacedMarks.States); } Model.OpenRoom(RoomOf(hit.Index).Id); break;
        }
    }

    public override string SlotOf(PlaceHit hit) => hit.Part == (int)FinderPart.Slot && Model.Reward.Binding.Length > 0 ? Model.Reward.Binding : null;

    static readonly PressSounds sounds = PressSounds.Of((FinderPart.None, "no part"), (FinderPart.Body, "the window's picture"),
        (FinderPart.Bar, "the window follows the mouse"), (FinderPart.Up, "scroll bar"), (FinderPart.Down, "scroll bar"),
        (FinderPart.Thumb, "scroll bar"), (FinderPart.Track, "scroll bar"), (FinderPart.Slot, "shows its item only"));
    public override PressSounds Sounds => sounds;

    public override (int Part, int Index) PadFirst => Layout.Tiles.Count > 0 ? ((int)FinderPart.Tile, layout.Tiles[0].Index) : (WindowPart.Close, 0);
}

public sealed class FinderWindowHost(DungeonControlCenterController controller, FinderModel model = null, bool info = true)
    : PlainWindowHost<FinderWindow, FinderModel>(controller, new(model, info))
{
    protected override double FingerRow(int list) => FinderLayout.RowHeight;
}

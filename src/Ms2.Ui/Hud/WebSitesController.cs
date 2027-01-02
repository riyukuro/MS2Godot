using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// The sites the player lets open without a question (<see cref="WebSites"/>), in the window of the client's room picker
/// (UIDungeonSearchSelectDialog): every site is a ticked line, and OK takes those off the list whose tick is gone. The button above
/// takes off every tick. Cancel changes nothing. The list is kept for each server, but a server's address is not shown (it could be
/// seen on a stream): a site that is remembered for several is one line and goes for all of them.
/// </summary>
public sealed class WebSitesController(WebSites sites = null) : RoomPickController
{
    public const int UiId = 0x4ff0;                     // ours, after the client's last one
    public override int TypeId => UiId;
    public override string Movie => DungeonSearchSelectController.MovieName;
    protected override string EntityMethod => "alignment";
    public override string TypeName => "WebSitesDialog";
    protected override bool TweenEnabled => true;

    /// <summary>The letters of common width that a line has room for.</summary>
    public const double LineLetters = 44;

    readonly WebSites sites = sites ?? new();
    readonly SortedSet<uint> ticked = new();
    string[] list;                                      // null until the window has loaded: another view of it keeps the ticks

    public static string Heading => OwnWords.Of("Sites that open without a question");
    public static string AskAlways => OwnWords.Of("Every address asks first");

    /// <summary>The sites whose line has its tick.</summary>
    public IReadOnlyCollection<uint> Ticked => ticked;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        BindDragBar();
        if (Native == null) return;                     // there is no movie for it: the window is always the engine's
        if (list == null)
        {
            list = sites.All.Select(static s => s.Site).Distinct(StringComparer.Ordinal).ToArray();
            for (uint i = 0; i < list.Length; i++) ticked.Add(i);
        }
        Listen(ticked, OnOk);
        Native.AllAsked = OnAskAlways;
        Native.SetTitle(Heading);
        Native.SetAllText(AskAlways);
        Native.SetAll(ticked.Count == 0);
        var rows = new RoomPickRow[list.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            string whole = Shown(list[i]), line = Line(whole);
            rows[i] = new((uint)i, line, true, line == whole ? null : whole, Front: true);
        }
        Native.SetRows(rows);
    }

    /// <summary>The site without the port every https address has.</summary>
    static string Shown(string site) => site.EndsWith(":443", StringComparison.Ordinal) ? site[..^4] : site;

    /// <summary>A long site loses its beginning: whose it is stands at the end.</summary>
    static string Line(string site) => WebQuestionBox.Short(site, LineLetters, front: true);

    public override bool Toggle(int row)
    {
        if (Native == null || list == null || row < 0 || row >= list.Length || CloseRuns) return false;
        if (!ticked.Remove((uint)row)) ticked.Add((uint)row);
        Native.SetAll(ticked.Count == 0);
        Native.Look();
        return true;
    }

    void OnAskAlways()
    {
        if (ticked.Count == 0 || CloseRuns) return;
        ticked.Clear();
        Native.SetAll(true);
        Native.Look();
    }

    void OnOk()
    {
        if (IsClosed || CloseRuns) return;
        var gone = list.Where((_, i) => !ticked.Contains((uint)i)).ToHashSet(StringComparer.Ordinal);
        foreach (var (server, site) in sites.All)
            if (gone.Contains(site)) sites.Remove(server, site);
        Close();
    }
}

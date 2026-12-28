namespace Ms2.Ui.Hud;

public enum PackageSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Before, After, PathItem, Take, Goal, Item,
}

/// <summary>
/// The window of the level up package for a mouse, in the places of the original's: the rewards of the levels, and under them what the
/// chosen level's box holds. What it shows and reports is <see cref="LevelUpPackageView"/>'s.
/// </summary>
public sealed class LevelUpPackageWindow : PlacedWindow
{
    public const double W = 877, H = 353, Head = 44;
    public const double PathX = 7, PathY = 64, PathWidth = 863, PageY = 192, PageSize = 36, BeforeX = 14, AfterX = 827;
    public const double ItemX = 164, ItemY = 273, ItemSize = 60, ItemStep = 70;
    /// <summary>So many slots the window has.</summary>
    public const int Slots = 8;
    /// <summary>The slots that show: as many as the box has items, in the middle; all of them while no box was named yet.</summary>
    public int Shown => View.NoBox ? 0 : View.Items.Count == 0 ? Slots : Math.Min(Slots, View.Items.Count);
    public double SlotX(int i) => ItemX + (i + (Slots - Shown) / 2.0) * ItemStep;
    /// <summary>The way of this window and of the level-up guide's two.</summary>
    public static readonly PathLook Way = new(114, 36, 6);

    static readonly PressSounds sounds = PressSounds.Of(
        (PackageSpot.None, "nothing"), (PackageSpot.Body, "the panel"), (PackageSpot.Bar, "the title bar"), (PackageSpot.Track, "the bar's groove"),
        (PackageSpot.PathItem, "an item's tooltip"), (PackageSpot.Item, "an item's tooltip"));

    public LevelUpPackageView View { get; }

    public LevelUpPackageWindow(LevelUpPackageView view) : base(1)
    {
        View = view;
        view.CentredSize = (877, 359.94);
        view.Moved = Moved;
        Path.Place(PathX, PathY, PathWidth, PathLook.High);
    }

    public RowList Path => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => Head;
    public override PressSounds Sounds => sounds;

    bool placed;
    void Moved(PackageChange what)
    {
        if ((what & PackageChange.Path) != 0)
        {
            Way.SetRows(Path, View.Path);
            if (!placed && View.Path.Count > 0) { placed = true; Way.ShowBefore(Path, View.Path); }
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Put(PlaceList into, PackageSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off);

    protected override void Lay(PlaceList into)
    {
        Way.Lay(into, 0, Path, View.Path, (int)PackageSpot.PathItem, (int)PackageSpot.Take, (int)PackageSpot.Goal, View.CanTake, pick: true, first: true);
        into.Begin();
        Put(into, PackageSpot.Before, 0, BeforeX, PageY, PageSize, PageSize, off: Path.Bar.First <= 0);
        Put(into, PackageSpot.After, 0, AfterX, PageY, PageSize, PageSize, off: Path.Bar.First >= Path.Bar.Last);
        Put(into, PackageSpot.Close, 0, 841, 10, 26, 27);
        into.Begin();
        for (int i = 0; i < Math.Min(Slots, View.Items.Count); i++) Put(into, PackageSpot.Item, i, SlotX(i), ItemY, ItemSize, ItemSize, View.Items[i].Item?.Data.Id ?? 0);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((PackageSpot)hit.Part)
        {
            case PackageSpot.Before: Step(-1); break;
            case PackageSpot.After: Step(1); break;
            case PackageSpot.Take: View.PickReward(hit.Index); break;
            case PackageSpot.Goal: View.PickLevel(hit.Index); break;
        }
    }

    /// <summary>The way goes on by one reward.</summary>
    void Step(int by)
    {
        if (Path.Bar.MoveTo(Path.Bar.First + by * Path.Bar.Unit)) Relay(PlacedMarks.Scrolled | PlacedMarks.States);
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (PackageSpot)hit.Part switch
    {
        PackageSpot.Take => "$s_levelup_guide_receive_reward",
        PackageSpot.Item or PackageSpot.PathItem => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => ((int)PackageSpot.PathItem, View.Path.Next);
}

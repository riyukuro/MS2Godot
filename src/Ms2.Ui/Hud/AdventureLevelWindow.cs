using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum AdventureSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Before, After, PathItem, Take, Goal, Ability, Item, Claim,
}

/// <summary>
/// The window of the adventure level for a mouse, in the places of the original's: the rewards of the levels at the top, the level and how
/// far it is, the abilities it gives, and the missions of the week. What it shows and reports is <see cref="AdventureLevelView"/>'s.
/// </summary>
public sealed class AdventureLevelWindow : PlacedWindow
{
    public const double W = 780, H = 922;
    public const double PathX = 15, PathY = 86.2, PathWidth = 759, PageY = 215.2, PageSize = 36, BeforeX = 20.2, AfterX = 733.2;
    public const double AbilityX = 45, AbilityY = 373, AbilitySize = 60, AbilityStep = 70, AbilityStepY = 97.5;
    public const int InRow = 10;
    /// <summary>The word of a mission's button: the movie's, which is not the one of the reward on the path.</summary>
    public const string ClaimLabel = "$s_common_receive";
    public const double MissionX = 32, MissionY = 634, MissionWidth = 232, MissionHeight = 221, MissionStep = 247;
    /// <summary>The parts of a mission, from its corner.</summary>
    public const double ItemX = 85.5, ItemY = 17, ItemSize = 60, ClaimX = 38, ClaimY = 172, ClaimWidth = 156, ClaimHeight = 42;
    public static readonly PathLook Way = new(114, 56, 5);

    static readonly PressSounds sounds = PressSounds.Of(
        (AdventureSpot.None, "nothing"), (AdventureSpot.Body, "the panel"), (AdventureSpot.Bar, "the title bar"), (AdventureSpot.Track, "the bar's groove"),
        (AdventureSpot.PathItem, "an item's tooltip"), (AdventureSpot.Item, "an item's tooltip"), (AdventureSpot.Ability, "a picture with a tooltip"), (AdventureSpot.Goal, "a word that only lights up"));

    public AdventureLevelView View { get; }

    public AdventureLevelWindow(AdventureLevelView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, H);     // what shows: the movie counts what it hides too
        view.Moved = Moved;
        Path.Place(PathX, PathY, PathWidth, PathLook.High);
        Missions.Sideways = true;
        Missions.Place(MissionX, MissionY, MissionStep * 2 + MissionWidth, MissionHeight);
    }

    public RowList Path => Lists[0];
    public RowList Missions => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;

    bool placed;
    void Moved(AdventureChange what)
    {
        if ((what & AdventureChange.Path) != 0)
        {
            Way.SetRows(Path, View.Path);
            if (!placed && View.Path.Count > 0) { placed = true; Way.ShowFrom(Path, View.Path.Here); }
        }
        if ((what & AdventureChange.Missions) != 0) Missions.SetRows(View.Missions.Count, MissionStep, end: MissionWidth - MissionStep);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Put(PlaceList into, AdventureSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? FingerHit.Target : FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        Way.Lay(into, 0, Path, View.Path, (int)AdventureSpot.PathItem, (int)AdventureSpot.Take, (int)AdventureSpot.Goal, View.CanTake);
        into.Begin();
        Put(into, AdventureSpot.Before, 0, BeforeX, PageY, PageSize, PageSize, off: Path.Bar.First <= 0);
        Put(into, AdventureSpot.After, 0, AfterX, PageY, PageSize, PageSize, off: Path.Bar.First >= Path.Bar.Last);
        Put(into, AdventureSpot.Close, 0, 748, 16.1, 26, 27);
        for (int i = 0; i < View.Abilities.Count; i++)
            Put(into, AdventureSpot.Ability, i, AbilityX + i % InRow * AbilityStep, AbilityY + i / InRow * AbilityStepY, AbilitySize, AbilitySize, View.Abilities[i].Id);
        into.Begin(1);
        for (int row = Missions.First; row < Missions.End; row++)
        {
            into.In(row);
            var m = View.Missions[row];
            double x = Missions.XOf(row);
            if (m.Reward != null) Put(into, AdventureSpot.Item, row, x + ItemX, MissionY + ItemY, ItemSize, ItemSize, m.Id);
            if (!m.Taken) Put(into, AdventureSpot.Claim, row, x + ClaimX, MissionY + ClaimY, ClaimWidth, ClaimHeight, m.Id, !View.CanClaim(row));
        }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((AdventureSpot)hit.Part)
        {
            case AdventureSpot.Before: Step(-1); break;
            case AdventureSpot.After: Step(1); break;
            case AdventureSpot.Take: View.PickReward(hit.Index); break;
            case AdventureSpot.Claim: View.PickMission(hit.Index); break;
        }
    }

    /// <summary>The way goes on by one reward.</summary>
    void Step(int by)
    {
        if (Path.Bar.MoveTo(Path.Bar.First + by * Path.Bar.Unit)) Relay(PlacedMarks.Scrolled | PlacedMarks.States);
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (AdventureSpot)hit.Part switch
    {
        AdventureSpot.Claim => ClaimLabel,
        AdventureSpot.Take => "$s_levelup_guide_receive_reward",
        AdventureSpot.Item or AdventureSpot.PathItem or AdventureSpot.Ability or AdventureSpot.Goal => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => ((int)AdventureSpot.PathItem, View.Path.Next);
}

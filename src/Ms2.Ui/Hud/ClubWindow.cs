namespace Ms2.Ui.Hud;

public enum ClubSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Club, Member, Deed,
}

/// <summary>The club window for a mouse, in the places of the original's. What it shows and reports is <see cref="ClubView"/>'s.</summary>
public sealed class ClubWindow : PlacedWindow
{
    public const double W = 780, H = 776;
    public const double ClubX = 16, ClubY = 68, ClubWide = 176, ClubHigh = 31;
    /// <summary>The paper of the chosen club, and what is on it.</summary>
    public const double PaperX = 198, PaperY = 70, MemberX = PaperX + 24, MemberY = PaperY + 57, MemberWide = 514, MemberHigh = 55;
    public const double DeedY = PaperY + 634, DeedWide = 100, DeedHigh = 31;
    static readonly double[] deedX = [PaperX + 23, PaperX + 126, PaperX + 336, PaperX + 439];

    static readonly PressSounds sounds = PressSounds.Of((ClubSpot.None, "nothing"), (ClubSpot.Body, "the panel"), (ClubSpot.Bar, "the title bar"));

    public ClubView View { get; }

    public ClubWindow(ClubView view)
    {
        View = view;
        // the original is put in the middle with the light of its title bar, which reaches a little beyond it
        view.CentredSize = (780.85, 789.95);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Clubs.Count; i++) into.Add((int)ClubSpot.Club, i, ClubX, ClubY + i * ClubHigh, ClubWide, ClubHigh, View.Clubs[i].Id, false);
        into.Begin();
        for (int i = 0; i < View.Members.Count; i++) into.Add((int)ClubSpot.Member, i, MemberX, MemberY + i * MemberHigh, MemberWide, MemberHigh, View.Members[i].Id, false);
        into.Begin();
        if (View.Club != null)
            for (int i = 0; i < ClubView.Deeds; i++) into.Add((int)ClubSpot.Deed, i, deedX[i], DeedY, DeedWide, DeedHigh, View.Club.Id, !View.Can((ClubDeed)i));
        into.Add((int)ClubSpot.Close, 0, 740, 16, 26, 27, 0, false);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ClubSpot)hit.Part)
        {
            case ClubSpot.Club: View.Pick(hit.Index); break;
            case ClubSpot.Deed: View.Do((ClubDeed)hit.Index); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (ClubSpot)hit.Part == ClubSpot.Member;
    protected override void RightClick(PlaceHit hit, double x, double y)
    {
        if (!HasRightClick(hit)) return;
        (x, y) = OnStage(x, y);
        View.Menu(hit.Index, x, y);
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => View.Clubs.Count > 0 ? ((int)ClubSpot.Club, Math.Max(0, View.Chosen)) : ((int)ClubSpot.Close, 0);
    public override string PadWord(PlaceHit hit) => (ClubSpot)hit.Part == ClubSpot.Member ? null : "ok";
    public override bool HasTabs => View.Clubs.Count > 1;
    public override bool StepTab(int by)
    {
        if (!HasTabs) return false;
        View.Pick((View.Chosen + by + View.Clubs.Count) % View.Clubs.Count);
        return true;
    }
}

/// <summary>The club window drawn by the engine, on the stage of the dialogs. Its presses reach <see cref="ClubDialogController"/> as those
/// of the movie do.</summary>
public sealed class ClubWindowHost : PlacedWindowHost
{
    public readonly ClubWindow Window;

    public ClubWindowHost(ClubDialogController c) : this(c, new ClubWindow(new ClubView())) { }

    ClubWindowHost(ClubDialogController c, ClubWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
    }

    protected override bool Fits => true;
}

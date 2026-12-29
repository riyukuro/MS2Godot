namespace Ms2.Ui.Hud;

/// <summary>A club of the player. <see cref="Leads"/>: the player leads it; <see cref="Renames"/>: its name may be changed by now.</summary>
public sealed record ClubEntry(long Id, string Name, string Count, string BuffIcon, bool Leads, bool Renames);

/// <summary>A member of the chosen club; <see cref="Id"/> is the character's.</summary>
public sealed record ClubPerson(long Id, string Name, string Info, string Place, string Picture, bool Leader, bool Away);

/// <summary>What the player can do with a club, in the order of the window's buttons.</summary>
public enum ClubDeed { Invite, Leave, Rename, Buff }

/// <summary>What the club window shows: the clubs, the members of the chosen one and what its buttons do. For the window with a mouse and
/// the page of the phone alike.</summary>
public sealed class ClubView : WindowView
{
    public const int Deeds = 4;
    static readonly string[] labels = ["$s_club_dialog_add_member", "$s_club_dialog_withdrawal", "$s_club_dialog_name_change", "$s_club_dialog_setting_buff"];
    public static string LabelOf(ClubDeed deed) => labels[(int)deed];
    public const string Title = "$s_club_dialog_title", None = "$s_club_dialog_have_not_club_notice";

    /// <summary>What a press does; the controller's.</summary>
    public Action<long> ClubPicked = static _ => { };
    public Action<ClubDeed> Asked = static _ => { };
    /// <summary>The menu of a member, at a place of the stage.</summary>
    public Action<long, double, double> MenuAsked = static (_, _, _) => { };
    public Action Moved = static () => { };

    public IReadOnlyList<ClubEntry> Clubs { get; private set; } = [];
    /// <summary>The one that is shown, -1 without any.</summary>
    public int Chosen { get; private set; } = -1;
    public ClubEntry Club => (uint)Chosen < (uint)Clubs.Count ? Clubs[Chosen] : null;
    public IReadOnlyList<ClubPerson> Members { get; private set; } = [];
    int can;

    /// <param name="can">One bit for each <see cref="ClubDeed"/> that can be pressed.</param>
    public void Set(IReadOnlyList<ClubEntry> clubs, int chosen, IReadOnlyList<ClubPerson> members, int can)
    {
        if (chosen == Chosen && can == this.can && clubs.SequenceEqual(Clubs) && members.SequenceEqual(Members)) return;
        (Clubs, Chosen, Members, this.can) = (clubs, chosen, members, can);
        Moved();
    }

    public bool Can(ClubDeed deed) => (can & 1 << (int)deed) != 0;

    public void Pick(int club) { if (club != Chosen && (uint)club < (uint)Clubs.Count) ClubPicked(Clubs[club].Id); }
    public void Do(ClubDeed deed) { if (Club != null && Can(deed)) Asked(deed); }
    public void Menu(int member, double x, double y) { if ((uint)member < (uint)Members.Count) MenuAsked(Members[member].Id, x, y); }
}

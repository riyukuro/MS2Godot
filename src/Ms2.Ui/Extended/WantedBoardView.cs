using Ms2.Net.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Extended;

/// <summary>What of the wanted board changed for the window that shows it.</summary>
[Flags]
public enum WantedMarks { None = 0, Cards = 1, Waiting = 2, Clock = 4 }

/// <summary>A notice as the window shows it. <see cref="Picture"/> is who is wanted, empty for a notice that shows a sign.</summary>
public sealed record WantedCard(WantedNotice Notice, WantedPoster Poster, string Name, string Objective, string Line, string Picture, string BossMap,
    long Meso, long Exp, IReadOnlyList<ItemInfoSlot> Items)
{
    public int Quest => Notice.QuestId;
    public WantedState State => Notice.State;
    /// <summary>The key of the card's headline.</summary>
    public string Head => Poster.Kind == WantedKind.Errand ? "$s_wanted_board_help" : "$s_wanted_board_wanted";
    /// <summary>The key of the kind under it, null for an errand, which has none.</summary>
    public string Kind => Poster.Kind switch
    {
        WantedKind.Hunt => "$s_wanted_board_kind_hunt", WantedKind.Elite => "$s_wanted_board_kind_elite", WantedKind.FieldBoss => "$s_wanted_board_kind_boss", _ => null,
    };
    public bool HasReward => Meso > 0 || Exp > 0 || Items.Count > 0;
}

/// <summary>The wanted board as its window holds it: the notices, how many are held, the times that run, and what a press reports.</summary>
public sealed class WantedBoardView : WindowView
{
    public Action<WantedMarks> Moved = static _ => { };
    /// <summary>An answer about the notice is still out.</summary>
    public Func<int, bool> Waits = static _ => false;
    /// <summary>The server has said nothing since the last request: every button waits.</summary>
    public Func<bool> Busy = static () => false;
    public Func<int> NextSeconds = static () => 0;
    public Func<WantedNotice, int> SpawnSeconds = static _ => 0;
    /// <summary>The text of a "$key" with its values.</summary>
    public Func<string, object[], string> Words = static (k, _) => k;

    readonly List<WantedCard> cards = new();
    readonly List<(int Seconds, bool Ran)> spawns = new();      // each card's time as it was last written
    public IReadOnlyList<WantedCard> Cards => cards;
    public int Held { get; private set; }
    public int MostHeld { get; private set; }
    /// <summary>Goes up when the board was opened anew: its first page shows.</summary>
    public int Opened { get; private set; }

    public void Set(IEnumerable<WantedCard> list, int held, int most, bool anew)
    {
        cards.Clear();
        cards.AddRange(list);
        spawns.Clear();
        foreach (var c in cards) spawns.Add((SpawnOf(c), false));
        (Held, MostHeld) = (held, most);
        if (anew) Opened++;
        Moved(WantedMarks.Cards | WantedMarks.Waiting | WantedMarks.Clock);
    }

    public int IndexOf(int quest) => cards.FindIndex(c => c.Quest == quest);
    /// <summary>No further notice can be taken.</summary>
    public bool Full => Held >= MostHeld;
    /// <summary>A further notice may be asked for: those asked for already count, or the last place would be asked for twice.</summary>
    public bool HasRoom => Held + cards.Count(c => c.State == WantedState.Open && Waits(c.Quest)) < MostHeld;

    /// <summary>What the notice's button does now, null for a notice without one.</summary>
    public string ActKey(WantedCard c) => c.State switch
    {
        WantedState.Open => "$s_wanted_board_take", WantedState.InProgress => "$s_wanted_board_in_progress", WantedState.Ready => "$s_wanted_board_claim", _ => null,
    };
    public bool CanAct(WantedCard c) => !Busy() && !Waits(c.Quest) && (c.State == WantedState.Ready || c.State == WantedState.Open && HasRoom);
    public void Act(int quest)
    {
        if (IndexOf(quest) is not (>= 0 and var i) || !CanAct(cards[i])) return;
        Tell(cards[i].State == WantedState.Ready ? "OnClaim" : "OnTake", quest);
    }

    public string Say(string key, params object[] values) => Words(key, values);
    public string HeldText => Say("$s_wanted_board_held", Held, MostHeld);
    public string FullText => Say("$s_wanted_board_full", Held, MostHeld);
    public string NextText => Say("$s_wanted_board_next", Clock(NextSeconds()));
    /// <summary>When the boss comes, empty when it is there.</summary>
    public string SpawnText(WantedCard c) => SpawnSeconds(c.Notice) is > 0 and var s ? Say("$s_wanted_board_spawn", Clock(s)) : "";
    /// <summary>Where a field boss is and when it comes, a line each.</summary>
    public string WhereText(WantedCard c) => (c.BossMap, SpawnText(c)) switch { ("", var s) => s, (var map, "") => map, var (map, s) => map + "\n" + s };
    /// <summary>The money and the experience it gives.</summary>
    public string GainsText(WantedCard c) => string.Join("  ", new[] { Gain(c.Meso, "$s_wanted_board_meso"), Gain(c.Exp, "$s_wanted_board_exp") }.Where(static s => s != null));
    string Gain(long n, string key) => n > 0 ? n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + Say(key) : null;

    /// <summary>How dangerous it is, a star for each step.</summary>
    public static string Stars(WantedCard c) => new('\u2605', c.Poster.Danger);
    public static string ProgressText(WantedCard c) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Math.Min(c.Notice.Progress, c.Notice.Goal)} / {c.Notice.Goal}");

    /// <summary>Hours, minutes and seconds.</summary>
    public static string Clock(int seconds)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        return string.Create(c, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}");
    }

    int second = -1;
    /// <summary>Each frame: the times are written again once a second.</summary>
    public void Tick()
    {
        int now = NextSeconds();
        bool any = now != second;
        second = now;
        for (int i = 0; i < cards.Count; i++)
        {
            int left = SpawnOf(cards[i]);
            bool ran = left != spawns[i].Seconds;
            spawns[i] = (left, ran);
            any |= ran;
        }
        if (any) Moved(WantedMarks.Clock);
    }
    int SpawnOf(WantedCard c) => c.Notice.BossSpawnSeconds > 0 ? SpawnSeconds(c.Notice) : 0;
    /// <summary>The time until the card's boss comes went on with the last <see cref="WantedMarks.Clock"/>.</summary>
    public bool Ran(int card) => spawns[card].Ran;
}

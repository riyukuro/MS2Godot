namespace Ms2.Ui.Hud;

/// <summary>How the player fought against those of a job: the job's sign, its name, the fights won and the share of them.</summary>
public readonly record struct DuelHistoryRow(int Group, int Sign, string Job, string Wins, string Rate, int RateColor);

/// <summary>What the window of the ranked fights between two players shows, for the window with a mouse and for the page for fingers.</summary>
public sealed class RankDuelView : WindowView
{
    public const int Tabs = 2, Grades = 7;
    const string Key = "$s_rank_pvp_";
    public const string TitleKey = Key + "title", ShopKey = Key + "shop_button", RegisterKey = Key + "register_register", CancelKey = Key + "register_unregister", ObserveKey = Key + "register_check_observe",
        ObserveTipKey = Key + "register_observe_tooltip", GradesKey = Key + "register_show_grade";
    public static string TabKey(int tab) => tab == 0 ? Key + "menu_register" : Key + "menu_statistics";

    public Action Moved = static () => { };
    public Action Shop = static () => { }, Register = static () => { }, Unregister = static () => { }, ShowGrades = static () => { };
    /// <summary>The player wants to hear of others' fights, or no longer.</summary>
    public Action<bool> Observe = static _ => { };
    /// <summary>What the sign beside the grade tells: the grades with the points they begin at.</summary>
    public Func<IDictionary<string, object>> GradeTip = static () => null;

    public int Tab { get; private set; }
    /// <summary>The player waits for an opponent.</summary>
    public bool Registered { get; private set; }
    public bool Observes { get; private set; }
    public string Reward { get; private set; } = "";
    /// <summary>More than the week's most was reached.</summary>
    public bool Over { get; private set; }
    public double RewardPart { get; private set; }
    public string Rating { get; private set; } = "";
    public string Wins { get; private set; } = "";
    public string Best { get; private set; } = "";
    /// <summary>From 1 to <see cref="Grades"/>.</summary>
    public int Grade { get; private set; } = 1;
    public string Total { get; private set; } = "";
    public IReadOnlyList<DuelHistoryRow> History { get; private set; } = [];

    public void PickTab(int tab) { if (tab == Tab || tab is < 0 or >= Tabs) return; Tab = tab; Moved(); }
    public void ShowRegistered(bool on) { if (on == Registered) return; Registered = on; Moved(); }
    public void ShowObserves(bool on) { if (on == Observes) return; Observes = on; Moved(); }
    public void ShowRecord(string reward, bool over, double part, string rating, string wins, string best, int grade)
    {
        (Reward, Over, RewardPart, Rating, Wins, Best) = (reward, over, part, rating, wins, best);
        if (grade is >= 1 and <= Grades) Grade = grade;     // a mark the file lacks changes nothing
        Moved();
    }
    public void ShowHistory(string total, IReadOnlyList<DuelHistoryRow> rows) { (Total, History) = (total, rows); Moved(); }

    public void Press() { if (Registered) Unregister(); else Register(); }
    public void PickObserve() { ShowObserves(!Observes); Observe(Observes); }
}

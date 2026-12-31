using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the lobby of the survival round shows: the season, the own level and its next reward, the grade of the season, and whether the
/// player waits for a round.</summary>
public sealed class SurvivalLobbyView : WindowView
{
    public const int Slots = 3, Grades = 7;
    public const string TitleKey = "$s_maple_survival_title", RegisterKey = "$s_maple_survival_register_button", CancelKey = "$s_maple_survival_unregister_button",
        InfoKey = "$s_maple_survival_season_reward_view", RankingKey = "$s_maple_survival_show_grade", SearchKey = "$s_maple_survival_search_message", TakeKey = "$s_maple_survival_reward_button";

    public Action Moved = static () => { };
    public Action Register = static () => { }, Cancel = static () => { }, Info = static () => { }, Take = static () => { }, Ranking = static () => { };
    /// <summary>The grades and the points they begin at; null in a version without them.</summary>
    public Func<IDictionary<string, object>> GradeTip = static () => null;

    public string Season { get; private set; } = "";
    public string Period { get; private set; } = "";
    public string Level { get; private set; } = "";
    /// <summary>The experience of all that the next level asks.</summary>
    public string Exp { get; private set; } = "";
    /// <summary>That as a part of 1.</summary>
    public double Share { get; private set; }
    public string Rating { get; private set; } = "";
    /// <summary>The sign of the season's grade, 0 for none.</summary>
    public int Grade { get; private set; }
    /// <summary>Which level the next reward is for; null when there is no further one.</summary>
    public string RewardOf { get; private set; }
    readonly ItemInfoSlot[] rewards = new ItemInfoSlot[Slots];
    public IReadOnlyList<ItemInfoSlot> Rewards => rewards;
    /// <summary>That level is reached.</summary>
    public bool Gained { get; private set; }
    public bool CanTake { get; private set; }
    /// <summary>The player waits for a round.</summary>
    public bool Waits { get; private set; }

    public void ShowSeason(string season, string period) => (Season, Period) = (season, period);
    public void ShowRating(string rating, int grade) => (Rating, Grade) = (rating, grade);
    public void ShowLevel(string level, string exp, double share) => (Level, Exp, Share) = (level, exp, share);
    public void ShowReward(string of, bool gained, bool canTake, ReadOnlySpan<ItemInfoSlot> items)
    {
        (RewardOf, Gained, CanTake) = (of, gained, canTake);
        for (int i = 0; i < Slots; i++) rewards[i] = i < items.Length ? items[i] : null;
    }
    public void ShowWaits(bool waits) { if (waits == Waits) return; Waits = waits; Moved(); }
    /// <summary>The window closes: the items are let go.</summary>
    public void Drop() => Array.Clear(rewards);

    public void Press() { if (Waits) Cancel(); else Register(); }
    public void PressTake() { if (RewardOf != null && CanTake) Take(); }
}

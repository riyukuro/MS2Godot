using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the end of a survival round shows: the round's record under the upper edge of the screen, and what it brought at the lower one.</summary>
public sealed class SurvivalResultView : WindowView
{
    public const int Slots = SurvivalGameResultDialogController.SlotCount;
    const string Key = "$s_maple_survival_";
    public const string RankKey = Key + "ranking_text", KillsKey = Key + "kill_count", TimeKey = Key + "play_time", RatingKey = Key + "rating_text", LevelKey = Key + "survival_level",
        PrestigeKey = Key + "result_get_adventure_exp", ExpKey = Key + "result_get_character_exp", ItemsKey = Key + "result_get_items", LevelUpKey = Key + "result_bottom_level_up",
        UnrankedKey = Key + "not_season_rating", MostKey = Key + "max_survival_level", LeaveKey = "$s_common_exit", WatchKey = Key + "result_watch_btn";

    public Action Moved = static () => { };
    /// <summary>The window is let go of: it closes and the player leaves the field.</summary>
    public Action Left = static () => { };
    public Action Watch = static () => { };
    /// <summary>What the green arrow behind the level tells.</summary>
    public Func<IDictionary<string, object>> BonusTip = static () => null;

    /// <summary>The headline, by the place that was reached.</summary>
    public string Headline { get; private set; } = "";
    public string Place { get; private set; } = "";
    public string Kills { get; private set; } = "";
    public string Time { get; private set; } = "";
    /// <summary>The points of the season with markup for what the round changed; null in a round that does not count.</summary>
    public string Rating { get; private set; }
    public string Level { get; private set; } = "";
    /// <summary>The experience of all that the next level asks; null at the last level.</summary>
    public string Exp { get; private set; }
    /// <summary>That as a part of 1.</summary>
    public double Share { get; private set; }
    /// <summary>The round brought a level.</summary>
    public bool Rose { get; private set; }
    /// <summary>A bonus was added to the experience.</summary>
    public bool Bonus { get; private set; }
    public string Prestige { get; private set; } = "";
    public string Earned { get; private set; } = "";
    readonly ItemInfoSlot[] items = new ItemInfoSlot[Slots];
    public IReadOnlyList<ItemInfoSlot> Items => items;
    /// <summary>The version lets a fallen player go on watching.</summary>
    public bool CanWatch { get; private set; }
    /// <summary>There is nobody left to watch.</summary>
    public bool NobodyLeft { get; private set; }
    /// <summary>How high the stage is: the record hangs at its upper edge, the rest stands on its lower one.</summary>
    public double StageHigh { get; private set; }
    /// <summary>The window is seen: its parts come in from then on.</summary>
    public bool Seen { get; private set; }
    /// <summary>The player leaves: its parts go.</summary>
    public bool Leaving { get; private set; }

    public void ShowHeadline(string text) { if (text == Headline) return; Headline = text; Moved(); }
    public void ShowRecord(string place, string kills, string time) => (Place, Kills, Time) = (place, kills, time);
    public void ShowRating(string html) => Rating = html;
    public void ShowLevel(string level, string exp, double share, bool rose, bool bonus) => (Level, Exp, Share, Rose, Bonus) = (level, exp, share, rose, bonus);
    public void ShowEarned(string prestige, string exp) => (Prestige, Earned) = (prestige, exp);
    public void ShowItems(ReadOnlySpan<ItemInfoSlot> given) { for (int i = 0; i < Slots; i++) items[i] = i < given.Length ? given[i] : null; }
    public void ShowWatch(bool can) { if (can == CanWatch) return; CanWatch = can; Moved(); }
    public void ShowNobodyLeft() { if (NobodyLeft) return; NobodyLeft = true; Moved(); }
    public void ShowStage(double high) { if (high == StageHigh) return; StageHigh = high; Moved(); }
    public void Appear() { if (Seen) return; Seen = true; Moved(); }

    public void Press() { if (Leaving || !Seen) return; Leaving = true; Moved(); }
    public void PressWatch() { if (CanWatch && !NobodyLeft && !Leaving && Seen) Watch(); }
}

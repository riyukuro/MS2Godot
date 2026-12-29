using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>
/// What the field rewards window shows and reports, for the window of a mouse and the page of a phone: the fields by level band at the
/// left, and the chosen field's items, drops left and time left at the right.
/// </summary>
public sealed class FieldRewardsModel : PlainModel
{
    /// <summary>A line of the list: the heading of a level band (no map), or a field under it.</summary>
    public readonly record struct Row(int MapId, string Label, int Min, int Max)
    {
        public bool Head => MapId < 0;
    }

    public readonly List<Row> Rows = [];
    public readonly List<string> Slots = [];
    public readonly List<int> Amounts = [];
    /// <summary>The map whose rewards are shown, −1 for none.</summary>
    public int Selected { get; private set; } = -1;
    /// <summary>Whether the chosen field has something to show; without it the right side is empty.</summary>
    public bool Shown { get; private set; }
    public string Name { get; private set; } = "";
    public int Min { get; private set; }
    public int Max { get; private set; }
    public int DropsLeft { get; private set; }
    /// <summary>The seconds until the rewards change, asked again whenever the time is shown.</summary>
    public Func<int> SecondsLeft = static () => 0;
    /// <summary>The seconds until the next refill, how many refills there are and how many of them came.</summary>
    public Func<(int Seconds, int All, int Come)> Refill = static () => (0, 1, 1);
    /// <summary>A field was picked in the list.</summary>
    public Action<int> Picked = static _ => { };

    /// <summary>The minutes left, a begun one counted.</summary>
    public int Minutes => Shown ? (Math.Max(0, SecondsLeft()) + 59) / 60 : 0;
    int minutes = -1, refillMinutes = -1;

    /// <summary>The rewards come in more than one part (the movie's updateGuide).</summary>
    public bool Refills => Shown && Refill().All > 1;
    /// <summary>The minutes until the next refill, a begun one counted; −1 when none is to come.</summary>
    public int RefillMinutes => Shown && Refill() is var r && r.Come < r.All ? (Math.Max(0, r.Seconds) + 59) / 60 : -1;

    /// <summary>The time goes on: the window is drawn again when another minute begins, and at no other moment.</summary>
    public void Tick()
    {
        int now = Minutes, next = RefillMinutes;
        if (now == minutes && next == refillMinutes) return;
        (minutes, refillMinutes) = (now, next);
        if (Shown) Changed(PlainDirty.Values);
    }

    public void SetRows(IEnumerable<Row> rows, int selected)
    {
        Rows.Clear();
        Rows.AddRange(rows);
        Selected = selected;
        Changed(PlainDirty.Rows | PlainDirty.Look);
    }

    public void Show(int map, string name, int min, int max, int drops)
    {
        bool same = Shown && Selected == map;
        (Selected, Shown, Name, Min, Max, DropsLeft) = (map, true, name, min, max, drops);
        (minutes, refillMinutes) = (Minutes, RefillMinutes);
        Changed(same ? PlainDirty.Values : PlainDirty.Content | PlainDirty.Look);
    }

    /// <summary>The chosen field gives nothing; the list keeps showing which one it is.</summary>
    public void ShowNothing(int map)
    {
        (Selected, Shown, Name, Min, Max, DropsLeft) = (map, false, "", 0, 0, 0);
        Slots.Clear();
        Amounts.Clear();
        Changed(PlainDirty.Content | PlainDirty.Look);
    }

    /// <summary>The bindings of the slots that hold an item; their amounts follow.</summary>
    public void SetItems(IReadOnlyList<string> slots)
    {
        Slots.Clear();
        Slots.AddRange(slots);
        Amounts.Clear();
    }

    public void SetAmounts(IReadOnlyList<int> amounts)
    {
        Amounts.Clear();
        Amounts.AddRange(amounts);
        Changed(PlainDirty.Content);
    }

    /// <summary>A press on a line: a heading and the field that is shown already do nothing.</summary>
    public void Pick(int row)
    {
        if (row < 0 || row >= Rows.Count || Rows[row].Head || Rows[row].MapId == Selected) return;
        Picked(Rows[row].MapId);
    }

    public string AmountOf(int slot) => slot < Amounts.Count ? Amounts[slot].ToString(CultureInfo.InvariantCulture) : "";

    // ---- the words, from the movie's own texts

    static string Fill(string format, int a, int b = 0) => format
        .Replace("{0}", a.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{1}", b.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    static string Band(Func<string, string> text, int min, int max) =>
        max > 0 ? Fill(text("$s_reward_dashboard_level_band"), min, max) : Fill(text("$s_reward_dashboard_level_band_open"), min);

    /// <summary>A line of the list; <paramref name="text"/> gives the text of a key.</summary>
    public static string LabelOf(in Row row, Func<string, string> text) => row.Head ? Band(text, row.Min, row.Max) : row.Label;
    public string LevelText(Func<string, string> text) => Shown ? Band(text, Min, Max) : "";
    public string TimeText(Func<string, string> text) => Shown ? Fill(text("$s_reward_dashboard_ends_in"), Minutes / 60, Minutes % 60) : "";
    /// <summary>A text of a file that may lack it (older client files): empty then, never the key.</summary>
    static string Known(Func<string, string> text, string key) => text(key) is { } s && s != key ? s : "";
    /// <summary>When the next refill comes; empty when none does.</summary>
    public string RefillText(Func<string, string> text) => RefillMinutes is >= 0 and var m ? Fill(Known(text, "$s_reward_dashboard_next_refill"), m / 60, m % 60) : "";
    /// <summary>What the info mark is about, and what it says: the refills when there are more than one, else the drop rates.</summary>
    public string GuideText(Func<string, string> text) => Shown ? Known(text, Refills ? "$s_reward_dashboard_refill_guide" : "$s_reward_dashboard_drop_guide") : "";
    public string GuideTip(Func<string, string> text) => Shown ? Known(text, Refills ? "$s_reward_dashboard_refill_tooltip" : "$s_reward_dashboard_drop_tooltip") : "";
    public string DropsText(Func<string, string> text) => Shown ? Fill(text("$s_reward_dashboard_drops_left"), DropsLeft) : "";
}

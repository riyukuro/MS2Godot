namespace Ms2.Ui.Hud;

/// <summary>One player in a PvP list as a window shows it: what the ranking, the result and the team result hand their rows
/// (uipvprankingdialog.cpp @0x1413430f0, uipvpresultdialog.cpp @0x141344210, uipvpteamresultdialog.cpp FUN_141345c60). A job of null draws
/// no sign.</summary>
public sealed record PvpRowView(string Rank, string Name, int? Job)
{
    /// <summary>The place, 1 for the first; 0 where the list has none.</summary>
    public int Place { get; init; }
    public int Score { get; init; }
    public int Kill { get; init; }
    public int Death { get; init; }
    public int Steal { get; init; }
    public double Damage { get; init; }
    public bool Offline { get; init; }
    public bool Me { get; init; }
    public string Icon { get; init; } = "";
    public int Reward { get; init; }

    /// <summary>The row out of what the original window is handed, so that both show the same.</summary>
    public static PvpRowView Of(IDictionary<string, object> row)
    {
        int Number(string key) => row.TryGetValue(key, out var v) ? (int)v : 0;
        bool Is(string key) => row.TryGetValue(key, out var v) && (bool)v;
        return new(row.TryGetValue("rankText", out var rank) ? (string)rank : "", (string)row["charName"], row.TryGetValue("job", out var job) ? (int)job : null)
        {
            Place = Number("rank"), Score = Number("score"), Kill = Number("kill"), Death = Number("death"), Steal = Number("steal"),
            Damage = row.TryGetValue("damage", out var damage) ? (double)damage : 0, Offline = Is("isOffline"), Me = Is("isMe"),
            Icon = row.TryGetValue("rewardIcon", out var icon) ? (string)icon : "", Reward = Number("rewardCount"),
        };
    }
}

/// <summary>The rows of one PvP list, by their place: a row that comes again takes the place of the one before it, and the list only grows,
/// as the original's.</summary>
public sealed class PvpRows
{
    readonly List<PvpRowView> rows = new();
    public int Count => rows.Count;
    public PvpRowView this[int index] => rows[index];
    /// <summary>A row is new or shows something else.</summary>
    public Action<int> Changed = static _ => { };

    public void Put(int index, PvpRowView row)
    {
        if (index < 0 || index > rows.Count) return;
        if (index == rows.Count) rows.Add(row);
        else if (rows[index] == row) return;
        else rows[index] = row;
        Changed(index);
    }

    public void Clear() { if (rows.Count == 0) return; rows.Clear(); Changed(0); }
}

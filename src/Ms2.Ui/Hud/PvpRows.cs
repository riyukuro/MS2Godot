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
}

/// <summary>The rows of one PvP list, by their place: a row that comes again takes the place of the one before it.</summary>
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

    /// <summary>The list has this many rows and no more. The original's only grows, so a battle right behind another one kept the last
    /// players of the one before under its own.</summary>
    public void Trim(int count)
    {
        if (count >= rows.Count) return;
        rows.RemoveRange(count, rows.Count - count);
        Changed(count);
    }

    public void Clear() { if (rows.Count == 0) return; rows.Clear(); Changed(0); }
}

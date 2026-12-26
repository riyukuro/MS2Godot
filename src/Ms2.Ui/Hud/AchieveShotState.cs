using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>A player's trophies without a server, for the shots and the tests of the trophy window: every trophy of the data, in turn in
/// progress, done with its rewards waiting, not begun, done with its rewards taken, and bookmarked.</summary>
public static class AchieveShotState
{
    const long FirstClear = 1_700_000_000, Hour = 3600;

    public static AchieveBook Played(IReadOnlyDictionary<int, AchieveData> table, IReadOnlyList<AchieveData> order)
    {
        var book = new AchieveBook(table, order);
        book.Apply(new AchieveMessage.Reload());
        var rows = new List<(int, int, AchieveProgress)>();
        int i = 0;
        foreach (var d in table.Values.OrderBy(d => d.Id)) rows.Add((d.Id, d.FirstGrade, ProgressOf(d, i++)));
        book.Apply(new AchieveMessage.Rows(rows));
        return book;
    }

    static AchieveProgress ProgressOf(AchieveData d, int turn)
    {
        long Goal(int grade) => d.Grade(grade)?.Condition.Goal ?? 1;
        Dictionary<int, long> Cleared(int last) => Enumerable.Range(d.FirstGrade, Math.Max(0, last - d.FirstGrade + 1)).ToDictionary(g => g, g => FirstClear + (turn * 7 + g) * Hour);
        bool marked = turn % 5 == 0;
        int middle = (d.FirstGrade + d.MaxGrade) / 2;
        return (turn % 4) switch
        {
            0 => new(2, 0, middle, middle, marked, Math.Max(1, Goal(middle) / 2), Cleared(middle - 1)),
            1 => new(3, 0, d.MaxGrade, d.FirstGrade, marked, Goal(d.MaxGrade), Cleared(d.MaxGrade)),
            2 => new(2, 0, d.FirstGrade, d.FirstGrade, marked, 0, new Dictionary<int, long>()),
            _ => new(3, 0, d.MaxGrade, d.MaxGrade + 1, marked, Goal(d.MaxGrade), Cleared(d.MaxGrade)),
        };
    }
}

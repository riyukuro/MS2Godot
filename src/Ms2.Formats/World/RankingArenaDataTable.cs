using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// CRankingArenaDataTable (rankugcmarketbuy.cpp:115-200): Load (@0x140768c90) reads table/pvpRankingDuelMode.xml, each
/// <c>gradeInfo</c> under &lt;ms2&gt; into the slot of its grade (1..7; 0 and 8 and above are skipped, a later row of a grade
/// replaces the earlier), and is ready only when every grade 1..7 has a row. GetGradeOfRating (@0x140769000) is the grade whose
/// gradeRating is the highest not above the rating: the first grade with a gradeRating above the rating, less one; grade 1 when
/// that is grade 1, grade 7 when none is above.
/// </summary>
public sealed class RankingArenaDataTable
{
    public const string File = "pvprankingduelmode.xml";

    /// <summary>RankingArenaData: grade (+0x18), gradeRating (+0x1c), winnerReward, loserReward, weeklyRewardMax, winnerRating,
    /// loserRating.</summary>
    public sealed record Grade(int Id, int GradeRating, int WinnerReward, int LoserReward, int WeeklyRewardMax, int WinnerRating, int LoserRating);

    static readonly Grade Empty = new(0, 0, 0, 0, 0, 0, 0);
    readonly Grade[] grades = Enumerable.Repeat(Empty, 8).ToArray();   // m_aGrades[8]

    /// <summary>Load's result: every grade 1..7 has its row (SetInit).</summary>
    public bool Loaded { get; }

    public RankingArenaDataTable(PackSet packs)
        : this(HousingTable.EntryOf(packs, File) is { } e ? PackXml.Parse(packs.Read("Xml", e)) : null) { }

    public RankingArenaDataTable(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return;
        foreach (var n in root.Elements("gradeInfo"))
        {
            int grade = Int(n, "grade");
            if (grade == 0 || grade >= 8) continue;
            grades[grade] = new Grade(grade, Int(n, "gradeRating"), Int(n, "winnerReward"), Int(n, "loserReward"), Int(n, "weeklyRewardMax"),
                Int(n, "winnerRating"), Int(n, "loserRating"));
        }
        for (int i = 1; i < 8; i++)
            if (grades[i].Id == 0) return;
        Loaded = true;
    }

    /// <summary>GetGrade (@0x140768fb0): grade 8 and above give grade 1.</summary>
    public Grade GetGrade(int grade) => grade >= 8 ? grades[1] : grades[Math.Max(grade, 0)];

    /// <summary>GetGradeOfRating (@0x140769000).</summary>
    public Grade GetGradeOfRating(int rating)
    {
        int found = 8;
        for (int i = 1; i < 8; i++)
            if (grades[i].GradeRating > rating) { found = i; break; }
        return found == 1 ? grades[1] : grades[found - 1];
    }

    static int Int(XElement n, string name) =>
        int.TryParse((string)n.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}

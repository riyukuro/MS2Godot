namespace Ms2.Ui.Hud;

/// <summary>What is picked up by itself, in the order of the original's list.</summary>
public enum LootKind { Equip, GemStone, Consume, Etc, Meso, Merat, Token, Other, Pet }

/// <summary>What is picked up by itself, as its window holds it until it is confirmed.</summary>
public sealed class LootOptionView : WindowView
{
    public const int Count = (int)LootKind.Pet + 1, Grades = ItemGetOptionDialogController.GradeRows;
    const string Key = "$s_itemopion_";
    public const string TitleLabel = Key + "title", OkLabel = "$s_common_confirm", CancelLabel = "$s_common_cancel";

    static readonly string[] words = ["equip", "gemstone", "consume", "etc", "meso", "merat", "token", "other", "pet"];
    static readonly string[] labels = Array.ConvertAll(words, static w => Key + "check_auto_" + w), reports = Array.ConvertAll(words, static w => "OnCheck" + w);
    static readonly string[] grades = [Key + "dropdown_rank_all", Key + "dropdown_rank_up02", Key + "dropdown_rank_up03", Key + "dropdown_rank_up04", Key + "dropdown_rank_up05", Key + "dropdown_rank_up06"];
    public static string LabelOf(LootKind k) => labels[(int)k];
    /// <summary>From which grade on equipment is picked up, row 0 for all of it.</summary>
    public static string GradeLabel(int row) => grades[row];

    /// <summary>What the window shows is other.</summary>
    public Action Moved = static () => { };

    readonly bool[] on = new bool[Count];
    readonly List<LootKind> shown = new();
    public bool On(LootKind k) => on[(int)k];
    /// <summary>Those the game has now, in their order.</summary>
    public IReadOnlyList<LootKind> Shown => shown;
    public int Grade { get; private set; }
    /// <summary>The grade counts only while equipment is picked up at all.</summary>
    public bool GradeCounts => On(LootKind.Equip);

    /// <summary>Shows the options; a kind without a value is not in the list.</summary>
    public void Show(Func<LootKind, bool?> state, int grade)
    {
        shown.Clear();
        for (int i = 0; i < Count; i++)
        {
            var s = state((LootKind)i);
            on[i] = s == true;
            if (s != null) shown.Add((LootKind)i);
        }
        Grade = grade;
        Moved();
    }

    public void Press(LootKind k)
    {
        bool now = on[(int)k] = !on[(int)k];
        Tell(reports[(int)k], now);
        Moved();
    }

    public void PickGrade(int row)
    {
        if (!GradeCounts || row == Grade || (uint)row >= Grades) return;
        Grade = row;
        Tell("onChangeEquipRank", row);
        Moved();
    }

    public void Ok() => Tell("OnClickOk");
}

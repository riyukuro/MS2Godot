namespace Ms2.Ui.Hud;

/// <summary>The weddings the player is invited to, for a window that is drawn by the engine: those to come and those under way.</summary>
public sealed class WeddingHallListView : WindowView
{
    public const string Title = "$s_wedding_hall_list_title", Foot = "$s_wedding_hall_list_desc", EnterLabel = "$s_wedding_hall_list_enter";
    /// <summary>The heading of each list.</summary>
    public static readonly string[] Heads = ["$s_wedding_hall_list_open", "$s_wedding_hall_list_progress"];
    /// <summary>The list of the weddings to come, and of those under way.</summary>
    public const int Coming = 0, Running = 1;

    public readonly record struct Row(ulong Sn, string Name, string Hall);

    readonly List<Row>[] lists = [new(), new()];
    public IReadOnlyList<Row> Of(int list) => lists[list];

    /// <summary>Something the window shows changed.</summary>
    public Action Moved = static () => { };
    public Action<ulong> EnterAsked = static _ => { };
    /// <summary>The server has not answered yet: no other wedding is asked for.</summary>
    public Func<bool> Waits = static () => false;

    public void Fill(IEnumerable<Row> coming, IEnumerable<Row> running)
    {
        lists[Coming].Clear();
        lists[Coming].AddRange(coming);
        lists[Running].Clear();
        lists[Running].AddRange(running);
        Moved();
    }

    public void Enter(int list, int row)
    {
        if (row >= 0 && row < lists[list].Count && !Waits()) EnterAsked(lists[list][row].Sn);
    }
}

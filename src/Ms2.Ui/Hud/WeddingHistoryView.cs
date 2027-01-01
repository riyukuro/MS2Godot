namespace Ms2.Ui.Hud;

/// <summary>What the window of the intimacy's history shows, for every layout of it: how the intimacy grows, and what it has grown by.</summary>
public sealed class WeddingHistoryView : WindowView
{
    /// <summary>The texts of the first page: its heading, what is above the list, the list and what is at the foot.</summary>
    public const string Title = "$s_wedding_affinity_title", Heading = "$s_wedding_affinity_info_title", First = "$s_wedding_affinity_info_desc1",
        Ways = "$s_wedding_affinity_info_desc2", Foot = "$s_wedding_affinity_info_desc3";
    public static readonly string[] Tabs = ["$s_wedding_affinity_info_tab", "$s_wedding_affinity_info_history"];

    public Action Moved = static () => { };
    public Action<int> TabPicked = static _ => { };

    /// <summary>0: how the intimacy grows, 1: the history.</summary>
    public int Tab { get; private set; }
    public IReadOnlyList<string> Lines { get; private set; } = [];
    /// <summary>Counts the openings and the pages picked: the list starts at its top then.</summary>
    public int Turn { get; private set; }

    /// <summary>The window opens with the history as it is now.</summary>
    public void Begin(int tab, IReadOnlyList<string> lines)
    {
        Turn++;
        (Tab, Lines) = (Math.Clamp(tab, 0, Tabs.Length - 1), lines);
        Moved();
    }

    public void Pick(int tab)
    {
        if ((uint)tab >= Tabs.Length || Tab == tab) return;
        Turn++;
        Tab = tab;
        TabPicked(tab);
        Moved();
    }
}
